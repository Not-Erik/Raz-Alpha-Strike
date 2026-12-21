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
        internal readonly string Company, Faction, System;
        internal readonly int Month;
        internal readonly long Treasury;
        internal readonly CampaignCareer Career;
        internal readonly CommanderSurvival Survival;
        internal readonly bool EraWide;

        internal CampaignStart(string company, int month, CampaignCareer career, string faction,
            string system, long treasury, CommanderSurvival survival, bool eraWide) =>
            (Company, Month, Career, Faction, System, Treasury, Survival, EraWide) =
            (company, month, career, faction, system, treasury, survival, eraWide);
    }

    internal sealed class CampaignCreation
    {
        internal const long DefaultTreasury = 30_000_000;
        internal const string MercenaryFaction = LocalUnitDatabase.MercenaryFactionKey, ExtensionId = "creation";
        internal static readonly ArmySetupRules RosterRules = new(pilots: true, commands: false, support: false, mines: false);
        private readonly LocalUnitDatabase catalog;
        private readonly StrategicAtlas atlas;
        private readonly StrategicHistoryPolicy history;
        private Dictionary<string, StrategicSystem[]> sites;
        private int cachedMonth;

        internal CampaignCreation(LocalUnitDatabase catalog, StrategicAtlas atlas, StrategicHistoryPolicy history) =>
            (this.catalog, this.atlas, this.history) = (catalog, atlas, history);

        internal string DateBlock(int month) => !CampaignCalendar.Valid(month) ? "Enter a valid month and year." :
            !history.CanStart(CampaignCalendar.FirstDay(month)) ? "This date is locked for new campaigns." :
            catalog.EraForYear(month / 100) == null ? "No unit availability data covers this year." : null;

        private Dictionary<string, StrategicSystem[]> Sites(int month)
        {
            if (cachedMonth == month && sites != null) return sites;
            cachedMonth = month;
            var date = CampaignCalendar.FirstDay(month);
            var owned = new List<(StrategicSystem System, string Owner)>();
            var hosts = new List<StrategicSystem>();
            foreach (var system in atlas.Named.Values)
            {
                var (state, owners) = system.Ownership(date);
                if (state == StrategicOwnership.Owned) owned.Add((system, owners[0]));
                if (state is StrategicOwnership.Owned or StrategicOwnership.Independent) hosts.Add(system);
            }
            var byOwner = owned.ToLookup(row => row.Owner, row => row.System, StringComparer.Ordinal);
            var factions = catalog.HistoricalFactions(month / 100).ToArray();
            sites = new Dictionary<string, StrategicSystem[]>(StringComparer.Ordinal);
            foreach (var (id, _) in factions)
            {
                var worlds = id == MercenaryFaction ? hosts : atlas.Factions.Values
                    .Where(faction => faction.ExistingId == id || faction.MulIds.Contains(id))
                    .SelectMany(faction => byOwner[faction.Id]);
                sites[id] = worlds.Distinct().OrderBy(world => world.NameAt(date), StringComparer.OrdinalIgnoreCase)
                    .ThenBy(world => world.Id, StringComparer.Ordinal).ToArray();
            }
            return sites;
        }

        internal IEnumerable<(string Key, string Label)> Factions(int month, CampaignCareer career) =>
            DateBlock(month) != null ? Enumerable.Empty<(string, string)>() :
                catalog.HistoricalFactions(month / 100).Where(faction =>
                    (career == CampaignCareer.Mercenary || faction.Key != MercenaryFaction) &&
                    Sites(month)[faction.Key].Length != 0);

        internal IReadOnlyList<StrategicSystem> Systems(int month, CampaignCareer career, string faction)
        {
            if (faction == null || DateBlock(month) != null || career == CampaignCareer.Military && faction == MercenaryFaction)
                return Array.Empty<StrategicSystem>();
            return Sites(month).TryGetValue(faction, out var worlds) ? worlds : Array.Empty<StrategicSystem>();
        }

        internal string Block(CampaignStart start)
        {
            if (string.IsNullOrWhiteSpace(start.Company) || start.Company.Trim().Length > 60 || start.Company.Any(char.IsControl))
                return "Enter a company name of 1–60 characters.";
            if (start.Treasury < 0) return "Enter a nonnegative starting treasury in whole C-Bills.";
            if (!Enum.IsDefined(typeof(CampaignCareer), start.Career) || !Enum.IsDefined(typeof(CommanderSurvival), start.Survival))
                return "Choose a valid career and commander survival policy.";
            if (DateBlock(start.Month) is string dateBlock) return dateBlock;
            var systems = Systems(start.Month, start.Career, start.Faction);
            if (systems.Count == 0) return "Choose a historically eligible starting faction.";
            return systems.Any(world => world.Id == start.System) ? null : "Choose a historically eligible starting system.";
        }

        internal static void ConfigureRoster(ArmyDraft roster, CampaignStart start)
        {
            roster.Year = start.Month / 100;
            roster.FactionId = start.Faction;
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
                    PaintSchemeId = unit.PaintScheme
                }).ToArray(),
                Extensions = new[] { new CampaignExtension
                {
                    Id = ExtensionId, Version = 1,
                    Payload = JsonConvert.SerializeObject(new OpeningRoster(start.Survival, start.EraWide, army), Formatting.None)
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

            public OpeningRoster(CommanderSurvival survival, bool eraWide, ArmyFile army) =>
                (Survival, EraWide, Army) = (survival, eraWide, army);
        }
    }
}
