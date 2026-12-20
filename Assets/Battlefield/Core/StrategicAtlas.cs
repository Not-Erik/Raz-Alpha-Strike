using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicAtlas
    {
        public const int ChunkSide = 24;
        public readonly StrategicCatalog Catalog;
        public readonly IReadOnlyDictionary<string, StrategicSystem> Systems;
        public readonly IReadOnlyDictionary<string, StrategicFaction> Factions;
        public readonly IReadOnlyDictionary<(int Q, int R), StrategicSystem> Named;
        public readonly IReadOnlyDictionary<(int Q, int R), StrategicSystem[]> Chunks;
        private readonly (StrategicSystem System, string[] Names)[] search;

        public StrategicAtlas(StrategicCatalog catalog)
        {
            Catalog = catalog;
            catalog.Validate();
            Systems = catalog.Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);
            Factions = catalog.Factions.ToDictionary(f => f.Id, StringComparer.Ordinal);
            Named = catalog.Systems.Where(s => !s.Connector).ToDictionary(s => (s.Q, s.R));
            Chunks = catalog.Systems.GroupBy(s => Chunk(s.Q, s.R))
                .ToDictionary(group => group.Key, group => group.ToArray());
            search = catalog.Systems.Where(s => !s.Connector).Select(s => (s, s.Names.ToArray()))
                .OrderBy(s => s.s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.s.Id, StringComparer.Ordinal).ToArray();
        }

        public static (int Q, int R) Chunk(int q, int r) => ((int)Math.Floor(q / (double)ChunkSide), (int)Math.Floor(r / (double)ChunkSide));

        public IEnumerable<StrategicSystem> Search(string term, int limit)
        {
            var text = term.Trim();
            if (text.Length == 0 || limit < 1) yield break;
            foreach (var (system, names) in search)
            {
                if (!names.Any(name => name.Equals(text, StringComparison.OrdinalIgnoreCase))) continue;
                yield return system;
                if (--limit == 0) yield break;
            }
            foreach (var (system, names) in search)
            {
                if (names.Any(name => name.Equals(text, StringComparison.OrdinalIgnoreCase)) ||
                    !names.Any(name => name.Contains(text, StringComparison.OrdinalIgnoreCase))) continue;
                yield return system;
                if (--limit == 0) yield break;
            }
        }

        public StrategicSnapshot Snapshot(int date) => new(this, date);

    }

    public sealed class StrategicSnapshot
    {
        public const int InfluenceLy = 10;
        public readonly int Date;
        public readonly Dictionary<(int Q, int R), Claims> Territory = new();
        public readonly Dictionary<string, Claims> Ownership = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Capitals = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Claims> RegionalLabels = new(StringComparer.Ordinal);
        private static readonly (int Q, int R, int Distance)[] Influence = BuildInfluence();

        internal StrategicSnapshot(StrategicAtlas atlas, int date)
        {
            if (!StrategicDate.Valid(date)) throw new ArgumentOutOfRangeException(nameof(date));
            Date = date;
            var names = new Dictionary<string, StrategicSystem>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in atlas.Named)
            {
                var system = entry.Value;
                var ownership = system.Ownership(date);
                var claims = new Claims(system, ownership.State, ownership.Owners);
                Territory.Add(entry.Key, claims);
                Ownership.Add(system.Id, claims);
                IndexName(names, system.Name, system);
                IndexName(names, system.NameAt(date), system);
            }
            var distance = new Dictionary<(int Q, int R), int>();
            foreach (var claims in Ownership.Values)
            {
                if (claims.State != StrategicOwnership.Owned || !atlas.Factions.ContainsKey(claims.Owners[0])) continue;
                var system = claims.System;
                if (!RegionalLabels.TryGetValue(claims.Owners[0], out var label) ||
                    string.CompareOrdinal(system.Id, label.System.Id) < 0) RegionalLabels[claims.Owners[0]] = claims;
                foreach (var offset in Influence)
                {
                    var cell = (Q: system.Q + offset.Q, R: system.R + offset.R);
                    if (atlas.Named.ContainsKey(cell)) continue;
                    if (distance.TryGetValue(cell, out var previous))
                    {
                        if (previous < offset.Distance) continue;
                        if (previous == offset.Distance && string.CompareOrdinal(Territory[cell].System.Id, system.Id) <= 0) continue;
                    }
                    distance[cell] = offset.Distance;
                    Territory[cell] = claims;
                }
            }
            foreach (var code in RegionalLabels.Keys.ToArray())
            {
                var faction = atlas.Factions[code];
                var name = faction.ValueAt("capital", Date, faction.Capital);
                StrategicSystem capital = null;
                var capitalId = faction.ValueAt("capitalId", Date, faction.CapitalSystemId);
                if (capitalId != null) atlas.Systems.TryGetValue(capitalId, out capital);
                else if (!string.IsNullOrWhiteSpace(name)) names.TryGetValue(name, out capital);
                if (capital != null &&
                    Ownership.TryGetValue(capital.Id, out var claims) && claims.Owners.Contains(code))
                {
                    Capitals.TryAdd(capital.Id, code);
                    RegionalLabels[code] = claims;
                }
            }
        }

        private static void IndexName(Dictionary<string, StrategicSystem> names, string name, StrategicSystem system)
        {
            if (names.TryGetValue(name, out var other) && other != system) names[name] = null;
            else names.TryAdd(name, system);
        }

        private static (int, int, int)[] BuildInfluence()
        {
            var offsets = new List<(int, int, int)>();
            var span = (int)Math.Ceiling(InfluenceLy / StrategicHex.RootThree);
            for (var q = -span; q <= span; q++)
            for (var r = -span; r <= span; r++)
            {
                int squared = 3 * q * q + (2 * r + q) * (2 * r + q);
                if (squared > 0 && squared <= InfluenceLy * InfluenceLy) offsets.Add((q, r, squared));
            }
            return offsets.ToArray();
        }

        public sealed class Claims
        {
            public readonly StrategicSystem System;
            public readonly StrategicOwnership State;
            public readonly string[] Owners;
            public readonly string Key;
            internal Claims(StrategicSystem system, StrategicOwnership state, string[] owners) =>
                (System, State, Owners, Key) = (system, state, owners, owners.Length == 1 ? owners[0] : state.ToString());
        }
    }
}
