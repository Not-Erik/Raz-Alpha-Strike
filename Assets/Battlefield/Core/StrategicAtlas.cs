using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        public readonly StrategicHexLayout Geometry;
        private readonly (StrategicSystem System, string[] Names)[] search;

        public StrategicAtlas(StrategicCatalog catalog)
        {
            Catalog = catalog;
            catalog.Validate();
            Systems = catalog.Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);
            Factions = catalog.Factions.ToDictionary(f => f.Id, StringComparer.Ordinal);
            Geometry = new StrategicHexLayout(catalog.Systems);
            Named = Geometry.Occupied;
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
        public StrategicSnapshot Snapshot(int date, IReadOnlyDictionary<string, StrategicWorldState> worlds,
            StrategicSnapshot unchangedGeography = null) => new(this, date, worlds, unchangedGeography);

    }

    public sealed class StrategicSnapshot
    {
        public const int OwnershipRadiusLy = 32;
        public const int SupportRadiusLy = 48;
        public readonly int Date;
        public readonly Dictionary<(int Q, int R), Claims> Territory = new();
        public readonly Dictionary<string, Claims> Ownership = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> DisplayNames = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> FactionNames = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Capitals = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Claims> RegionalLabels = new(StringComparer.Ordinal);
        public readonly double OwnershipMilliseconds, TerritoryMilliseconds;
        private static readonly (int Q, int R, int DistanceSquared)[] Influence = BuildInfluence();

        internal StrategicSnapshot(StrategicAtlas atlas, int date, IReadOnlyDictionary<string, StrategicWorldState> worlds = null,
            StrategicSnapshot unchangedGeography = null)
        {
            if (!StrategicDate.Valid(date)) throw new ArgumentOutOfRangeException(nameof(date));
            Date = date;
            var watch = Stopwatch.StartNew();
            var names = new Dictionary<string, StrategicSystem>(StringComparer.OrdinalIgnoreCase);
            foreach (var faction in atlas.Factions.Values)
                FactionNames.Add(faction.Id, faction.ValueAt("name", date, faction.Name));
            foreach (var entry in atlas.Named)
            {
                var system = entry.Value;
                var ownership = system.Ownership(date);
                if (worlds != null && worlds.TryGetValue(system.Id, out var world))
                    ownership = world.Owner != null ? (StrategicOwnership.Owned, world.Claimants) :
                        world.Claimants.Length > 1 ? (StrategicOwnership.Contested, world.Claimants) : ownership;
                var claims = unchangedGeography?.Ownership[system.Id] ?? new Claims(system, ownership.State, ownership.Owners);
                if (unchangedGeography == null) Territory.Add(entry.Key, claims);
                Ownership.Add(system.Id, claims);
                IndexName(names, system.Name, system);
                var display = system.NameAt(date);
                DisplayNames.Add(system.Id, display);
                IndexName(names, display, system);
            }
            OwnershipMilliseconds = watch.Elapsed.TotalMilliseconds;
            if (unchangedGeography != null)
            {
                Territory = unchangedGeography.Territory;
                Capitals = unchangedGeography.Capitals;
                RegionalLabels = unchangedGeography.RegionalLabels;
                return;
            }
            watch.Restart();
            var candidates = new Dictionary<(int Q, int R), InfluenceCandidate>();
            foreach (var claims in Ownership.Values)
            {
                if (claims.State != StrategicOwnership.Owned || !atlas.Factions.ContainsKey(claims.Owners[0])) continue;
                var system = claims.System;
                if (!RegionalLabels.TryGetValue(claims.Owners[0], out var label) ||
                    string.CompareOrdinal(system.Id, label.System.Id) < 0) RegionalLabels[claims.Owners[0]] = claims;
                var home = atlas.Geometry.Positions[system.Id].Assigned;
                foreach (var offset in Influence)
                {
                    var cell = (Q: home.Q + offset.Q, R: home.R + offset.R);
                    if (atlas.Named.ContainsKey(cell)) continue;
                    candidates.TryGetValue(cell, out var candidate);
                    candidate.Support++;
                    if (candidate.Nearest == null || offset.DistanceSquared < candidate.DistanceSquared ||
                        offset.DistanceSquared == candidate.DistanceSquared && string.CompareOrdinal(system.Id, candidate.Nearest.System.Id) < 0)
                        (candidate.Nearest, candidate.DistanceSquared) = (claims, offset.DistanceSquared);
                    candidates[cell] = candidate;
                }
            }
            foreach (var (cell, claim) in candidates)
                if (claim.Support >= 2 && claim.DistanceSquared <= OwnershipRadiusLy * OwnershipRadiusLy)
                    Territory.Add(cell, claim.Nearest);
            var enclosed = new List<((int Q, int R) Cell, Claims Owner)>();
            foreach (var (cell, candidate) in candidates)
            {
                if (Territory.ContainsKey(cell) || candidate.DistanceSquared > 38 * 38) continue;
                var matches = 0;
                foreach (var side in StrategicHex.Directions)
                {
                    if (!Territory.TryGetValue((cell.Q + side.Q, cell.R + side.R), out var edge) ||
                        edge.Key != candidate.Nearest.Key) break;
                    matches++;
                }
                if (matches == 6) enclosed.Add((cell, candidate.Nearest));
            }
            foreach (var (cell, owner) in enclosed) Territory.Add(cell, owner);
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
            TerritoryMilliseconds = watch.Elapsed.TotalMilliseconds;
        }

        private struct InfluenceCandidate
        {
            internal Claims Nearest;
            internal int DistanceSquared, Support;
        }

        private static void IndexName(Dictionary<string, StrategicSystem> names, string name, StrategicSystem system)
        {
            if (names.TryGetValue(name, out var other) && other != system) names[name] = null;
            else names.TryAdd(name, system);
        }

        private static (int, int, int)[] BuildInfluence()
        {
            var offsets = new List<(int, int, int)>();
            var span = (int)Math.Ceiling(2 * SupportRadiusLy / (StrategicHex.Pitch * StrategicHex.RootThree));
            for (var q = -span; q <= span; q++)
            for (var r = -span; r <= span; r++)
            {
                int squared = (3 * q * q + (2 * r + q) * (2 * r + q)) * (int)(StrategicHex.Pitch * StrategicHex.Pitch / 4);
                if (squared > 0 && squared <= SupportRadiusLy * SupportRadiusLy) offsets.Add((q, r, squared));
            }
            return offsets.ToArray();
        }

        public sealed class Claims
        {
            public readonly StrategicSystem System;
            public readonly StrategicOwnership State;
            public readonly string[] Owners;
            public readonly string Key;
            public Claims(StrategicSystem system, StrategicOwnership state, string[] owners) =>
                (System, State, Owners, Key) = (system, state, owners, owners.Length == 1 ? owners[0] : state.ToString());
        }
    }
}
