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
        public readonly bool Wall;
        public readonly int BuildingSurcharge;

        public Tile(string terrainId, int elevation, int buildingHeight = 0, int waterSurface = 0,
            bool wall = false, int buildingSurcharge = 0)
        {
            TerrainId = terrainId;
            Elevation = elevation;
            BuildingHeight = Math.Max(0, buildingHeight);
            WaterSurface = waterSurface;
            Wall = wall;
            BuildingSurcharge = buildingSurcharge;
        }
    }

    public sealed class BattlefieldMap
    {
        private readonly Tile[] tiles;
        private readonly Dictionary<Hex, BattlefieldBuilding> buildingsByHex = new();
        private readonly List<BattlefieldBuilding> buildings = new();
        public IReadOnlyList<BattlefieldBuilding> Buildings { get; }
        public BattlefieldBuilding BuildingAt(Hex point) => buildingsByHex.GetValueOrDefault(point);
        public int Width { get; }
        public int Height => 17;
        public int Count => tiles.Length;
        public BattlefieldEnvironment Environment { get; private set; }
        internal IReadOnlyList<UnitState> EnvironmentUnits { get; set; } = Array.Empty<UnitState>();

        public bool IsIlluminated(Hex target)
        {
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
        }

        public void AddBuilding(BattlefieldBuilding building)
        {
            if (building == null) throw new ArgumentNullException(nameof(building));
            if (building.IsWall && building.Footprint.Count != 1)
                throw new ArgumentException("Author walls in individual two-inch breach segments.", nameof(building));
            var unique = new HashSet<Hex>();
            foreach (var point in building.Footprint)
                if (!Contains(point) || buildingsByHex.ContainsKey(point) || !unique.Add(point) ||
                    this[point].TerrainId == "water" || this[point].BuildingHeight > 0)
                    throw new ArgumentException("Building footprint must contain distinct, unoccupied dry hexes.", nameof(building));
            buildings.Add(building);
            foreach (var point in building.Footprint) buildingsByHex.Add(point, building);
        }

        public bool Contains(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return column >= 0 && column < Width && row >= 0 && row < Height;
        }

        public Tile this[Hex hex]
        {
            get
            {
                if (!Contains(hex)) throw new ArgumentOutOfRangeException(nameof(hex));
                var (column, row) = hex.ToOffset();
                var tile = tiles[row * Width + column];
                if (BuildingAt(hex) is not { } building) return tile;
                if (building.Collapsed) return new Tile(building.Rubble, tile.Elevation);
                return new Tile(tile.TerrainId, tile.Elevation, building.Height, tile.WaterSurface,
                    building.IsWall, building.Profile.MoveSurcharge);
            }
        }

        public static BattlefieldMap Create(MapSize size, Func<Hex, Tile> tileAt, BattlefieldEnvironment environment = null)
        {
            if (tileAt == null) throw new ArgumentNullException(nameof(tileAt));
            var map = new BattlefieldMap(size) { Environment = environment };
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
                map.tiles[row * map.Width + column] = tileAt(Hex.FromOffset(column, row));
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
