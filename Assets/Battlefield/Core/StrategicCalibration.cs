using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum StrategicHub { None, Industrial, Regional, Primary }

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
            var capitals = catalog.Factions.ToDictionary(faction => faction.Id, faction =>
                (Id: faction.ValueAt("capitalId", date, faction.CapitalSystemId),
                    Name: faction.ValueAt("capital", date, faction.Capital)), StringComparer.Ordinal);
            Systems = worlds.Select(BuildSystem).ToArray();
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
                var population = profile.Population;
                bool knownEmpty = state is StrategicOwnership.Abandoned or StrategicOwnership.Undiscovered || population == 0;
                bool inhabited = !knownEmpty && (population > 0 || owner != null || claims.Length > 0);
                var ratings = Ratings(profile);
                var specifiedEconomy = profile.Primary("economicTier");
                int? economyOverride = Tier(specifiedEconomy);
                int economy = economyOverride ?? (inhabited ? EconomicTier(ratings, population, settings.EconomyWeights) : 0);
                bool capital = owner != null && capitals.TryGetValue(owner, out var seat) &&
                    (seat.Id != null ? seat.Id == system.Id : string.Equals(seat.Name, system.NameAt(date), StringComparison.OrdinalIgnoreCase));
                bool border = owner != null && Graph.Connections(system.Id).Any(edge =>
                    !edge.System.Connector && ownership.TryGetValue(edge.System.Id, out var neighboring) &&
                    neighboring.State == StrategicOwnership.Owned && neighboring.Owners[0] != owner);
                var specifiedGarrison = profile.Primary("garrisonTier");
                int? garrisonOverride = Tier(specifiedGarrison);
                bool regional = bool.TryParse(profile.Primary("regionalCapital")?.Value, out bool marked) ? marked :
                    date is >= 27500101 and <= 30671231 && owner is "FS" or "FC" &&
                    system.Id is "mekhq:system:Robinson" or "mekhq:system:New Syrtis";
                int garrison = garrisonOverride ?? (!inhabited ? 0 : capital ? 6 : regional ? 5 : economy >= 5 ? 4 : border ? 3 :
                    population is > 0 and < 10_000_000 ? 1 : 2);
                int capacity = settings.GarrisonCapacity[garrison];
                int strength = Number(profile.Primary("garrisonPv")?.Value) ?? (owner == null ? 0 : capacity);
                int regular = Number(profile.Primary("regularGarrisonPv")?.Value) ?? 0;
                if (regular > strength || strength > capacity)
                    throw new ArgumentException($"Invalid starting garrison for {system.Id}.");
                return new StrategicSystemSeed
                {
                    Id = system.Id, Owner = owner, Claimants = claims, Inhabited = inhabited, Economy = economy, Garrison = garrison,
                    InitialGarrison = strength, InitialRegular = regular,
                    EconomyEvidence = economyOverride.HasValue ? specifiedEconomy.Evidence : ratings.Any(rating => rating.HasValue)
                        ? StrategicEvidence.Inferred : StrategicEvidence.Procedural,
                    GarrisonEvidence = garrisonOverride.HasValue ? specifiedGarrison.Evidence : StrategicEvidence.Inferred,
                    GrossOverride = Number(profile.Primary("grossMilitaryProduction")?.Value),
                    Hub = Enum.TryParse(profile.Primary("logisticsHub")?.Value, true, out StrategicHub hub) && Enum.IsDefined(typeof(StrategicHub), hub)
                        ? hub : !inhabited ? StrategicHub.None : garrison == 6 ? StrategicHub.Primary :
                            garrison == 5 ? StrategicHub.Regional : garrison == 4 ? StrategicHub.Industrial : StrategicHub.None
                };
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
