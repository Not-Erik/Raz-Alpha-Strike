using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum MapSize { Small = 16, Standard = 32, Large = 48 }

    public readonly struct Tile
    {
        public readonly string TerrainId;
        public readonly int Elevation;
        public readonly int BuildingHeight;
        public readonly int WaterSurface;
        public int WaterDepth => TerrainId == "water" ? (int)Math.Clamp((long)WaterSurface - Elevation, 0, int.MaxValue) : 0;
        public int SurfaceElevation => TerrainId == "water" ? WaterSurface : Elevation;
        public readonly bool Wall;
        public readonly int BuildingSurcharge;
        public readonly HexDirection? RapidsFlow;
        public readonly int IceDepth;

        public Tile(string terrainId, int elevation, int buildingHeight = 0, int waterSurface = 0,
            bool wall = false, int buildingSurcharge = 0, HexDirection? rapidsFlow = null, int iceDepth = 2)
        {
            TerrainId = terrainId;
            Elevation = elevation;
            BuildingHeight = Math.Max(0, buildingHeight);
            WaterSurface = waterSurface;
            Wall = wall;
            BuildingSurcharge = buildingSurcharge;
            RapidsFlow = rapidsFlow;
            IceDepth = iceDepth;
            if (rapidsFlow.HasValue && (WaterDepth < 1 || (uint)rapidsFlow.Value >= 6))
                throw new ArgumentException("Rapids require positive water depth and a valid flow direction.", nameof(rapidsFlow));
            if (terrainId == "thin-ice" && iceDepth < 1) throw new ArgumentOutOfRangeException(nameof(iceDepth));
        }
    }

    public sealed class BattlefieldMap
    {
        private readonly Tile[] tiles;
        internal BattleTurn CommandBattle { get; set; }
        private readonly Dictionary<Hex, BattlefieldBuilding> buildingsByHex = new();
        private readonly List<BattlefieldBuilding> buildings = new();
        public IReadOnlyList<BattlefieldBuilding> Buildings { get; }
        private readonly Dictionary<Hex, List<BattlefieldBridge>> bridgesByHex = new();
        private readonly Dictionary<Hex, BattlefieldBridge> rooftopConnections = new();
        private readonly List<BattlefieldBridge> bridges = new();
        public IReadOnlyList<BattlefieldBridge> Bridges { get; }
        public IReadOnlyList<BattlefieldBridge> BridgesAt(Hex hex) =>
            bridgesByHex.TryGetValue(hex, out var spans) ? spans : Array.Empty<BattlefieldBridge>();

        public BattlefieldBridge BridgeAt(Hex hex) => AtLevel(hex, null, live: false);
        public BattlefieldBridge LiveBridgeAt(Hex hex, int? level = null) => AtLevel(hex, level, live: true);
        internal BattlefieldBridge BridgeAtLevel(Hex hex, int level) => AtLevel(hex, level, live: false);

        private BattlefieldBridge AtLevel(Hex hex, int? level, bool live)
        {
            var spans = BridgesAt(hex);
            for (int i = spans.Count - 1; i >= 0; i--)
                if ((!live || !spans[i].Collapsed) && (!level.HasValue || spans[i].DeckLevel == level))
                    return spans[i];
            return null;
        }

        internal bool HasBridgeClearance(Hex hex, int level, int height, bool onDeck = false)
        {
            var spans = BridgesAt(hex);
            for (int i = 0; i < spans.Count; i++)
            {
                var span = spans[i];
                if (span.Collapsed) continue;
                if ((level == span.DeckLevel && !onDeck) || !span.HasClearance(level, height)) return false;
            }
            return true;
        }
        public BattlefieldStructure StructureAt(Hex hex) => (BattlefieldStructure)BuildingAt(hex) ?? LiveBridgeAt(hex) ?? BridgeAt(hex);
        public bool HasStructureAt(Hex hex) => this[hex].BuildingHeight > 0 || LiveBridgeAt(hex) != null;
        internal bool IsRooftopConnection(Hex hex) => rooftopConnections.ContainsKey(hex) && BuildingAt(hex) is { Collapsed: false };
        internal int? RoofLevel(Hex hex) => BuildingAt(hex) is { Collapsed: false } ?
            this[hex].Elevation + this[hex].BuildingHeight : (int?)null;
        internal int? InteriorLevel(Hex hex)
        {
            if (BuildingAt(hex) is not { Collapsed: false, IsWall: false } building) return null;
            int level = this[hex].Elevation + building.Height - 1;
            foreach (var cell in building.Footprint)
                if (this[cell].Elevation > this[hex].Elevation) return null;
            return level;
        }

        public BattlefieldBuilding BuildingAt(Hex point) => buildingsByHex.GetValueOrDefault(point);
        public int Width { get; }
        public int Height => 17;
        public int Count => tiles.Length;
        public BattlefieldEnvironment Environment { get; private set; }
        public OptionalBattleRules OptionalRules { get; internal set; }
        private readonly HashSet<Hex> fieldworks = new();
        public bool HasRule(OptionalBattleRules rule) => (OptionalRules & rule) != 0;
        public bool FieldworkAt(Hex hex) => fieldworks.Contains(hex);
        internal void CompleteFieldwork(Hex hex) => fieldworks.Add(hex);
        internal IReadOnlyList<UnitState> EnvironmentUnits { get; set; } = Array.Empty<UnitState>();

        private readonly Dictionary<Hex, int> flares = new();
        private readonly List<Hex> expiringFlares = new();

        internal void Illuminate(Hex point, int radius, int throughTurn)
        {
            for (int row = 0; row < Height; row++)
            for (int column = 0; column < Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                if (point.Distance(hex) <= radius) flares[hex] = Math.Max(flares.GetValueOrDefault(hex), throughTurn);
            }
            Environment?.RefreshLighting();
        }

        internal void ExpireIllumination(int turn)
        {
            expiringFlares.Clear();
            foreach (var flare in flares)
                if (flare.Value <= turn) expiringFlares.Add(flare.Key);
            foreach (var hex in expiringFlares) flares.Remove(hex);
            if (expiringFlares.Count > 0) Environment?.RefreshLighting();
        }

        public bool IsIlluminated(Hex target)
        {
            if (flares.ContainsKey(target)) return true;
            foreach (var unit in EnvironmentUnits)
                if (unit.Searchlight && !unit.IsDestroyed && unit.Carrier == null && unit.Position.Distance(target) <= 1)
                    return true;
            return false;
        }

        private BattlefieldMap(MapSize size)
        {
            if (size != MapSize.Small && size != MapSize.Standard && size != MapSize.Large)
                throw new ArgumentOutOfRangeException(nameof(size));
            Width = (int)size;
            tiles = new Tile[Width * Height];
            Buildings = buildings.AsReadOnly();
            Bridges = bridges.AsReadOnly();
        }

        public void AddBridge(BattlefieldBridge bridge)
        {
            if (bridge == null) throw new ArgumentNullException(nameof(bridge));
            var deck = new HashSet<Hex>();
            foreach (var hex in bridge.Footprint)
                if (!Contains(hex) || !deck.Add(hex) || BridgeAtLevel(hex, bridge.DeckLevel) != null ||
                    this[hex].SurfaceElevation + this[hex].BuildingHeight >= bridge.DeckLevel)
                    throw new ArgumentException("A bridge needs distinct hexes above unoccupied terrain or water surfaces.", nameof(bridge));
            foreach (var access in bridge.Accesses)
            {
                if (!deck.Contains(access.Deck) || !Contains(access.Approach) || deck.Contains(access.Approach) ||
                    access.Deck.Distance(access.Approach) != 1 ||
                    (access.Roof ? BuildingAt(access.Approach) is not { Collapsed: false } :
                        BuildingAt(access.Approach) != null))
                    throw new ArgumentException("Each bridge entrance must connect to an adjacent ground or rooftop hex.", nameof(bridge));
            }
            var reached = new HashSet<Hex>();
            var queue = new Queue<Hex>();
            queue.Enqueue(bridge.Footprint[0]);
            reached.Add(bridge.Footprint[0]);
            while (queue.TryDequeue(out var hex))
                for (int side = 0; side < 6; side++)
                {
                    var neighbor = hex.Neighbor((HexDirection)side);
                    if (deck.Contains(neighbor) && reached.Add(neighbor)) queue.Enqueue(neighbor);
                }
            if (reached.Count != deck.Count) throw new ArgumentException("The bridge footprint must be connected.", nameof(bridge));
            foreach (var point in deck)
            {
                if (!bridgesByHex.TryGetValue(point, out var spans))
                    bridgesByHex.Add(point, spans = new List<BattlefieldBridge>());
                int index = spans.FindIndex(span => span.DeckLevel > bridge.DeckLevel);
                if (index < 0) spans.Add(bridge);
                else spans.Insert(index, bridge);
            }
            foreach (var access in bridge.Accesses)
                if (access.Roof) rooftopConnections[access.Approach] = bridge;
            bridges.Add(bridge);
        }

        public void AddBuilding(BattlefieldBuilding building)
        {
            if (building == null) throw new ArgumentNullException(nameof(building));
            if (building.IsWall && building.Footprint.Count != 1)
                throw new ArgumentException("Author walls in individual two-inch breach segments.", nameof(building));
            var unique = new HashSet<Hex>();
            foreach (var point in building.Footprint)
                if (!Contains(point) || buildingsByHex.ContainsKey(point) || !unique.Add(point) ||
                    this[point].TerrainId == "water" || this[point].BuildingHeight > 0 ||
                    BridgesAt(point).Count > 0 && BridgesAt(point)[0].DeckLevel <= this[point].Elevation + building.Height)
                    throw new ArgumentException("Building footprint must contain distinct, unoccupied dry hexes.", nameof(building));
            buildings.Add(building);
            foreach (var point in building.Footprint) buildingsByHex.Add(point, building);
        }

        public bool Contains(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return column >= 0 && column < Width && row >= 0 && row < Height;
        }

        internal Tile RawTile(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return tiles[row * Width + column];
        }

        public Tile this[Hex hex]
        {
            get
            {
                if (!Contains(hex)) throw new ArgumentOutOfRangeException(nameof(hex));
                var (column, row) = hex.ToOffset();
                var tile = tiles[row * Width + column];
                if (tile.TerrainId == "planted-fields" && !HasRule(OptionalBattleRules.PlantedFields))
                    tile = new Tile("clear", tile.Elevation);
                if (!HasRule(OptionalBattleRules.AdvancedTerrain))
                {
                    string basic = AdvancedTerrain.BasicTerrain(tile.TerrainId);
                    if (basic != tile.TerrainId || tile.RapidsFlow.HasValue)
                        tile = new Tile(basic, tile.Elevation, tile.BuildingHeight, tile.WaterSurface, tile.Wall, tile.BuildingSurcharge);
                }
                if (BuildingAt(hex) is not { } building) return tile;
                if (building.Collapsed) return new Tile(building.Rubble, tile.Elevation);
                return new Tile(tile.TerrainId, tile.Elevation, building.Height, tile.WaterSurface,
                    building.IsWall, building.Profile.MoveSurcharge, tile.RapidsFlow, tile.IceDepth);
            }
        }

        public event Action<Hex> TerrainChanged;

        internal void ChangeTerrain(Hex hex, Tile tile)
        {
            var (column, row) = hex.ToOffset();
            tiles[row * Width + column] = tile;
            TerrainChanged?.Invoke(hex);
        }

        public static BattlefieldMap Create(MapSize size, Func<Hex, Tile> tileAt, BattlefieldEnvironment environment = null)
        {
            if (tileAt == null) throw new ArgumentNullException(nameof(tileAt));
            var map = new BattlefieldMap(size) { Environment = environment };
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
                map.tiles[row * map.Width + column] = tileAt(Hex.FromOffset(column, row));
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                var tile = map.tiles[row * map.Width + column];
                if (tile.TerrainId != "water") continue;
                for (int side = 0; side < 3; side++)
                {
                    var adjacent = hex.Neighbor((HexDirection)side);
                    if (!map.Contains(adjacent)) continue;
                    var (nextColumn, nextRow) = adjacent.ToOffset();
                    var neighbor = map.tiles[nextRow * map.Width + nextColumn];
                    if (neighbor.TerrainId == "water" && neighbor.WaterSurface != tile.WaterSurface)
                        throw new ArgumentException("Connected water hexes must share one surface elevation.", nameof(tileAt));
                }
            }
            return map;
        }

        public static BattlefieldMap CreateGroundFixture(BattlefieldEnvironment environment = null) => Create(MapSize.Standard, hex =>
        {
            var (column, row) = hex.ToOffset();
            if (column is >= 6 and <= 9 && row is >= 4 and <= 6)
                return new Tile("water", column == 8 ? -2 : -1);
            if (column == 3 && row is >= 2 and <= 4 || column == 4 && row is 3 or 5)
                return new Tile("clear", 2);
            if (column == 11 && row is >= 4 and <= 6) return new Tile("clear", 2);
            if (column == 10 && row is >= 4 and <= 6) return new Tile("rough", 1);
            if (column is >= 6 and <= 8 && row is >= 8 and <= 9) return new Tile("woods", 0);
            if (column is >= 7 and <= 9 && row is >= 11 and <= 12) return new Tile("rough", 0);
            return new Tile("clear", 0);
        }, environment);

        // Fixed fixtures. The terrain IDs refer to presentation catalog entries.
        public static BattlefieldMap CreateFixture(MapSize size, BattlefieldEnvironment environment = null) => Create(size, hex =>
        {
            var (column, row) = hex.ToOffset();
            int x = column % 16;
            if (size == MapSize.Small && column == 12 && row == 6) return new Tile("rough", 3);
            return row is >= 2 and <= 4 && x is >= 3 and <= 6 ? new Tile("water", -1) :
                row is >= 9 and <= 13 && x is >= 2 and <= 5 ? new Tile("woods", 0) :
                row is >= 6 and <= 12 && x is >= 10 and <= 13 ? new Tile("rough", x is 11 or 12 ? 2 : 1) :
                new Tile("clear", 0);
        }, environment);
    }
}
