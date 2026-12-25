using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    public sealed partial class LocalUnitDatabase
    {
        private static void RetainMarketWeights(CatalogAvailability row)
        {
            if (row.weightedByEra == null) return;
            if (row.weightedMatch != "exact") { row.weightedByEra = null; return; }
            var filtered = new Dictionary<string, Dictionary<string, int[]>>(StringComparer.Ordinal);
            foreach (var membership in row.eraRows ?? Array.Empty<EraMembership>())
            {
                if (membership?.era == null || !row.weightedByEra.TryGetValue(membership.era, out var source)) continue;
                var scores = new Dictionary<string, int[]>(StringComparer.Ordinal);
                foreach (int identity in membership.factionIds ?? Array.Empty<int>())
                {
                    string id = identity.ToString(CultureInfo.InvariantCulture);
                    if (source != null && source.TryGetValue(id, out var value)) scores.TryAdd(id, value);
                }
                if (scores.Count != 0) filtered.TryAdd(membership.era, scores);
            }
            row.weightedByEra = filtered.Count == 0 ? null : filtered;
        }

        internal (int Trade, int Salvage)? MarketWeights(string id, string era, string faction)
        {
            if (era == null || faction == null || !faction.StartsWith("mul:", StringComparison.Ordinal) ||
                !history.TryGetValue(id, out var evidence) || evidence.weightedMatch != "exact" ||
                evidence.weightedByEra?.TryGetValue(era, out var rows) != true ||
                !rows.TryGetValue(faction[4..], out var scores) || scores?.Length != 2 ||
                scores.Any(score => score is < 0 or > 100)) return null;
            return (scores[0], scores[1]);
        }

        internal int? EconomyPrintedPv(string id) => variants.TryGetValue(id, out var variant) ? variant.card?.PV : null;

        internal string EconomyUnitName(string id) => variants.TryGetValue(id, out var variant) ?
            (variant.metadata.chassis + " " + variant.metadata.model).Trim() : id;

        internal int? EconomyTechnology(string id)
        {
            if (!variants.TryGetValue(id, out var variant)) return null;
            int? level = variant.metadata.level switch
            {
                "Introductory" => 1, "Standard" => 2, "Advanced" => 3, "Experimental" => 5, _ => null
            };
            return variant.metadata.mixed || variant.metadata.techBase == "Clan" ? Math.Max(level ?? 3, 3) : level;
        }
    }

    internal sealed class CampaignEconomyCatalog : ICampaignEconomyData
    {
        private readonly LocalUnitDatabase units;
        private readonly StrategicAtlas atlas;
        private readonly IReadOnlyDictionary<string, string[]> tables;
        private readonly Dictionary<(int Year, string Faction), CatalogUnit[]> eligible = new();
        private const string Independent = "independent";

        internal CampaignEconomyCatalog(LocalUnitDatabase units, StrategicAtlas atlas, IReadOnlyDictionary<string, string[]> tables = null)
        {
            this.units = units;
            this.atlas = atlas;
            this.tables = tables ?? ReadRequisitionTables();
        }

        public int? PrintedPv(string variant) => units?.EconomyPrintedPv(variant);
        public string UnitName(string variant) => units?.EconomyUnitName(variant) ?? variant;

        public string MarketFaction(CampaignState state) => MarketFaction(units, atlas, state);

        internal static string MarketFaction(LocalUnitDatabase units, StrategicAtlas atlas, CampaignState state)
        {
            if (units == null || !atlas.Systems.TryGetValue(state.LocationSystemId, out var world) || world.Connector) return null;
            int date = CampaignCalendar.FirstDay(state.Month);
            if (new StrategicPlanetaryProfile(world, date).Population == 0) return null;
            var (ownership, owners) = world.Ownership(date);
            if (ownership == StrategicOwnership.Independent) return Independent;
            if (ownership != StrategicOwnership.Owned || !atlas.Factions.TryGetValue(owners[0], out var owner)) return null;
            var mapped = owner.MulIds.Append(owner.ExistingId).Where(id => id != null &&
                units.FactionSetupBlock(state.Month / 100, id) == null).Distinct(StringComparer.Ordinal).ToArray();
            return mapped.Length == 1 ? mapped[0] : null;
        }

        public CampaignMarket GenerateMarket(CampaignState state, string faction)
        {
            int year = state.Month / 100, date = CampaignCalendar.FirstDay(state.Month);
            var world = atlas.Systems[state.LocationSystemId];
            var profile = new StrategicPlanetaryProfile(world, date);
            var products = Products(profile);
            int? tech = Rating(world, "technology", date), wealth = Rating(world, "wealth", date);
            decimal? residents = profile.Population;
            int capacity = 3 + (wealth ?? 1) + (residents switch { >= 1_000_000_000 => 4, >= 10_000_000 => 2, > 0 => 1, _ => 0 });
            int standing = CampaignPricing.Standing(state, faction);
            var offers = new List<CampaignStock>();
            var random = new Random(Seed(CampaignEconomy.LotId(state.Id, state.Month, state.LocationSystemId)));
            string era = units.EraForYear(year);
            if (state.Career == CampaignCareer.Mercenary && standing > CampaignPricing.ClosedStanding)
            {
                string legalFaction = faction == Independent ? LocalUnitDatabase.MercenaryFactionKey : faction;
                var candidates = new List<(CatalogUnit Unit, CampaignStockSource Source, int Weight)>();
                foreach (var unit in Eligible(year, legalFaction))
                {
                    bool madeHere = products.Contains(UnitName(unit.Id)) || products.Contains(unit.Variant) || products.Contains(unit.Id);
                    var scores = units.MarketWeights(unit.Id, era, legalFaction);
                    int? tier = units.EconomyTechnology(unit.Id);
                    if (!Access(standing, tech, tier, scores?.Trade, madeHere)) continue;
                    int normal = scores?.Trade ?? 2;
                    int salvage = scores?.Salvage ?? 0;
                    if (madeHere) candidates.Add((unit, CampaignStockSource.Manufactured, 110 + normal));
                    else if (normal > 0 || salvage > 0 && standing >= 0)
                        candidates.Add((unit, normal == 0 ? CampaignStockSource.Salvage : CampaignStockSource.Trade, Math.Max(normal, salvage)));
                }
                while (offers.Count < capacity && candidates.Count != 0)
                {
                    int roll = random.Next(candidates.Sum(candidate => candidate.Weight));
                    int index = 0;
                    while ((roll -= candidates[index].Weight) >= 0) index++;
                    var item = candidates[index];
                    candidates.RemoveAt(index);
                    offers.Add(new CampaignStock { Id = CampaignEconomy.LotId(state.Id, state.Month, world.Id + "/" + faction + "/unit/" + item.Unit.Id),
                        Variant = item.Unit.Id, Source = item.Source, Price = CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(item.Unit.Pv.Value)) });
                }
            }
            if (standing > CampaignPricing.ClosedStanding && residents is not 0)
            {
                int count = Math.Clamp(capacity / 3, 1, 3);
                for (int i = 0; i < count; i++)
                {
                    int skill = i == 0 ? 4 : random.Next(3, 7);
                    offers.Add(new CampaignStock { Id = CampaignEconomy.LotId(state.Id, state.Month, world.Id + "/" + faction + "/pilot/" + i),
                        Source = CampaignStockSource.Recruitment, Skill = skill, Price = CampaignPricing.Purchase(CampaignPricing.PilotEpv(skill)) });
                }
            }
            return new CampaignMarket { System = world.Id, Faction = faction, Month = state.Month,
                Stock = offers.OrderBy(row => row.Source == CampaignStockSource.Recruitment)
                    .ThenBy(row => row.Price).ThenBy(row => row.Id).ToArray() };
        }

        public CampaignPilot Recruit(CampaignState state, CampaignStock stock, string faction)
        {
            string origin = faction == Independent ? null : faction;
            var pilot = PilotRandomizer.NewPilot(new Random(Seed(stock.Id)), origin, units.NativeFactionLabel(origin),
                state.Month / 100, stock.Skill);
            return new CampaignPilot
            {
                Id = stock.Id, Name = pilot.Name, Callsign = pilot.Callsign, FactionBornId = pilot.FactionBorn,
                AllegianceFactionId = state.AllegianceFactionId, Skill = stock.Skill,
                Appearance = JsonConvert.SerializeObject(ArmyFilePilot.From(pilot).Portrait, Formatting.None)
            };
        }

        public bool IsOfferLegal(CampaignState state, string faction, CampaignStock offer)
        {
            int standing = CampaignPricing.Standing(state, faction);
            if (offer.Source == CampaignStockSource.Recruitment) return standing > CampaignPricing.ClosedStanding;
            int year = state.Month / 100;
            string legalFaction = faction == Independent ? LocalUnitDatabase.MercenaryFactionKey : faction;
            if (units.GetEligibility(offer.Variant, applyCutoff: false).CanDeploy == false ||
                units.GetHistoricalAvailability(offer.Variant, year, factionId: legalFaction) != HistoricalAvailability.ListedInEra)
                return false;
            var world = atlas.Systems[state.LocationSystemId];
            int date = CampaignCalendar.FirstDay(state.Month);
            var score = units.MarketWeights(offer.Variant, units.EraForYear(year), legalFaction)?.Trade;
            return (standing >= 0 || offer.Source != CampaignStockSource.Salvage) &&
                Access(standing, Rating(world, "technology", date), units.EconomyTechnology(offer.Variant),
                    score, offer.Source == CampaignStockSource.Manufactured);
        }

        private static HashSet<string> Products(StrategicPlanetaryProfile profile) =>
            StrategicOverrides.ProductionKeys.SelectMany(key =>
            {
                var fact = profile.Primary(key);
                return fact?.Evidence is StrategicEvidence.Source or StrategicEvidence.Override ? fact.Values : Array.Empty<string>();
            }).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The threshold tuple also drives the standing explanation in Factions.
        internal static (int Tier, int Trade, bool Restricted) AccessBand(int standing) => standing switch
        {
            <= CampaignPricing.ClosedStanding => (0, 0, true),
            <= -5 => (1, 30, true),
            < 0 => (2, 12, true),
            0 => (3, 30, false),
            <= 4 => (3, 0, false),
            <= 9 => (5, 30, false),
            _ => (5, 0, false)
        };

        internal static bool Access(int standing, int? tech, int? tier, int? normal, bool madeHere)
        {
            var band = AccessBand(standing);
            if (band.Tier == 0 || !madeHere && tier > (tech ?? 2)) return false;
            if (band.Restricted)
                return tier <= band.Tier && (madeHere || normal >= band.Trade);
            if (madeHere || !tier.HasValue || tier < band.Tier) return true;
            return tier == band.Tier && (band.Trade == 0 || normal >= band.Trade);
        }

        private CatalogUnit[] Eligible(int year, string faction)
        {
            if (eligible.TryGetValue((year, faction), out var cached)) return cached;
            var unitsForMarket = units.Query(new UnitCatalogQuery { Year = year, FactionId = faction, PlayableOnly = true, ApplyCutoff = false })
                .Where(unit => unit.Pv is > 0 && unit.IntroductionYear is int intro && intro <= year &&
                    units.GetHistoricalAvailability(unit.Id, year, factionId: faction) == HistoricalAvailability.ListedInEra)
                .OrderBy(unit => unit.Id, StringComparer.Ordinal).ToArray();
            eligible[(year, faction)] = unitsForMarket;
            return unitsForMarket;
        }

        public string Requisition(CampaignState state, int tableDie, int rowDie, out string variant, out bool adapted)
        {
            variant = null;
            adapted = false;
            if (units == null) return "The local unit catalog is unavailable.";
            string faction = state.AllegianceFactionId;
            int year = state.Month / 100;
            if (units.FactionSetupBlock(year, faction) is string invalid) return invalid;
            var candidates = Eligible(year, faction);
            if (tables.TryGetValue(faction, out var table))
            {
                string entry = table[((tableDie - 1) / 2) * 6 + rowDie - 1];
                var matches = candidates.Where(unit => unit.Id == entry ||
                    string.Equals(UnitName(unit.Id), entry, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length == 1) { variant = matches[0].Id; return null; }
            }
            adapted = true;
            return FallbackRequisition(state, tableDie, rowDie, candidates, out variant);
        }

        private static string FallbackRequisition(CampaignState state, int tableDie, int rowDie, CatalogUnit[] candidates, out string variant)
        {
            variant = null;
            var mechs = candidates.Where(unit => unit.UnitClass == "BattleMech").ToArray();
            var pool = (mechs.Length == 0 ? candidates : mechs)
                .OrderBy(unit => unit.Pv).ThenBy(unit => unit.Id, StringComparer.Ordinal).ToArray();
            if (pool.Length == 0) return "No verified military equipment matches this faction and era.";
            int tier = (tableDie - 1) / 2;
            int start = tier * pool.Length / 3;
            int end = Math.Max(start + 1, (tier + 1) * pool.Length / 3);
            var random = new Random(Seed(CampaignEconomy.LotId(state.Id, state.Month, $"requisition/{tier}/{rowDie}")));
            variant = pool[random.Next(start, end)].Id;
            return null;
        }

        private static int Seed(Guid guid)
        {
            var bytes = guid.ToByteArray();
            return bytes[0] | bytes[1] << 8 | bytes[2] << 16 | bytes[3] << 24;
        }

        private static int? Rating(StrategicSystem world, string key, int date) =>
            int.TryParse(world.Rating(key, date)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int rating) &&
            rating is >= 1 and <= 5 ? rating : null;

        private static IReadOnlyDictionary<string, string[]> ReadRequisitionTables()
        {
            string path = Path.Combine(StrategicCatalogFile.Folder, "campaign-requisitions-v1.json");
            if (!File.Exists(path)) return new Dictionary<string, string[]>();
            try
            {
                var file = JsonConvert.DeserializeObject<Dictionary<string, string[]>>(File.ReadAllText(path));
                if (file == null || file.Any(entry => entry.Value?.Length != 18 || entry.Value.Any(string.IsNullOrWhiteSpace)))
                    throw new InvalidDataException("Each campaign requisition table needs three sets of six variant references.");
                return file;
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                UnityEngine.Debug.LogWarning("Local military purchase table unavailable: " + error.Message);
                return new Dictionary<string, string[]>();
            }
        }
    }
}
