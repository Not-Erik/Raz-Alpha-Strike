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
        private readonly int[] distance, parent;
        private readonly bool[] visited;
        private int origin;

        internal BridgeRoutes(BattlefieldMap map, UnitRoster roster, UnitState unit, GroundEdge groundEdge)
        {
            this.map = map;
            this.roster = roster;
            this.unit = unit;
            this.groundEdge = groundEdge;
            distance = new int[map.Count * 2];
            parent = new int[distance.Length];
            visited = new bool[distance.Length];
        }

        private int Index(Hex hex, bool upper)
        {
            var (column, row) = hex.ToOffset();
            return row * map.Width + column + (upper ? map.Count : 0);
        }

        private Hex At(int index)
        {
            index %= map.Count;
            return Hex.FromOffset(index % map.Width, index / map.Width);
        }

        private int? Elevation(int index) => index >= map.Count ? map.UpperSurface(At(index)) : null;

        internal void Search(Hex start, bool upper, int budget, bool minimumEnabled, bool actualOrigin)
        {
            origin = Index(start, upper);
            Array.Fill(distance, int.MaxValue);
            Array.Fill(parent, -1);
            Array.Clear(visited, 0, visited.Length);
            distance[origin] = 0;
            while (true)
            {
                int current = -1, cost = int.MaxValue;
                for (int i = 0; i < distance.Length; i++)
                    if (!visited[i] && distance[i] < cost)
                    {
                        current = i;
                        cost = distance[i];
                    }
                if (current < 0) break;
                visited[current] = true;
                var from = At(current);
                bool high = current >= map.Count;
                if ((!actualOrigin || current != origin) && high && map.LiveBridgeAt(from) is { } bridge && Size > bridge.MaximumSize) continue;
                for (int side = 0; side < 6; side++)
                {
                    var next = from.Neighbor((HexDirection)side);
                    if (!map.Contains(next)) continue;
                    Offer(current, from, next, high, false, cost, budget);
                    if (map.UpperSurface(next).HasValue) Offer(current, from, next, high, true, cost, budget);
                }
            }
            if (!minimumEnabled) return;
            for (int side = 0; side < 6; side++)
            {
                var next = start.Neighbor((HexDirection)side);
                if (map.Contains(next))
                {
                    TryMinimum(start, next, upper, false, budget);
                    if (map.UpperSurface(next).HasValue) TryMinimum(start, next, upper, true, budget);
                }
            }
        }

        private int Size => unit.Definition.Profile?.Size ?? 1;

        private void Offer(int fromIndex, Hex from, Hex to, bool fromUpper, bool toUpper, int prior, int budget)
        {
            if (!TryEdge(from, to, fromUpper, toUpper, out int cost) || cost > budget - prior) return;
            int index = Index(to, toUpper);
            if (prior + cost >= distance[index]) return;
            parent[index] = fromIndex;
            distance[index] = prior + cost;
        }

        private void TryMinimum(Hex from, Hex to, bool fromUpper, bool toUpper, int budget)
        {
            int index = Index(to, toUpper);
            if (distance[index] != int.MaxValue || !TryEdge(from, to, fromUpper, toUpper, out _)) return;
            distance[index] = budget;
            parent[index] = origin;
            visited[index] = false;
        }

        private bool TryEdge(Hex from, Hex to, bool fromUpper, bool toUpper, out int cost)
        {
            cost = 0;
            var fromBridge = map.LiveBridgeAt(from);
            var toBridge = map.LiveBridgeAt(to);
            var profile = unit.Definition.Profile;
            int toLevel = toUpper ? map.UpperSurface(to).Value : GroundMovement.Level(map[to], profile);
            int height = profile?.Height ?? 2;
            if (!toUpper && toBridge != null &&
                ((long)toLevel + height > toBridge.DeckLevel || toLevel >= toBridge.DeckLevel)) return false;
            if (roster.TryGet(to, out var occupant) && occupant.Team != unit.Team)
            {
                int level = occupant.LevelOn(map[to]);
                if ((long)toLevel + height > level && (long)level + (occupant.Definition.Profile?.Height ?? 2) > toLevel)
                    return false;
            }
            if (!fromUpper && !toUpper) return groundEdge(from, to, out cost);
            bool connected = fromUpper && toUpper &&
                (fromBridge != null && fromBridge == toBridge ||
                 fromBridge?.Connects(from, to, roof: true) == true || toBridge?.Connects(to, from, roof: true) == true);
            connected |= fromUpper && !toUpper && fromBridge?.Connects(from, to, roof: false) == true;
            connected |= !fromUpper && toUpper && toBridge?.Connects(to, from, roof: false) == true;
            connected |= fromUpper && !toUpper && fromBridge == null;
            if (!connected) return false;
            if (fromUpper && !toUpper && fromBridge == null && profile?.IsInfantry == true)
            {
                if (!GroundMovement.TryUnitCost(map[from], map[to], unit, out cost)) return false;
                cost += map[from].BuildingHeight;
                return true;
            }
            var start = fromUpper ? new Tile("paved", map.UpperSurface(from).Value) : map[from];
            var end = toUpper ? new Tile("paved", toLevel) : map[to];
            return GroundMovement.TryUnitCost(start, end, unit, out cost);
        }

        internal bool TryPath(Hex target, BridgeRoutePreference preference, List<FlightStep> output, out int cost,
            out bool minimum)
        {
            cost = 0;
            minimum = false;
            int index = Choose(target, preference);
            if (index < 0) return false;
            cost = distance[index];
            minimum = !visited[index];
            if (output != null)
            {
                output.Clear();
                for (int i = index; i >= 0; i = parent[i]) output.Add(new FlightStep(At(i), Elevation(i)));
                output.Reverse();
            }
            return true;
        }

        internal int? DestinationElevation(Hex hex, BridgeRoutePreference preference)
        {
            int index = Choose(hex, preference);
            return index < 0 ? null : Elevation(index);
        }

        private int Choose(Hex target, BridgeRoutePreference preference)
        {
            int low = Index(target, false), high = Index(target, true);
            bool elevated = map.UpperSurface(target).HasValue;
            int index = !elevated || preference == BridgeRoutePreference.Below ? low : preference == BridgeRoutePreference.Deck ? high :
                distance[high] < distance[low] || distance[high] == distance[low] && !visited[low] && visited[high] ? high : low;
            return distance[index] != int.MaxValue ? index : -1;
        }
    }
}
