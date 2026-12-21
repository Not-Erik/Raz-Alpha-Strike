using System;
using System.Globalization;

namespace AlphaStrike.Battlefield
{
    public enum StrategicMapMode { Political, Wealth, Technology, Industry, Population, Environment,
        Military, Economy, Logistics, Diplomacy, HistoricalClaims }

    public readonly struct StrategicPlanetaryProfile
    {
        public readonly StrategicSystem System;
        public readonly int Date;
        public StrategicPlanetaryProfile(StrategicSystem system, int date) => (System, Date) = (system, date);
        public StrategicFact Primary(string field) => System == null || System.Connector ? null :
            System.At(field, Date, System.Primary) ?? System.At(field, Date);
        public double? Temperature => Number("temperature");
        public double? Gravity => Number("gravity");
        public double? Water => Number("water");
        public string Atmosphere => Primary("atmosphere")?.Value;
        public string[] Biomes => Primary("biomes")?.Values ?? Primary("biome")?.Values ?? Array.Empty<string>();
        public decimal? Population
        {
            get
            {
                return decimal.TryParse(Primary("population")?.Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var count) && count >= 0 ? count : null;
            }
        }
        public string[] RecommendedBiomes()
        {
            if (Biomes.Length != 0) return Biomes;
            // Coarse, opt-in generation hints. Climate averages cannot establish actual terrain.
            if (System == null || System.Connector || Atmosphere != "BREATHABLE" || !Temperature.HasValue || !Water.HasValue)
                return Array.Empty<string>();
            if (Temperature < -15) return new[] { "Arctic" };
            if (Water < 12) return new[] { "Desert" };
            if (Temperature > 27 && Water > 45) return new[] { "Tropical", "Wetland" };
            return new[] { "Temperate" };
        }

        private double? Number(string field) =>
            double.TryParse(Primary(field)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
            !double.IsNaN(number) && !double.IsInfinity(number) ? number : null;
    }
}
