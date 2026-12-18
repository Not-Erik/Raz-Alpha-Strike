using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public readonly struct FlightStep : IEquatable<FlightStep>
    {
        public Hex Hex { get; }
        // Absolute board level of the unit base. Null means it is on the surface.
        public int? Altitude { get; }
        public FlightStep(Hex hex, int? altitude) { Hex = hex; Altitude = altitude; }
        public bool Equals(FlightStep other) => Hex.Equals(other.Hex) && Altitude == other.Altitude;
        public override bool Equals(object other) => other is FlightStep step && Equals(step);
        public override int GetHashCode() => HashCode.Combine(Hex, Altitude);
    }

    internal sealed class VtolRoutes
    {
        private readonly BattlefieldMap map;
        private readonly UnitRoster roster;
        private readonly UnitState unit;
        private readonly Dictionary<FlightStep, (int Cost, FlightStep Previous)> routes = new();
        private readonly Queue<FlightStep> frontier = new();
        private FlightStep origin;

        internal VtolRoutes(BattlefieldMap map, UnitRoster roster, UnitState unit)
        {
            this.map = map;
            this.roster = roster;
            this.unit = unit;
        }

        internal static int Surface(Tile tile) => tile.TerrainId == "water" ? tile.WaterSurface : tile.Elevation;
        internal static long Clearance(Tile tile) => (long)Surface(tile) +
            Math.Max(tile.BuildingHeight, tile.TerrainId is "woods" or "planted-fields" ? 2 : AdvancedTerrain.Density(tile.TerrainId) is var density && density > 0 ? (density == 3 ? 3 : 2) : 0);

        internal static bool SafeLanding(Tile tile, UnitProfile profile) => tile.BuildingHeight == 0 &&
            (tile.TerrainId is "clear" or "rough" or "planted-fields" or "ice" or "thin-ice" or "swamp" or "quicksand" or "paved" or "mud" or "sand" or "tundra" || (tile.TerrainId == "water" && profile.HasAbility("AMP")));

        internal void Search(FlightStep start, int budget, bool verticalOnly)
        {
            origin = start;
            routes.Clear();
            frontier.Clear();
            routes.Add(start, (0, start));
            if ((!start.Altitude.HasValue && !SafeLanding(map[start.Hex], unit.Definition.Profile)) ||
                !map.HasBridgeClearance(start.Hex, start.Altitude ?? Surface(map[start.Hex]), unit.Definition.Profile.Height)) return;
            frontier.Enqueue(start);
            // Each vertical level and horizontal hex costs two inches. Fixed expansion order
            // gives deterministic shortest paths, including climbs before a high obstacle.
            while (frontier.TryDequeue(out var from))
            {
                int cost = routes[from].Cost + 2;
                if (cost > budget) continue;
                int level = from.Altitude ?? Surface(map[from.Hex]);
                Offer(new FlightStep(from.Hex, level + 1), from, cost);
                if (!from.Altitude.HasValue) continue;
                Offer(new FlightStep(from.Hex, level - 1), from, cost);
                if (verticalOnly) continue;
                for (int side = 0; side < 6; side++)
                    Offer(new FlightStep(from.Hex.Neighbor((HexDirection)side), level), from, cost);
            }
        }

        private void Offer(FlightStep to, FlightStep from, int cost)
        {
            if (!map.Contains(to.Hex) || to.Altitude <= Clearance(map[to.Hex]) || routes.ContainsKey(to)) return;
            if (!map.HasBridgeClearance(to.Hex, to.Altitude.Value, unit.Definition.Profile.Height)) return;
            if (roster.TryGet(to.Hex, out var other) && other.Team != unit.Team &&
                other.LevelOn(map[to.Hex]) == to.Altitude) return;
            routes.Add(to, (cost, from));
            frontier.Enqueue(to);
        }

        internal bool TryCost(FlightStep destination, int budget, out FlightStep airEnd, out int cost)
        {
            airEnd = destination;
            cost = 0;
            if (!map.Contains(destination.Hex)) return false;
            if (!destination.Altitude.HasValue && !destination.Equals(origin))
            {
                var tile = map[destination.Hex];
                // Descent to the base is the deliberate landing attempt, including
                // the prohibited woods/water case. A rooftop is outside this adapter.
                if (tile.BuildingHeight > 0) return false;
                int level = checked((int)Clearance(tile) + 1);
                var spans = map.BridgesAt(destination.Hex);
                for (int i = 0; i < spans.Count; i++)
                    if (!spans[i].Collapsed && level >= spans[i].DeckLevel) return false;
                if (!map.HasBridgeClearance(destination.Hex, level, unit.Definition.Profile.Height)) return false;
                airEnd = new FlightStep(destination.Hex, level);
                cost = 2 * (airEnd.Altitude.Value - Surface(tile));
            }
            if (!routes.TryGetValue(airEnd, out var route) || route.Cost > budget - cost) return false;
            cost += route.Cost;
            return true;
        }

        internal bool Preview(FlightStep destination, int budget, List<FlightStep> output, out int cost)
        {
            output.Clear();
            if (!TryCost(destination, budget, out var at, out cost)) return false;
            if (!at.Equals(destination)) output.Add(destination);
            while (!at.Equals(origin))
            {
                output.Add(at);
                at = routes[at].Previous;
            }
            output.Add(origin);
            output.Reverse();
            return true;
        }
    }
}
