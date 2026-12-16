using System;

namespace AlphaStrike.Battlefield
{
    public enum MapSize { Small = 16, Standard = 32, Large = 48 }

    public readonly struct Tile
    {
        public readonly string TerrainId;
        public readonly int Elevation;

        public Tile(string terrainId, int elevation)
        {
            TerrainId = terrainId;
            Elevation = elevation;
        }
    }

    public sealed class BattlefieldMap
    {
        private readonly Tile[] tiles;
        public int Width { get; }
        public int Height => 17;
        public int Count => tiles.Length;

        private BattlefieldMap(MapSize size)
        {
            if (size != MapSize.Small && size != MapSize.Standard && size != MapSize.Large)
                throw new ArgumentOutOfRangeException(nameof(size));
            Width = (int)size;
            tiles = new Tile[Width * Height];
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
                return tiles[row * Width + column];
            }
        }

        // Fixed fixtures. The terrain IDs refer to presentation catalog entries.
        public static BattlefieldMap CreateFixture(MapSize size)
        {
            var map = new BattlefieldMap(size);
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                int x = column % 16;
                map.tiles[row * map.Width + column] =
                    row is >= 2 and <= 4 && x is >= 3 and <= 6 ? new Tile("water", -1) :
                    row is >= 9 and <= 13 && x is >= 2 and <= 5 ? new Tile("woods", 0) :
                    row is >= 6 and <= 12 && x is >= 10 and <= 13 ? new Tile("rough", x is 11 or 12 ? 2 : 1) :
                    new Tile("clear", 0);
            }
            return map;
        }
    }
}
