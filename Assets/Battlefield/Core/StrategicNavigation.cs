using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicJumpGraph
    {
        public const double StandardRange = 30;
        private readonly StrategicSystem[] systems;
        private readonly Dictionary<string, int> ids;
        private readonly Edge[][] adjacency;
        public int NodeCount => systems.Length;
        public int EdgeCount { get; }

        public StrategicJumpGraph(IEnumerable<StrategicSystem> nodes, double range = StandardRange)
        {
            if (double.IsNaN(range) || range <= 0 || range > 1000) throw new ArgumentOutOfRangeException(nameof(range));
            systems = nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray();
            ids = systems.Select((node, i) => (node.Id, Index: i)).ToDictionary(x => x.Id, x => x.Index, StringComparer.Ordinal);
            var buckets = new Dictionary<(int X, int Y), List<int>>();
            var neighbours = new List<Edge>[systems.Length];
            for (var i = 0; i < systems.Length; i++)
            {
                var system = systems[i];
                neighbours[i] = new();
                var key = ((int)Math.Floor(system.X / range), (int)Math.Floor(system.Y / range));
                for (var x = key.Item1 - 1; x <= key.Item1 + 1; x++)
                for (var y = key.Item2 - 1; y <= key.Item2 + 1; y++)
                {
                    if (!buckets.TryGetValue((x, y), out var points)) continue;
                    foreach (var j in points)
                    {
                        var other = systems[j];
                        var squared = StrategicHex.Squared(system.X, system.Y, other.X, other.Y);
                        if (squared <= 0 || squared > range * range) continue;
                        var distance = Math.Sqrt(squared);
                        neighbours[i].Add(new Edge(j, distance));
                        neighbours[j].Add(new Edge(i, distance));
                        EdgeCount++;
                    }
                }
                if (!buckets.TryGetValue(key, out var bucket)) buckets[key] = bucket = new();
                bucket.Add(i);
            }
            adjacency = neighbours.Select(list => list.OrderBy(e => e.Index).ToArray()).ToArray();
        }

        public IEnumerable<(StrategicSystem System, double Distance)> Connections(string id)
        {
            if (!ids.TryGetValue(id, out var index)) yield break;
            foreach (var edge in adjacency[index]) yield return (systems[edge.Index], edge.Distance);
        }

        public bool Connected()
        {
            if (systems.Length == 0) return true;
            return Traverse(0, -1, null).Hops.All(hop => hop >= 0);
        }

        public StrategicRoute Find(string origin, string destination, Func<StrategicSystem, bool> available = null)
        {
            if (origin == null || destination == null || !ids.TryGetValue(origin, out var start) ||
                !ids.TryGetValue(destination, out var goal)) return null;
            if (available != null && (!available(systems[start]) || !available(systems[goal]))) return null;
            if (start == goal) return new StrategicRoute(new[] { systems[start] }, Array.Empty<double>());
            var traversal = Traverse(start, goal, available);
            int hops = traversal.Hops[goal];
            if (hops < 0) return null;
            var route = new StrategicSystem[hops + 1];
            var segments = new double[hops];
            var index = goal;
            for (var i = hops; i >= 0; i--)
            {
                route[i] = systems[index];
                if (i == 0) break;
                segments[i - 1] = traversal.EdgeDistance[index];
                index = traversal.Previous[index];
            }
            return new StrategicRoute(route, segments);
        }

        internal sealed class SupplyNetwork
        {
            private readonly StrategicJumpGraph graph;
            private readonly int[] hops, previous;
            private readonly double[] lengths, total;

            internal SupplyNetwork(StrategicJumpGraph graph, IEnumerable<string> origins, Func<StrategicSystem, bool> available)
            {
                this.graph = graph;
                var passable = graph.systems.Select(available).ToArray();
                (hops, previous, lengths, total) = graph.Traverse(origins.Select(id => graph.ids[id]).OrderBy(index => index),
                    -1, system => passable[graph.ids[system.Id]]);
            }

            internal StrategicRoute Route(string destination)
            {
                if (!graph.ids.TryGetValue(destination, out int target)) return null;
                int end = target, count = hops[target];
                double last = 0;
                if (count < 0)
                {
                    end = -1;
                    double best = double.PositiveInfinity;
                    foreach (var candidate in graph.adjacency[target])
                    {
                        int next = candidate.Index;
                        if (hops[next] < 0) continue;
                        int jumps = hops[next] + 1;
                        double distance = total[next] + candidate.Distance;
                        if (end >= 0 && (jumps > count || jumps == count &&
                            (distance > best || distance == best && next >= end))) continue;
                        (end, count, best, last) = (next, jumps, distance, candidate.Distance);
                    }
                    if (end < 0) return null;
                }
                var path = new StrategicSystem[count + 1];
                var legs = new double[count];
                path[count] = graph.systems[target];
                int slot = count;
                if (end != target) legs[--slot] = last;
                for (int here = end; ; here = previous[here])
                {
                    path[slot] = graph.systems[here];
                    if (slot == 0) break;
                    legs[--slot] = lengths[here];
                }
                return new StrategicRoute(path, legs);
            }
        }

        private (int[] Hops, int[] Previous, double[] EdgeDistance, double[] Total) Traverse(int start, int goal, Func<StrategicSystem, bool> available)
            => Traverse(new[] { start }, goal, available);

        private (int[] Hops, int[] Previous, double[] EdgeDistance, double[] Total) Traverse(
            IEnumerable<int> starts, int goal, Func<StrategicSystem, bool> available)
        {
            int count = systems.Length;
            var hops = new int[count];
            var previous = new int[count];
            var edgeDistance = new double[count];
            var total = new double[count];
            Array.Fill(hops, -1);
            Array.Fill(previous, -1);
            var queue = new Queue<int>();
            foreach (int start in starts)
            {
                queue.Enqueue(start);
                hops[start] = 0;
            }
            while (queue.Count != 0)
            {
                var node = queue.Dequeue();
                if (node == goal) break;
                var depth = hops[node] + 1;
                foreach (var edge in adjacency[node])
                {
                    int next = edge.Index;
                    if (hops[next] >= 0 && hops[next] < depth) continue;
                    if (available != null && !available(systems[next])) continue;
                    var length = total[node] + edge.Distance;
                    if (hops[next] < 0)
                    {
                        queue.Enqueue(next);
                        hops[next] = depth;
                    }
                    else if (length > total[next] || length == total[next] && node >= previous[next]) continue;
                    previous[next] = node;
                    edgeDistance[next] = edge.Distance;
                    total[next] = length;
                }
            }
            return (hops, previous, edgeDistance, total);
        }

        private readonly struct Edge
        {
            internal readonly int Index;
            internal readonly double Distance;
            internal Edge(int index, double distance) => (Index, Distance) = (index, distance);
        }
    }

    public sealed class StrategicRoute
    {
        public IReadOnlyList<StrategicSystem> Nodes { get; }
        public IReadOnlyList<double> Legs { get; }
        public double Distance { get; }
        public int Jumps => Legs.Count;
        internal StrategicRoute(StrategicSystem[] nodes, double[] legs) =>
            (Nodes, Legs, Distance) = (Array.AsReadOnly(nodes), Array.AsReadOnly(legs), legs.Sum());
    }

    public static class StrategicTransportation
    {
        public static (int Gross, decimal Employer, decimal Net, int HinterlandsMonths, int DraconisMonths, int Days)
            Quote(int jumps, int scale, decimal employerPercent, int daysPerJump = 7, bool simplified = false)
        {
            if (jumps < 0 || scale is < 1 or > 3 || employerPercent is < 0 or > 100 || daysPerJump < 0)
                throw new ArgumentOutOfRangeException(nameof(jumps), "Invalid transportation assumptions.");
            checked
            {
                var gross = jumps == 0 ? 0 : (simplified ? 300 : 50 + 50 * jumps) * scale;
                var employer = gross * employerPercent / 100;
                return (gross, employer, gross - employer, jumps / 4 + (jumps % 4 == 0 ? 0 : 1), jumps / 4, jumps * daysPerJump);
            }
        }
    }

    public sealed class StrategicHistoryPolicy
    {
        public int LatestCampaignStart = 30611231;
        public bool CanStart(int date) => StrategicDate.Valid(date) && date <= LatestCampaignStart;
    }
}
