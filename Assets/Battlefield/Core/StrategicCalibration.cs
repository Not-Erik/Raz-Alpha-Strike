using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum StrategicHub { None, Industrial, Regional, Primary }
    public enum StrategicHubOrigin { None, Documented, Override, Capital, IndustrialGrades, Coverage }

    public sealed class StrategicParameters
    {
        public int[] GarrisonCapacity = { 0, 300, 600, 900, 1800, 2700, 8100 };
        public int[] GrossProduction = { 0, 2, 4, 10, 20, 40, 80 };
        public int[] EconomyWeights = { 35, 30, 20, 10, 5 };
        public int ReferenceCompaniesPerSystem = 3;
        public int MinimumRegularReference = 300;
        public int ClanOffMapReference = 8100;
        public int MajorFactionWorldThreshold = 100;
        public int HistoricalProductionReserveYears = 7;
        public int WarForcePercent = 150;
        public int OrdinaryReinforcementPercent = 12;
        public int DisputeDefenseReinforcementPercent = 8;
        public int DisputeMobilizationPercent = 85;
        public int DisputeSupplementPercent = 75;
        public int WarOpeningPercent = 50;
        public int AbandonAfterMonths = 3;
        public int[] DisputeThresholds = { 0, 1, 1, 2, 3 };

        public void Validate()
        {
            if (!Table(GarrisonCapacity) || !Table(GrossProduction) || EconomyWeights?.Length != 5 ||
                EconomyWeights.Any(weight => weight < 0) || EconomyWeights.Sum() != 100 ||
                ReferenceCompaniesPerSystem < 0 || MinimumRegularReference < 0 || ClanOffMapReference < 0 ||
                MajorFactionWorldThreshold < 1 || HistoricalProductionReserveYears < 0 || WarForcePercent < 100 ||
                !Percent(OrdinaryReinforcementPercent) || !Percent(DisputeDefenseReinforcementPercent) || !Percent(DisputeMobilizationPercent) ||
                !Percent(DisputeSupplementPercent) || !Percent(WarOpeningPercent) || AbandonAfterMonths < 1 ||
                DisputeThresholds?.Length != 5 || DisputeThresholds[0] != 0 ||
                DisputeThresholds.Any(value => value is < 0 or > 1000))
                throw new ArgumentException("Invalid strategic simulation parameters.");

            static bool Table(int[] values) => values?.Length == 7 && values[0] == 0 &&
                values.SequenceEqual(values.OrderBy(value => value));
            static bool Percent(int value) => value is >= 0 and <= 100;
        }
    }

    public sealed class StrategicSystemSeed
    {
        public string Id, Owner;
        public string[] Claimants;
        public bool Inhabited;
        public int Economy, Garrison, InitialGarrison, InitialRegular;
        public StrategicHub Hub;
        public StrategicHubOrigin HubOrigin;
        public StrategicEvidence EconomyEvidence, GarrisonEvidence;
        public int? GrossOverride;
    }

    public sealed class StrategicFactionSeed
    {
        public string Id;
        public int Reference, GarrisonRegular, OpeningOperations, OpeningReserves;
        public StrategicEvidence Evidence;
    }

    public sealed class StrategicCalibration
    {
        private static readonly int[] MapEconomyWeights = new StrategicParameters().EconomyWeights;
        public StrategicSystemSeed[] Systems { get; }
        public StrategicFactionSeed[] Factions { get; }
        public StrategicJumpGraph Graph { get; }

        public static int FormationPv(int lances, int companies, int battalions, int regiments, int brigades)
        {
            if (lances < 0 || companies < 0 || battalions < 0 || regiments < 0 || brigades < 0)
                throw new ArgumentOutOfRangeException(nameof(lances));
            return checked(100 * lances + 300 * companies + 900 * battalions + 2700 * regiments + 8100 * brigades);
        }

        public StrategicCalibration(StrategicCatalog catalog, int date, StrategicParameters settings, StrategicJumpGraph graph = null)
        {
            if (!StrategicDate.Valid(date)) throw new ArgumentException("A valid starting date is required.", nameof(date));
            settings.Validate();
            Graph = graph ?? new StrategicJumpGraph(catalog.Systems);
            var worlds = catalog.Systems.Where(system => !system.Connector).OrderBy(system => system.Id, StringComparer.Ordinal).ToArray();
            var ownership = worlds.ToDictionary(system => system.Id, system => system.Ownership(date), StringComparer.Ordinal);
            var capitals = Seats(catalog.Factions, date);
            Systems = worlds.Select(BuildSystem).ToArray();
            var hubs = PlanHubs(catalog, date, Graph, Systems.Select(s => (s.Id, s.Owner, s.Inhabited)));
            foreach (var system in Systems)
                (system.Hub, system.HubOrigin) = hubs.GetValueOrDefault(system.Id);
            var held = Systems.Where(system => system.Owner != null).ToLookup(system => system.Owner, StringComparer.Ordinal);
            var sharedClaims = Systems.Where(system => system.Inhabited && system.Claimants.Length > 1)
                .SelectMany(system => system.Claimants.Select(id => (id, Share: 1m / system.Claimants.Length)))
                .ToLookup(row => row.id, StringComparer.Ordinal);
            Factions = catalog.Factions.Concat(held.Select(group => group.Key).Where(id => !catalog.Factions.Any(faction => faction.Id == id))
                    .Select(id => new StrategicFaction { Id = id })).OrderBy(faction => faction.Id, StringComparer.Ordinal)
                .Select(faction =>
                {
                    var controlled = held[faction.Id];
                    int regular = controlled.Sum(world => world.InitialRegular);
                    int operations = Number(faction.ValueAt("openingCommittedPv", date, null)) ?? 0;
                    int? documented = Number(faction.ValueAt("regularReferencePv", date, null));
                    int fallback = controlled.Any() ? Math.Max(settings.MinimumRegularReference,
                        FormationPv(0, checked(controlled.Count() * settings.ReferenceCompaniesPerSystem), 0, 0, 0)) : 0;
                    if (controlled.Count() >= settings.MajorFactionWorldThreshold)
                    {
                        int annual = checked(12 * controlled.Sum(world => (world.GrossOverride ?? settings.GrossProduction[world.Economy]) / 2));
                        fallback = Math.Max(fallback, checked(annual * settings.HistoricalProductionReserveYears));
                    }
                    if (faction.Name?.StartsWith("Clan ", StringComparison.OrdinalIgnoreCase) == true &&
                        (controlled.Any() || sharedClaims.Contains(faction.Id)))
                        fallback = Math.Max(fallback, checked(settings.ClanOffMapReference +
                            (int)(sharedClaims[faction.Id].Sum(row => row.Share) * 300 * settings.ReferenceCompaniesPerSystem)));
                    int strength = documented ?? Math.Max(fallback, checked(regular + operations));
                    if ((long)regular + operations > strength)
                        throw new ArgumentException($"Opening commitments exceed reference military PV for {faction.Id}.");
                    return new StrategicFactionSeed
                    {
                        Id = faction.Id, Reference = strength, GarrisonRegular = regular, OpeningOperations = operations,
                        OpeningReserves = strength - regular - operations,
                        Evidence = documented.HasValue
                            ? faction.Facts.Last(fact => fact.Key == "regularReferencePv" && fact.Date <= date).Evidence
                            : StrategicEvidence.Procedural
                    };
                }).ToArray();

            StrategicSystemSeed BuildSystem(StrategicSystem system)
            {
                var (state, claims) = ownership[system.Id];
                string owner = state is StrategicOwnership.Owned or StrategicOwnership.Independent ? claims[0] : null;
                var profile = new StrategicPlanetaryProfile(system, date);
                var site = EvaluateSite(profile, state, claims, owner, capitals, settings.EconomyWeights);
                int garrison = site.Garrison;
                // Border proximity raises ordinary garrisons, but cannot qualify a world as a hub.
                if (site.Inhabited && garrison is 1 or 2 && !site.GarrisonOverridden &&
                    owner != null && Graph.Connections(system.Id).Any(edge =>
                    !edge.System.Connector && ownership.TryGetValue(edge.System.Id, out var neighboring) &&
                    neighboring.State == StrategicOwnership.Owned && neighboring.Owners[0] != owner))
                    garrison = 3;
                int capacity = settings.GarrisonCapacity[garrison];
                int strength = Number(profile.Primary("garrisonPv")?.Value) ?? (owner == null ? 0 : capacity);
                int regular = Number(profile.Primary("regularGarrisonPv")?.Value) ?? 0;
                if (regular > strength || strength > capacity)
                    throw new ArgumentException($"Invalid starting garrison for {system.Id}.");
                return new StrategicSystemSeed
                {
                    Id = system.Id, Owner = owner, Claimants = claims, Inhabited = site.Inhabited, Economy = site.Economy, Garrison = garrison,
                    InitialGarrison = strength, InitialRegular = regular,
                    EconomyEvidence = site.EconomyEvidence, GarrisonEvidence = site.GarrisonEvidence,
                    GrossOverride = Number(profile.Primary("grossMilitaryProduction")?.Value)
                };
            }
        }

        public static IReadOnlyDictionary<string, (bool Inhabited, bool KnownEmpty, StrategicHub Hub, StrategicHubOrigin Origin)> HistoricalSites(
            StrategicCatalog catalog, StrategicSnapshot snapshot, StrategicJumpGraph graph = null)
        {
            var capitals = Seats(catalog.Factions, snapshot.Date);
            var sites = new List<(string Id, string Owner, bool Inhabited)>();
            var result = new Dictionary<string, (bool, bool, StrategicHub, StrategicHubOrigin)>(snapshot.Ownership.Count, StringComparer.Ordinal);
            foreach (var (id, claim) in snapshot.Ownership)
            {
                string owner = claim.State is StrategicOwnership.Owned or StrategicOwnership.Independent ? claim.Owners[0] : null;
                var profile = new StrategicPlanetaryProfile(claim.System, snapshot.Date);
                var site = EvaluateSite(profile, claim.State, claim.Owners, owner, capitals, MapEconomyWeights);
                sites.Add((id, owner, site.Inhabited));
                result.Add(id, (site.Inhabited, site.KnownEmpty, StrategicHub.None, StrategicHubOrigin.None));
            }
            var hubs = PlanHubs(catalog, snapshot.Date, graph ?? new StrategicJumpGraph(catalog.Systems), sites);
            foreach (var (id, hub) in hubs)
                result[id] = (true, false, hub.Hub, hub.Origin);
            return result;
        }

        internal static Dictionary<string, (string Id, string Name)> Seats(IEnumerable<StrategicFaction> factions, int date) =>
            factions.ToDictionary(faction => faction.Id, faction => (faction.ValueAt("capitalId", date, faction.CapitalSystemId),
                faction.ValueAt("capital", date, faction.Capital)), StringComparer.Ordinal);

        internal static bool KnownEmpty(StrategicOwnership state, decimal? population) =>
            state is StrategicOwnership.Abandoned or StrategicOwnership.Undiscovered || population == 0;

        private static (bool Inhabited, bool KnownEmpty, int Economy, int Garrison, bool GarrisonOverridden,
            StrategicEvidence EconomyEvidence, StrategicEvidence GarrisonEvidence) EvaluateSite(
            StrategicPlanetaryProfile profile, StrategicOwnership state,
            string[] claims, string owner, Dictionary<string, (string Id, string Name)> capitals, int[] economyWeights)
        {
            var population = profile.Population;
            bool knownEmpty = KnownEmpty(state, population);
            bool inhabited = !knownEmpty && (population > 0 || owner != null || claims.Length > 0);
            var ratings = Ratings(profile);
            var specifiedEconomy = profile.Primary("economicTier");
            int? economyOverride = Tier(specifiedEconomy);
            int economy = economyOverride ?? (inhabited ? EconomicTier(ratings, population, economyWeights) : 0);
            var (capital, regional) = SeatsAt(profile, owner, capitals);
            var specifiedGarrison = profile.Primary("garrisonTier");
            int? garrisonOverride = Tier(specifiedGarrison);
            int garrison = garrisonOverride ?? (!inhabited ? 0 : capital ? 6 : regional ? 5 : economy >= 5 ? 4 :
                population is > 0 and < 10_000_000 ? 1 : 2);
            return (inhabited, knownEmpty, economy, garrison, garrisonOverride.HasValue,
                economyOverride.HasValue ? specifiedEconomy.Evidence : ratings.Any(rating => rating.HasValue)
                    ? StrategicEvidence.Inferred : StrategicEvidence.Procedural,
                garrisonOverride.HasValue ? specifiedGarrison.Evidence : StrategicEvidence.Inferred);
        }

        private static (bool Capital, bool Regional) SeatsAt(StrategicPlanetaryProfile profile, string owner,
            Dictionary<string, (string Id, string Name)> capitals)
        {
            var system = profile.System;
            bool capital = owner != null && capitals.TryGetValue(owner, out var seat) &&
                (seat.Id != null ? seat.Id == system.Id : string.Equals(seat.Name, system.NameAt(profile.Date), StringComparison.OrdinalIgnoreCase));
            bool regional = bool.TryParse(profile.Primary("regionalCapital")?.Value, out bool marked) ? marked :
                profile.Date is >= 27500101 and <= 30671231 && owner is "FS" or "FC" &&
                system.Id is "mekhq:system:Robinson" or "mekhq:system:New Syrtis";
            return (capital, regional);
        }

        internal static Dictionary<string, (StrategicHub Hub, StrategicHubOrigin Origin)> PlanHubs(
            StrategicCatalog catalog, int date, StrategicJumpGraph graph, IEnumerable<(string Id, string Owner, bool Inhabited)> worlds)
        {
            var seats = Seats(catalog.Factions, date);
            var systems = catalog.Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);
            var hubs = new Dictionary<string, (StrategicHub Hub, StrategicHubOrigin Origin)>(StringComparer.Ordinal);
            var inhabited = worlds.Where(w => w.Inhabited && systems.ContainsKey(w.Id)).ToArray();
            foreach (var world in inhabited)
            {
                var designation = ClassifyHub(new StrategicPlanetaryProfile(systems[world.Id], date), world.Owner, seats);
                if (designation.Origin != StrategicHubOrigin.None) hubs.Add(world.Id, designation);
            }
            foreach (var faction in inhabited.Where(w => w.Owner != null && w.Owner != "IND" && seats.ContainsKey(w.Owner))
                         .GroupBy(w => w.Owner))
            {
                var region = faction.Select(w => systems[w.Id]).OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();
                var existing = region.Where(s => hubs.GetValueOrDefault(s.Id).Hub != StrategicHub.None).ToList();
                // Documented sites are never removed. The budget only limits additional coverage hubs.
                int target = (region.Length + 11) / 12;
                if (region.Length >= 8) target = Math.Max(2, target);
                if (region.Length < 3 || existing.Count >= target) continue;
                var friendly = region.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
                var candidates = new List<(StrategicSystem Site, int Merit, StrategicHub Type)>();
                foreach (var site in region)
                {
                    if (hubs.ContainsKey(site.Id)) continue;
                    var profile = new StrategicPlanetaryProfile(site, date);
                    var ratings = Ratings(profile);
                    int industry = ratings[0] ?? 0, output = ratings[1] ?? 0;
                    decimal population = profile.Population ?? 0;
                    decimal populationFloor = region.Length < 100 ? 10_000_000 : 100_000_000;
                    if (industry < 4 && population < populationFloor) continue;
                    var links = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var edge in graph.Connections(site.Id))
                    {
                        if (friendly.Contains(edge.System.Id)) links.Add(edge.System.Id);
                        if (!edge.System.Connector) continue;
                        foreach (var next in graph.Connections(edge.System.Id))
                            if (next.System.Id != site.Id && friendly.Contains(next.System.Id)) links.Add(next.System.Id);
                    }
                    if (links.Count < 2) continue;
                    int populationScore = population > 0 ? (int)Math.Clamp(Math.Log10((double)population), 0, 10) : 0;
                    int merit = 3 * industry + 2 * output + populationScore + Math.Min(links.Count, 12);
                    candidates.Add((site, merit, industry >= 5 && output >= 4 ? StrategicHub.Industrial : StrategicHub.Regional));
                }
                const int radiusSquared = 60 * 60;
                var uncovered = region.Where(site => !existing.Any(hub => Distance(site, hub) <= radiusSquared)).ToList();
                while (existing.Count < target && uncovered.Count > 0)
                {
                    int bestScore = 0;
                    (StrategicSystem Site, int Merit, StrategicHub Type) best = default;
                    foreach (var candidate in candidates)
                    {
                        if (existing.Any(hub => Distance(candidate.Site, hub) < 45 * 45)) continue;
                        int served = 0;
                        foreach (var site in uncovered)
                            if (Distance(candidate.Site, site) <= radiusSquared) served++;
                        if (served == 0) continue;
                        int score = 4 * served + candidate.Merit;
                        if (score <= bestScore) continue;
                        bestScore = score;
                        best = candidate;
                    }
                    if (best.Site == null) break;
                    hubs.Add(best.Site.Id, (best.Type, StrategicHubOrigin.Coverage));
                    existing.Add(best.Site);
                    uncovered.RemoveAll(site => Distance(best.Site, site) <= radiusSquared);
                }
            }
            return hubs;

            static double Distance(StrategicSystem a, StrategicSystem b) => StrategicHex.Squared(a.X, a.Y, b.X, b.Y);
        }

        private static (StrategicHub Hub, StrategicHubOrigin Origin) ClassifyHub(StrategicPlanetaryProfile profile,
            string owner, Dictionary<string, (string Id, string Name)> capitals)
        {
            var specified = profile.Primary("logisticsHub");
            if (specified != null && specified.Evidence is StrategicEvidence.Source or StrategicEvidence.Override &&
                Enum.TryParse(specified.Value, true, out StrategicHub hub) && Enum.IsDefined(typeof(StrategicHub), hub))
                return (hub, specified.Evidence == StrategicEvidence.Override ? StrategicHubOrigin.Override : StrategicHubOrigin.Documented);
            if (owner == null) return default;
            var (capital, regional) = SeatsAt(profile, owner, capitals);
            if (capital) return (StrategicHub.Primary, StrategicHubOrigin.Capital);
            if (regional) return (StrategicHub.Regional, StrategicHubOrigin.Capital);

            // The economic score includes population, agriculture and technology. It cannot establish industrial capacity.
            // Require the highest recorded industry and output grades together, or an explicit hub designation.
            var industrial = profile.Primary("socioIndustrial");
            var grades = industrial?.Value?.Split('-');
            return HighestGrade("industry", 1) && HighestGrade("output", 3)
                ? (StrategicHub.Industrial, StrategicHubOrigin.IndustrialGrades) : default;

            bool HighestGrade(string key, int index)
            {
                var value = profile.Primary(key);
                if (value != null) return value.Evidence is StrategicEvidence.Source or StrategicEvidence.Override && value.Value == "5";
                return industrial != null && industrial.Evidence is StrategicEvidence.Source or StrategicEvidence.Override &&
                    grades?.Length == 5 && grades[index] == "A";
            }
        }


        private static int? Tier(StrategicFact fact) => Number(fact?.Value) is int value && value <= 6 ? value : null;
        private static int? Number(string value) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0 ? parsed : null;

        private static int?[] Ratings(StrategicPlanetaryProfile profile)
        {
            var grades = profile.Primary("socioIndustrial")?.Value?.Split('-');
            var index = new[] { 1, 3, 0, 2, 4 };
            var names = new[] { "industry", "output", "technology", "rawMaterials", "agriculture" };
            return names.Select((key, i) =>
            {
                if (Number(profile.Primary(key)?.Value) is int rating && rating <= 5) return (int?)(rating + 1);
                var field = grades?.Length == 5 ? grades[index[i]] : null;
                return field?.Length == 1 && field[0] is >= 'A' and <= 'F' ? 6 - (field[0] - 'A') :
                    field is "ADVANCED" or "A+" ? 6 : field == "REGRESSED" ? 1 : (int?)null;
            }).ToArray();
        }

        private static int EconomicTier(int?[] ratings, decimal? population, int[] weights)
        {
            int knownWeight = 0, weighted = 0;
            for (int i = 0; i < ratings.Length; i++)
                if (ratings[i] is int value)
                {
                    knownWeight += weights[i];
                    weighted += value * weights[i];
                }
            double baseTier = knownWeight == 0 ? 2 : (double)weighted / knownWeight;
            double populationAdjustment = population is > 0
                ? Math.Clamp((Math.Log10((double)population) - 8) * .25, -.5, .5) : 0;
            return Math.Clamp((int)Math.Round(baseTier + populationAdjustment, MidpointRounding.AwayFromZero), 1, 6);
        }
    }
}
