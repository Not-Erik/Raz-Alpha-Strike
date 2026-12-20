using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static partial class ProceduralMapGenerator
    {
        private const int Height = 17;
        public const int Attempts = 8;

        public static bool TryGenerate(MapSize size, MapGenerationSettings settings, MissionDefinition mission,
            out ProceduralBoard board, out string error, IReadOnlyList<UnitDefinition> allied = null,
            IReadOnlyList<UnitDefinition> enemy = null, int alliedCommander = -1, int enemyCommander = -1,
            OptionalBattleRules optional = OptionalBattleRules.All)
        {
            var flat = BattlefieldMap.Create(size, _ => new Tile("clear", 1));
            IReadOnlyList<MissionSite> sites = mission == null ? Array.Empty<MissionSite>() : MissionBoard.PlaceSites(flat, mission);
            var reserved = new HashSet<Hex>();
            var positions = new List<Deployment>();
            var forces = new[] { allied, enemy };
            var commanders = new[] { alliedCommander, enemyCommander };
            if (!DeploymentSlots(flat, mission, sites, forces, commanders, positions, out error))
            { board = null; return false; }
            foreach (var position in positions) reserved.Add(position.Hex);
            foreach (var site in sites) reserved.Add(site.Hex);
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                var layout = new Layout(size, settings, attempt, reserved, sites,
                    mission?.Kind is MissionKind.Pursuit or MissionKind.Retreat);
                board = layout.Build();
                if (board == null) { error = "No straight bridge crossing fits the river and road network."; continue; }
                BattlefieldMap map;
                IReadOnlyList<MissionSite> placed;
                try { map = board.Create(mission, null, out placed, optional); }
                catch (ArgumentException failure) { error = failure.Message; continue; }
                positions.Clear();
                if (DeploymentSlots(map, mission, placed, forces, commanders, positions, out error) &&
                    Validate(map, mission, placed, positions, out error)) return true;
            }
            board = null;
            error = $"No legal map after {Attempts} deterministic attempts. {error}";
            return false;
        }

        private sealed partial class Layout
        {
            private readonly MapSize size;
            private readonly int width, attempt;
            private readonly MapGenerationSettings settings;
            private readonly uint key;
            private readonly Tile[] tiles;
            private readonly bool[] protectedLand;
            private readonly HashSet<Hex> objectiveApproach = new();
            private readonly Dictionary<Hex, int> roads = new();
            private readonly List<GeneratedBuilding> buildings = new();
            private Hex[] span;
            private BridgeAccess[] access;
            private int streetLevel = 1;
            private readonly int center;
            private readonly int riverColumn;
            private readonly bool chase;

            internal Layout(MapSize size, MapGenerationSettings settings, int attempt, HashSet<Hex> reserved,
                IReadOnlyList<MissionSite> sites, bool chase)
            {
                this.size = size; this.settings = settings; this.attempt = attempt;
                this.chase = chase;
                width = (int)size; center = width / 2;
                key = Mix(unchecked((uint)settings.Seed + (uint)attempt * 0x9e3779b9u));
                tiles = new Tile[width * Height];
                protectedLand = new bool[tiles.Length];
                riverColumn = Math.Clamp(width / 4 + (int)(key % 3) - 1, 3, center - 4);
                foreach (var hex in reserved) protectedLand[Index(hex)] = true;
                foreach (var site in sites)
                {
                    objectiveApproach.Add(site.Hex);
                    for (int direction = 0; direction < 6; direction++) objectiveApproach.Add(site.Hex.Neighbor((HexDirection)direction));
                }
            }

            internal ProceduralBoard Build()
            {
                for (int row = 0; row < Height; row++)
                for (int column = 0; column < width; column++)
                {
                    var hex = Hex.FromOffset(column, row);
                    bool corridor = Backbone(column, row) || objectiveApproach.Contains(hex) || protectedLand[Index(hex)];
                    tiles[Index(hex)] = corridor ? new Tile("clear", 1) : Land(column, row);
                }
                bool river = settings.Water >= 25;
                if (river) River();
                if (settings.Water > 0) Lake();
                if (settings.Roads > 0 && !RoadNetwork(river)) return null;
                if (settings.Urban > 0) Neighborhood();
                return new ProceduralBoard(size, settings, attempt, tiles, roads, buildings, span, access);
            }

            private bool Backbone(int column, int row) =>
                column == 0 || column == width - 1 || row is 0 or Height - 1 ||
                column == center || row == Height / 2 || chase && Math.Abs(row - Height / 2) <= 2;

            private Tile Land(int x, int y)
            {
                int broad = Field(x, y, 8, 1);
                int detail = Field(x, y, 4, 2);
                int valley = 260 - Math.Abs(y * 40 - 285 - (Field(x, 0, 8, 3) - 512) / 3);
                int heightField = (3 * broad + detail) / 4 - Math.Max(0, valley) / 2;
                var biome = settings.Transition.HasValue && x * 1000 / (width - 1) + (detail - 512) / 2 > 500
                    ? settings.Transition.Value : settings.Biome;
                int multiplier = biome is MapBiome.Mountain or MapBiome.Volcanic ? 8 : 5;
                int height = Math.Clamp(1 + (heightField - 450) * settings.Elevation * multiplier / 45000, 0, 6);
                int scale = 3 + settings.Clustering / 18;
                int cover = Field(x, y, scale, 11), texture = Field(x, y, scale, 17);
                string terrain = Surface(biome, height, cover, texture);
                return new Tile(terrain, height, iceDepth: terrain == "thin-ice" ? 1 + (detail % 3) : 2);
            }

            private string Surface(MapBiome biome, int height, int cover, int texture)
            {
                int trees = 1000 - settings.Vegetation * 6;
                int rough = 1000 - settings.Roughness * 7;
                bool leafy = cover > trees, broken = texture > rough;
                return biome switch
                {
                    MapBiome.Forest => leafy ? Forest(cover, jungle: false) : broken ? "rough" : "clear",
                    MapBiome.Jungle => leafy ? Forest(cover, jungle: true) : broken ? "swamp" : "clear",
                    MapBiome.Desert => broken ? cover > 760 ? "quicksand" : "gravel" : "sand",
                    MapBiome.Mountain => broken ? height > 2 ? "ultra-rough" : "rough" : height > 3 && leafy ? "snow" : "clear",
                    MapBiome.Arctic => broken ? cover > 700 ? "thin-ice" : "ice" : leafy ? "snow" : "tundra",
                    MapBiome.Wetlands => leafy ? cover > 750 ? "swamp" : "mud" : broken ? "light-woods" : "clear",
                    MapBiome.Volcanic => broken ? cover > 720 ? "magma-liquid" : "magma-crust" : leafy ? "ultra-rough" : "gravel",
                    MapBiome.Urban => broken ? cover > 700 ? "ultra-rubble" : "rubble" : leafy ? "paved" : "clear",
                    MapBiome.Industrial => broken ? cover > 720 ? "crater" : "gravel" : leafy ? texture < 400 ? "rails" : "rubble" : "clear",
                    MapBiome.Barren => broken ? cover > 650 ? "crater" : "ultra-rough" : "rough",
                    _ => leafy ? cover > 800 ? "woods" : "planted-fields" : broken ? "rough" : "clear"
                };
            }

            private static string Forest(int cover, bool jungle)
            {
                if (jungle) return cover > 900 ? "ultra-jungle" : cover > 760 ? "heavy-jungle" : "light-jungle";
                return cover > 900 ? "ultra-woods" : cover > 760 ? "heavy-woods" : "light-woods";
            }

            private int Field(int x, int y, int scale, int salt)
            {
                int gx = x / scale, gy = y / scale;
                int tx = (x % scale) * 1024 / scale, ty = (y % scale) * 1024 / scale;
                tx = Smooth(tx); ty = Smooth(ty);
                return Blend(Blend(Sample(gx, gy, salt), Sample(gx + 1, gy, salt), tx),
                    Blend(Sample(gx, gy + 1, salt), Sample(gx + 1, gy + 1, salt), tx), ty);
            }

            private int Sample(int x, int y, int salt) => (int)(Mix(key ^ unchecked((uint)(x * 73856093 ^ y * 19349663 ^ salt * 83492791))) & 1023);
            private static int Blend(int a, int b, int percent) => a + (b - a) * percent / 1024;
            private static int Smooth(int value) => (int)((long)value * value * (3072 - 2 * value) / (1024 * 1024));
            private int Index(Hex point) { var (column, row) = point.ToOffset(); return row * width + column; }
            private bool Contains(Hex point) { var (column, row) = point.ToOffset(); return (uint)column < width && (uint)row < Height; }

            private static uint Mix(uint value)
            {
                unchecked
                {
                    value = (value ^ (value >> 16)) * 0x7feb352du;
                    value = (value ^ (value >> 15)) * 0x846ca68bu;
                    return value ^ (value >> 16);
                }
            }

            private void River()
            {
                int previous = riverColumn;
                for (int row = 1; row < Height - 1; row++)
                {
                    int current = riverColumn + Math.Clamp((Field(0, row, 5, 29) - 480) / 210, -1, 1);
                    if (row is >= 7 and <= 9) current = riverColumn;
                    int spread = settings.Water >= 75 && width > 16 ? 1 : 0;
                    for (int column = Math.Min(previous, current); column <= Math.Max(previous, current) + spread; column++)
                    {
                        var cell = Hex.FromOffset(column, row);
                        if (!protectedLand[Index(cell)] && !objectiveApproach.Contains(cell))
                            tiles[Index(cell)] = new Tile("water", -1 - Field(column, row, 4, 31) * (1 + settings.Water / 19) / 1024);
                    }
                    previous = current;
                }
            }

            private void Lake()
            {
                int x = width * 3 / 4 + (int)(key % 3) - 1;
                int y = 5 + ((key & 16) == 0 ? 0 : 6);
                int radius = settings.Water >= 75 ? 3 : settings.Water >= 35 ? 2 : 1;
                var origin = Hex.FromOffset(x, y);
                for (int row = Math.Max(1, y - radius); row <= Math.Min(Height - 2, y + radius); row++)
                for (int column = Math.Max(center + 1, x - radius); column <= Math.Min(width - 2, x + radius); column++)
                {
                    var cell = Hex.FromOffset(column, row);
                    int distance = origin.Distance(cell);
                    if (distance > radius || Backbone(column, row) || protectedLand[Index(cell)] ||
                        objectiveApproach.Contains(cell) || distance == radius && Field(column, row, 3, 43) < 350) continue;
                    tiles[Index(cell)] = new Tile("water", -(1 + (radius - distance) * (1 + settings.Water / 34)));
                }
            }
        }
    }
}
