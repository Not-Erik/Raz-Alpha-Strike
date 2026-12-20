using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    /// <summary>Atlas display coordinates. The catalog and jump graph retain their original coordinates.</summary>
    public sealed class StrategicHexLayout
    {
        public const double Pitch = StrategicHex.Pitch;
        public readonly IReadOnlyDictionary<string, Placement> Positions;
        public readonly IReadOnlyDictionary<(int Q, int R), StrategicSystem> Occupied;
        public readonly IReadOnlyDictionary<(int Q, int R), StrategicSystem[]> Chunks;
        public readonly int CollisionGroups, CollidingSystems;

        public StrategicHexLayout(IEnumerable<StrategicSystem> systems)
        {


            var all = systems.OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();
            var positions = new Dictionary<string, Placement>(StringComparer.Ordinal);
            var occupied = new Dictionary<(int, int), StrategicSystem>();
            var deferred = new List<(StrategicSystem System, (int Q, int R) Preferred)>();
            var groups = all.Where(s => !s.Connector).GroupBy(s => Cell(s.X, s.Y));
            foreach (var group in groups)
            {
                var center = Center(group.Key.Q, group.Key.R);
                var queue = group.OrderBy(s => s.Id != "mekhq:system:Terra")
                    .ThenBy(s => s.Id.StartsWith("custom:", StringComparison.Ordinal))
                    .ThenBy(s => StrategicHex.Squared(s.X, s.Y, center.X, center.Y))
                    .ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
                Add(queue[0], group.Key, group.Key);
                if (queue.Length < 2) continue;
                CollisionGroups++;
                CollidingSystems += queue.Length;
                for (var i = 1; i < queue.Length; i++) deferred.Add((queue[i], group.Key));
            }
            var reserved = occupied.Keys.ToHashSet();
            foreach (var (system, preferred) in deferred.OrderBy(d => d.System.Id, StringComparer.Ordinal))
            {
                var assigned = StrategicHex.NearestFree(system.X,
                    system.Y, reserved);
                Add(system, preferred, assigned);
                reserved.Add(assigned);
            }
            Positions = positions;
            Occupied = occupied;
            Chunks = all.GroupBy(s =>
            {
                var cell = s.Connector ? Cell(s.X, s.Y) : positions[s.Id].Assigned;
                return StrategicAtlas.Chunk(cell.Q, cell.R);
            }).ToDictionary(g => g.Key, g => g.ToArray());

            void Add(StrategicSystem system, (int Q, int R) preferred, (int Q, int R) assigned)
            {
                var point = Center(assigned.Q, assigned.R);
                positions.Add(system.Id, new Placement(preferred, assigned, point,
                    Math.Sqrt(StrategicHex.Squared(point.X, point.Y, system.X, system.Y))));
                occupied.Add(assigned, system);
            }
        }

        public (int Q, int R) Cell(double x, double y) =>
            StrategicHex.Cell(x, y);

        public (double X, double Y) Center(int q, int r)
        {
            var (x, y) = StrategicHex.Center(q, r);
            return (x, y);
        }

        public (double X, double Y) Point(StrategicSystem world) => world.Connector
            ? (world.X, world.Y) : Positions[world.Id].Point;

        public readonly struct Placement
        {
            public readonly (int Q, int R) Preferred, Assigned;
            public readonly (double X, double Y) Point;
            public readonly double Displacement;
            public int Steps
            {
                get
                {
                    var q = Assigned.Q - Preferred.Q;
                    var r = Assigned.R - Preferred.R;
                    return Math.Max(Math.Abs(q), Math.Max(Math.Abs(r), Math.Abs(q + r)));
                }
            }
            internal Placement((int, int) preferred, (int, int) assigned, (double, double) point, double displacement) =>
                (Preferred, Assigned, Point, Displacement) = (preferred, assigned, point, displacement);
        }
    }
}
