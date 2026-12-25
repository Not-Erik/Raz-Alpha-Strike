using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal enum CommanderSurvival { Protected, Permadeath }

    internal readonly struct CampaignStart
    {
        internal readonly string Company, Faction, Territory, System;
        internal readonly int Month;
        internal readonly long Treasury;
        internal readonly CampaignCareer Career;
        internal readonly CommanderSurvival Survival;
        internal readonly bool EraWide;

        internal CampaignStart(string company, int month, CampaignCareer career, string faction,
            string territory, string system, long treasury, CommanderSurvival survival, bool eraWide) =>
            (Company, Month, Career, Faction, Territory, System, Treasury, Survival, EraWide) =
            (company, month, career, faction, territory, system, treasury, survival, eraWide);
    }

    internal sealed class CampaignCreation
    {
        internal const long DefaultTreasury = 30_000_000;
        internal const string MercenaryFaction = LocalUnitDatabase.MercenaryFactionKey, ExtensionId = "creation";
        internal static readonly ArmySetupRules RosterRules = new(pilots: true, commands: false, support: false, mines: false);
        private readonly LocalUnitDatabase catalog;
        private readonly StrategicAtlas atlas;
        private readonly StrategicHistoryPolicy history;
        private Dictionary<string, StrategicSystem[]> sites, halls;
        private readonly object hallLock = new();
        private HashSet<string> adaptedHalls;
        private HashSet<string> territories;
        private HashSet<int> changes;
        private int cachedMonth;
        private StrategicJumpGraph graph;

        internal CampaignCreation(LocalUnitDatabase catalog, StrategicAtlas atlas, StrategicHistoryPolicy history) =>
            (this.catalog, this.atlas, this.history) = (catalog, atlas, history);

        internal string DateBlock(int month) => !CampaignCalendar.Valid(month) ? "Enter a valid month and year." :
            !history.CanStart(CampaignCalendar.FirstDay(month)) ? "This date is locked for new campaigns." :
            catalog.EraForYear(month / 100) == null ? "No unit availability data covers this year." : null;

        internal static string FactionName(LocalUnitDatabase units, StrategicAtlas atlas, string id, int month)
        {
            var native = units?.NativeFactionLabel(id);
            var matches = atlas?.Factions.Values.Where(f => f.ExistingId == id || f.MulIds.Contains(id)).Take(2).ToArray();
            // A shared MUL ID cannot identify a particular successor polity by source order.
            if (matches?.Length == 1)
                return matches[0].ValueAt("name", CampaignCalendar.FirstDay(month), matches[0].Name);
            return native ?? (id == MercenaryFaction ? "Mercenary" : id);
        }

        internal static bool VisibleAtDate(LocalUnitDatabase catalog, string key, int year) =>
            year >= 3050 || !catalog.NativeFactionLabel(key).StartsWith("Clan ", StringComparison.OrdinalIgnoreCase);

        internal static IEnumerable<string> PoliticalFactions(LocalUnitDatabase catalog, int year)
        {
            var playable = catalog.PlayableFactionIds(year);
            return catalog.HistoricalFactions(year)
                .Where(f => f.Key != MercenaryFaction && playable.Contains(f.Key) &&
                    VisibleAtDate(catalog, f.Key, year))
                .Select(f => f.Key);
        }

        private void IndexLocations(int month)
        {
            if (cachedMonth == month && sites != null) return;
            // Only build the change calendar for sequential play, not on the first opening.
            if (cachedMonth / 100 == month / 100 && month == cachedMonth + 1)
            {
                changes ??= atlas.Named.Values.SelectMany(s => s.Facts)
                    .Where(f => f.Key is "faction" or "population" or "hiringHall" or "name")
                    .Concat(atlas.Factions.Values.SelectMany(f => f.Facts).Where(f => f.Key is "capital" or "capitalId"))
                    .Where(f => f.Date > 0)
                    .Select(f => f.Date % 100 == 1 ? f.Date / 100 : CampaignCalendar.Add(f.Date / 100, 1))
                    .ToHashSet();
                if (!changes.Contains(month) && PublicHiringSuspended("mul:27", cachedMonth) == PublicHiringSuspended("mul:27", month))
                {
                    cachedMonth = month;
                    return;
                }
            }
            int date = CampaignCalendar.FirstDay(month);
            int year = month / 100;
            if (territories == null || cachedMonth / 100 != year)
                territories = PoliticalFactions(catalog, year).ToHashSet(StringComparer.Ordinal);
            var mappings = new Dictionary<string, string>(StringComparer.Ordinal);
            var worlds = new Dictionary<string, List<StrategicSystem>>(StringComparer.Ordinal);
            var ownersByWorld = new Dictionary<string, StrategicFaction>(StringComparer.Ordinal);
            foreach (var system in atlas.Named.Values)
            {
                var (state, owners) = system.Ownership(date);
                if (state != StrategicOwnership.Owned || !atlas.Factions.TryGetValue(owners[0], out var owner) ||
                    new StrategicPlanetaryProfile(system, date).Population == 0) continue;
                if (!mappings.TryGetValue(owner.Id, out var mapped))
                {
                    var candidates = owner.MulIds.Append(owner.ExistingId).Where(id => id != null &&
                        catalog.FactionSetupBlock(year, id) == null).Distinct(StringComparer.Ordinal).Take(2).ToArray();
                    mapped = candidates.Length == 1 && territories.Contains(candidates[0]) ? candidates[0] : null;
                    mappings.Add(owner.Id, mapped);
                }
                if (mapped == null) continue;
                if (!worlds.TryGetValue(mapped, out var list)) worlds.Add(mapped, list = new());
                list.Add(system);
                ownersByWorld.Add(system.Id, owner);
            }
            sites = worlds.ToDictionary(pair => pair.Key,
                pair => pair.Value.OrderBy(world => world.Id, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
            adaptedHalls = new(StringComparer.Ordinal);
            halls = new Dictionary<string, StrategicSystem[]>(StringComparer.Ordinal);
            foreach (var (territory, systems) in sites)
            {
                if (PublicHiringSuspended(territory, month)) continue;
                var recorded = systems.Where(world =>
                    QualifyingHall(new StrategicPlanetaryProfile(world, date).Primary("hiringHall"))).ToArray();
                if (recorded.Length != 0)
                {
                    halls.Add(territory, recorded);
                    continue;
                }
                // Keep the full documented history intact, including future openings and closures.
                // The owned-site filter already excludes known zero population. StrategicCalibration
                // treats a singly owned world with missing population as inhabited.
                var fallback = systems.Where(world => CanHostOffice(world, date))
                    .OrderByDescending(world => !world.Facts.Any(f => f.Key == "hiringHall"))
                    .ThenByDescending(world => Capital(world, ownersByWorld[world.Id], date))
                    .ThenByDescending(world => new StrategicPlanetaryProfile(world, date).Population > 0)
                    .ThenBy(world => world.Id, StringComparer.Ordinal).FirstOrDefault();
                if (fallback == null) continue;
                halls.Add(territory, new[] { fallback });
                adaptedHalls.Add(fallback.Id);
            }
            cachedMonth = month;
        }

        // Monthly campaign interpretation of the Combine edict. No covert offices are inferred.
        internal static bool PublicHiringSuspended(string faction, int month) =>
            faction == "mul:27" && month is >= 303001 and < 305202;

        private static bool CanHostOffice(StrategicSystem world, int date)
        {
            if (!world.Facts.Any(f => f.Key == "hiringHall")) return true;
            // A sole remaining world can host a separate public office alongside a minor or
            // questionable venue. Never reopen a closed hall or predate an opening.
            var existing = new StrategicPlanetaryProfile(world, date).Primary("hiringHall");
            return existing?.Evidence == StrategicEvidence.Source && existing.Value is "MINOR" or "QUESTIONABLE";
        }

        private static bool Capital(StrategicSystem world, StrategicFaction owner, int date)
        {
            var id = owner.ValueAt("capitalId", date, owner.CapitalSystemId);
            return id != null ? id == world.Id :
                string.Equals(owner.ValueAt("capital", date, owner.Capital), world.NameAt(date), StringComparison.OrdinalIgnoreCase);
        }

        internal IReadOnlyCollection<string> AdaptedHalls(int month)
        {
            if (DateBlock(month) != null) return Array.Empty<string>();
            lock (hallLock)
            {
                IndexLocations(month);
                return adaptedHalls;
            }
        }

        internal static bool QualifyingHall(StrategicFact hall) =>
            hall != null && hall.Evidence is StrategicEvidence.Source or StrategicEvidence.Override &&
            hall.Value?.ToUpperInvariant() is "STANDARD" or "GREAT" or "A" or "B" or "C" or "D";

        internal IEnumerable<(string Key, string Label)> Territories(int month, CampaignCareer career)
        {
            if (DateBlock(month) != null) return Enumerable.Empty<(string, string)>();
            IndexLocations(month);
            var available = career == CampaignCareer.Mercenary ? halls : sites;
            return catalog.HistoricalFactions(month / 100).Where(faction => available.ContainsKey(faction.Key));
        }

        internal string SetupBlock(CampaignStart start)
        {
            if (string.IsNullOrWhiteSpace(start.Company) || start.Company.Trim().Length > 60 || start.Company.Any(char.IsControl))
                return "Enter a company name of 1–60 characters.";
            if (start.Treasury < 0) return "Enter a nonnegative starting treasury in whole C-Bills.";
            if (!Enum.IsDefined(typeof(CampaignCareer), start.Career) || !Enum.IsDefined(typeof(CommanderSurvival), start.Survival))
                return "Choose a valid career and commander survival policy.";
            if (DateBlock(start.Month) is string dateBlock) return dateBlock;
            IndexLocations(start.Month);
            if (start.Career == CampaignCareer.Military)
            {
                if (start.Faction == null || start.Faction != start.Territory || !sites.ContainsKey(start.Faction))
                    return sites.Count == 0 ? "No eligible military systems for this date." : "Choose an eligible starting faction.";
            }
            else
            {
                if (start.Faction != MercenaryFaction) return "Mercenary companies require Mercenary allegiance.";
                if (PublicHiringSuspended(start.Territory, start.Month))
                    return "Public mercenary hiring is suspended in the Draconis Combine.";
                if (halls.Count == 0)
                    return "No eligible medium or larger hiring hall this month. Choose another date.";
                if (start.Territory != null && !halls.ContainsKey(start.Territory))
                    return "No medium or larger hiring hall here. Choose another territory or date.";
            }
            return null;
        }

        internal CampaignStart Resolve(CampaignStart start, Random random)
        {
            if (SetupBlock(start) is string issue) throw new InvalidDataException(issue);
            if (start.System != null)
            {
                if (Block(start) is string invalid) throw new InvalidDataException(invalid);
                return start;
            }
            var available = start.Career == CampaignCareer.Military ? sites : halls;
            var choices = available.Where(pair => start.Territory == null || pair.Key == start.Territory)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .SelectMany(pair => pair.Value.Select(world => (Territory: pair.Key, System: world.Id))).ToArray();
            var selected = choices[random.Next(choices.Length)];
            if (start.Career == CampaignCareer.Military)
            {
                // Officers need orders before they can leave. Sample without replacement until
                // an existing regional opponent is reachable. Preserve the original draw if none exists.
                graph ??= new StrategicJumpGraph(atlas.Catalog.Systems);
                var candidates = choices.ToList();
                var candidate = selected;
                while (true)
                {
                    if (CampaignContractCatalog.Sites(catalog, atlas, graph, start.Month, candidate.System)
                        .Any(site => site.Faction != start.Faction))
                    {
                        selected = candidate;
                        break;
                    }
                    candidates.Remove(candidate);
                    if (candidates.Count == 0) break;
                    candidate = candidates[random.Next(candidates.Count)];
                }
            }
            return new CampaignStart(start.Company, start.Month, start.Career, start.Faction, selected.Territory,
                selected.System, start.Treasury, start.Survival, start.EraWide);
        }

        internal string Block(CampaignStart start)
        {
            if (SetupBlock(start) is string issue) return issue;
            var available = start.Career == CampaignCareer.Military ? sites : halls;
            return start.Territory != null && available[start.Territory].Any(world => world.Id == start.System)
                ? null : "Choose a historically eligible starting system.";
        }
        internal static void ConfigureRoster(ArmyDraft roster, CampaignStart start)
        {
            roster.Year = start.Month / 100;
            roster.FactionId = start.Career == CampaignCareer.Military ? start.Faction : start.Territory;
            roster.CampaignAllegiance = start.Faction;
            roster.Historical = true;
            roster.Scale = ForceScale.Scale1;
            roster.FactionRestriction = !start.EraWide;
            roster.PvRestriction = roster.CapacityRestriction = true;
            roster.ScaleSupportEnabled = false;
        }

        internal static IEnumerable<string> RosterBlocks(ArmyDraft roster)
        {
            foreach (var issue in roster.Blocks(RosterRules)) yield return issue;
            if (roster.Slots.Count(slot => slot.Officer == ArmyOfficer.Commander) != 1)
                yield return "Designate one deployable commander in the pilot editor.";
            if (roster.Slots.Any(slot => string.IsNullOrWhiteSpace(slot.Pilot.Name)))
                yield return "Give every assigned pilot a name.";
        }

        internal CampaignState Create(CampaignStart start, ArmyDraft roster, Guid id, uint seed, CampaignFileStore store)
        {
            ConfigureRoster(roster, start);
            roster.ReprojectCatalog();
            if ((Block(start) ?? RosterBlocks(roster).FirstOrDefault()) is string issue) throw new InvalidDataException(issue);
            var army = roster.ToFile(id, start.Company.Trim());
            army.Validate();
            var state = new CampaignState
            {
                Id = id, CompanyName = army.Name, Month = start.Month, Career = start.Career,
                AllegianceFactionId = start.Faction, LocationSystemId = start.System, Treasury = start.Treasury,
                RandomState = seed, Scale = 1, GeneralReputation = 1,
                CommanderId = roster.Slots.Single(slot => slot.Officer == ArmyOfficer.Commander).Pilot.Id,
                FactionReputation = new[] { new CampaignFactionStanding { FactionId = start.Faction, Reputation = 1 } },
                Pilots = army.Units.Select(unit => new CampaignPilot
                {
                    Id = unit.Pilot.Id, Name = unit.Pilot.Name, Callsign = unit.Pilot.Callsign, Skill = unit.Pilot.Skill,
                    FactionBornId = unit.Pilot.OriginFaction, AllegianceFactionId = start.Faction,
                    Appearance = JsonConvert.SerializeObject(unit.Pilot.Portrait, Formatting.None)
                }).ToArray(),
                Units = army.Units.Select(unit => new CampaignUnit
                {
                    Id = unit.Id, PilotId = unit.Pilot.Id, VariantId = unit.VariantId, ModelId = unit.ModelAsset,
                    PaintSchemeId = unit.PaintScheme, PaintAssetId = unit.PaintAsset
                }).ToArray(),
                Extensions = new[] { new CampaignExtension
                {
                    Id = ExtensionId, Version = 1,
                    Payload = JsonConvert.SerializeObject(new OpeningRoster(start.Survival, start.EraWide, army)
                    {
                        StartingTerritory = start.Territory, StartingSystem = start.System
                    }, Formatting.None)
                } }
            };
            new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas)).Initialize(state);
            new CampaignPersonnel(catalog).Initialize(state);
            state.Validate();
            store.Create(state);
            return state;
        }

        internal static OpeningRoster ReadOpeningRoster(CampaignExtension extension)
        {
            if (extension.Id != ExtensionId || extension.Version != 1)
                throw new InvalidDataException("Unsupported campaign opening-roster schema.");
            var opening = JsonConvert.DeserializeObject<OpeningRoster>(extension.Payload);
            if (opening?.Army == null || !Enum.IsDefined(typeof(CommanderSurvival), opening.Survival))
                throw new InvalidDataException("Invalid campaign opening roster.");
            opening.Army.Validate();
            return opening;
        }

        internal sealed class OpeningRoster
        {
            public CommanderSurvival Survival;
            public bool EraWide;
            public ArmyFile Army;
            public string StartingTerritory, StartingSystem;

            public OpeningRoster(CommanderSurvival survival, bool eraWide, ArmyFile army) =>
                (Survival, EraWide, Army) = (survival, eraWide, army);
        }
    }
}
