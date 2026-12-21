using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    internal sealed class BridgeRoutes
    {
        internal delegate bool GroundEdge(Hex from, Hex to, out int cost);

        private readonly BattlefieldMap map;
        private readonly UnitRoster roster;
        private readonly UnitState unit;
        private readonly GroundEdge groundEdge;
        private readonly Dictionary<FlightStep, (int Cost, FlightStep Parent, bool Minimum)> routes = new();
        private readonly SortedSet<(int Cost, int Order)> frontier = new();
        private readonly List<FlightStep> queued = new();
        private FlightStep origin;
        private int searchBudget;
        private readonly bool swimming, pavementOnly;
        [CheckpointOptional] private readonly bool crossEnemy;


        internal BridgeRoutes(BattlefieldMap map, UnitRoster roster, UnitState unit, GroundEdge groundEdge, bool swimming = false,
            bool pavementOnly = false, bool crossEnemy = false)
        {
            this.map = map;
            this.roster = roster;
            this.unit = unit;
            this.groundEdge = groundEdge;
            this.swimming = swimming;
            this.pavementOnly = pavementOnly;
            this.crossEnemy = crossEnemy;
        }

        internal void Search(FlightStep start, int budget, bool minimumEnabled, bool actualOrigin)
        {
            origin = start;
            searchBudget = budget;
            routes.Clear();
            frontier.Clear();
            queued.Clear();
            routes.Add(start, (0, start, false));
            Enqueue(start, 0);
            while (frontier.Count > 0)
            {
                var priority = frontier.Min;
                frontier.Remove(priority);
                var from = queued[priority.Order];
                if (routes[from].Cost != priority.Cost) continue;
                var bridge = AtDeck(from);
                if ((!actualOrigin || !from.Equals(origin)) && bridge != null && (unit.Definition.Profile?.Size ?? 1) > bridge.MaximumSize)
                    continue;
                OfferNeighbors(from, priority.Cost, budget, false);
            }
            if (minimumEnabled) OfferNeighbors(start, 0, budget, true);
        }

        private BattlefieldBridge AtDeck(FlightStep step) =>
            !swimming && step.Altitude is { } level ? map.LiveBridgeAt(step.Hex, level) : null;

        internal bool IsPaved(FlightStep step) => AtDeck(step) != null ||
            !step.Altitude.HasValue && map[step.Hex].TerrainId == "paved";

        private int Level(FlightStep step) => step.Altitude ?? GroundMovement.Level(map[step.Hex], unit.Definition.Profile);

        private void OfferNeighbors(FlightStep from, int prior, int budget, bool minimum)
        {
            if (swimming)
            {
                int level = Level(from);
                OfferWater(from.Hex, (long)level + 1);
                OfferWater(from.Hex, (long)level - 1);
                for (int side = 0; side < 6; side++) OfferWater(from.Hex.Neighbor((HexDirection)side), level);
                return;
            }
            for (int side = 0; side < 6; side++)
            {
                var next = from.Hex.Neighbor((HexDirection)side);
                if (!map.Contains(next)) continue;
                Offer(from, new FlightStep(next, null), prior, budget, minimum);
                if (map.IsRooftopConnection(next) && map.RoofLevel(next) is { } roof)
                    Offer(from, new FlightStep(next, roof), prior, budget, minimum);
                var spans = map.BridgesAt(next);
                for (int i = 0; i < spans.Count; i++)
                    if (!spans[i].Collapsed) Offer(from, new FlightStep(next, spans[i].DeckLevel), prior, budget, minimum);
            }

            void OfferWater(Hex hex, long level)
            {
                if (!map.Contains(hex)) return;
                var tile = map[hex];
                if (tile.TerrainId != "water" || level < tile.Elevation || level > tile.WaterSurface) return;
                Offer(from, new FlightStep(hex, level == tile.WaterSurface ? null : (int)level), prior, budget, false);
            }
        }

        private void Offer(FlightStep from, FlightStep to, int prior, int budget, bool minimum)
        {
            if (pavementOnly && !IsPaved(to) || !TryEdge(from, to, out int cost) || !minimum && cost > budget - prior) return;
            int total = minimum ? budget : prior + cost;
            if (routes.TryGetValue(to, out var existing) && (minimum || existing.Cost <= total)) return;
            routes[to] = (total, from, minimum);
            if (!minimum) Enqueue(to, total);
        }

        private void Enqueue(FlightStep step, int cost)
        {
            frontier.Add((cost, queued.Count));
            queued.Add(step);
        }

        internal bool TryEdge(FlightStep from, FlightStep to, out int cost)
        {
            cost = 0;
            var fromBridge = AtDeck(from);
            var toBridge = AtDeck(to);
            var profile = unit.Definition.Profile;
            int level = Level(to);
            int height = profile?.Height ?? 2;
            if (!map.HasBridgeClearance(to.Hex, level, height, toBridge != null)) return false;
            if (!crossEnemy && roster.TryGet(to.Hex, out var occupant) && occupant != unit && occupant.Team != unit.Team)
            {
                int other = occupant.LevelOn(map[to.Hex]);
                if ((long)level + height > other && (long)other + (occupant.Definition.Profile?.Height ?? 2) > level)
                    return false;
            }
            if (swimming)
            {
                cost = 2;
                return true;
            }
            if (!from.Altitude.HasValue && !to.Altitude.HasValue) return groundEdge(from.Hex, to.Hex, out cost);
            if ((!from.Altitude.HasValue && map.BuildingAt(from.Hex) is { Collapsed: false }) ||
                (!to.Altitude.HasValue && map.BuildingAt(to.Hex) is { Collapsed: false })) return false;
            bool connected = fromBridge != null && fromBridge == toBridge ||
                fromBridge != null && toBridge == null && fromBridge.Connects(from.Hex, to.Hex, to.Altitude.HasValue) ||
                toBridge != null && fromBridge == null && toBridge.Connects(to.Hex, from.Hex, from.Altitude.HasValue) ||
                from.Altitude.HasValue && fromBridge == null && !to.Altitude.HasValue;
            if (!connected) return false;
            if (from.Altitude.HasValue && fromBridge == null && !to.Altitude.HasValue && profile?.IsInfantry == true)
            {
                if (!GroundMovement.TryUnitCost(map[from.Hex], map[to.Hex], unit, out cost)) return false;
                cost += map[from.Hex].BuildingHeight;
                return true;
            }
            var start = from.Altitude.HasValue ? new Tile("paved", Level(from)) : map[from.Hex];
            var end = to.Altitude.HasValue ? new Tile("paved", level) : map[to.Hex];
            return GroundMovement.TryUnitCost(start, end, unit, out cost);
        }

        internal bool TryPath(FlightStep target, List<FlightStep> output, out int cost, out bool minimum)
        {
            cost = 0;
            minimum = false;
            if (!routes.TryGetValue(target, out var route)) return false;
            cost = route.Cost;
            minimum = route.Minimum;
            if (output != null)
            {
                output.Clear();
                for (var at = target; ; at = routes[at].Parent)
                {
                    output.Add(at);
                    if (at.Equals(origin)) break;
                }
                output.Reverse();
            }
            return true;
        }

        internal bool TryPath(Hex target, BridgeRoutePreference preference, List<FlightStep> output, out int cost, out bool minimum)
        {
            return TryPath(Choose(target, preference), output, out cost, out minimum);
        }

        internal int? DestinationElevation(Hex target, BridgeRoutePreference preference) => Choose(target, preference).Altitude;

        private FlightStep Choose(Hex target, BridgeRoutePreference preference)
        {
            var best = new FlightStep(target, null);
            if (preference == BridgeRoutePreference.Below) return best;
            bool hasGround = routes.TryGetValue(best, out var ground) && preference != BridgeRoutePreference.Deck;
            int bestCost = hasGround ? ground.Cost : int.MaxValue;
            bool bestMinimum = hasGround && ground.Minimum;
            if (map.IsRooftopConnection(target) && map.RoofLevel(target) is { } roof) Consider(roof);
            if (swimming)
            {
                var tile = map[target];
                if (tile.TerrainId == "water")
                    for (long level = (long)tile.WaterSurface - 1;
                        level >= Math.Max(tile.Elevation, (long)Level(origin) - searchBudget / 2); level--)
                        Consider((int)level);
            }
            else
            {
                var spans = map.BridgesAt(target);
                for (int i = 0; i < spans.Count; i++)
                    if (!spans[i].Collapsed) Consider(spans[i].DeckLevel);
            }
            return best;

            void Consider(int level)
            {
                var step = new FlightStep(target, level);
                if (!routes.TryGetValue(step, out var candidate) || candidate.Cost > bestCost ||
                    candidate.Cost == bestCost && (!bestMinimum || candidate.Minimum)) return;
                best = step;
                bestCost = candidate.Cost;
                bestMinimum = candidate.Minimum;
            }
        }
    }
}
