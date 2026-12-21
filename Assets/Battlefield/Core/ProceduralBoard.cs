using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace AlphaStrike.Battlefield
{
    public enum MapBiome { Grassland, Forest, Jungle, Desert, Mountain, Arctic, Wetlands, Volcanic, Urban, Industrial, Barren }

    public readonly struct MapGenerationSettings
    {
        public int Seed { get; }
        public MapBiome Biome { get; }
        public MapBiome? Transition { get; }
        public int Elevation { get; }
        public int Vegetation { get; }
        public int Water { get; }
        public int Roughness { get; }
        public int Roads { get; }
        public int Urban { get; }
        public int Clustering { get; }

        public MapGenerationSettings(int seed, MapBiome biome = MapBiome.Grassland, MapBiome? transition = null, int elevation = 55,
            int vegetation = 55, int water = 55, int roughness = 45, int roads = 50, int urban = 40, int clustering = 55)
        {
            Seed = seed; Biome = biome; Transition = transition;
            Elevation = Math.Clamp(elevation, 0, 100); Vegetation = Math.Clamp(vegetation, 0, 100);
            Water = Math.Clamp(water, 0, 100); Roughness = Math.Clamp(roughness, 0, 100);
            Roads = Math.Clamp(roads, 0, 100); Urban = Math.Clamp(urban, 0, 100); Clustering = Math.Clamp(clustering, 0, 100);
        }
    }

    public enum GeneratedBuildingStyle { Townhouse, Apartments, Works }

    public readonly struct GeneratedBuilding
    {
        public GeneratedBuildingStyle Style { get; }
        public BuildingKind Kind { get; }
        public int Height { get; }
        public IReadOnlyList<Hex> Cells { get; }

        internal GeneratedBuilding(GeneratedBuildingStyle style, BuildingKind kind, int height, Hex[] cells)
        { Style = style; Kind = kind; Height = height; Cells = Array.AsReadOnly(cells); }

        internal BattlefieldBuilding Create() => new(Style switch
        {
            GeneratedBuildingStyle.Townhouse => "Townhouse",
            GeneratedBuildingStyle.Apartments => "Apartments",
            _ => "Industrial works"
        }, Kind, Height, Cells);
    }

    public sealed class ProceduralBoard
    {
        public const int FormatVersion = 1;
        public MapSize Size { get; }
        public int Seed => Settings.Seed;
        public MapGenerationSettings Settings { get; }
        public int Attempt { get; }
        public IReadOnlyDictionary<Hex, int> RoadPorts { get; }
        public IReadOnlyList<GeneratedBuilding> Structures { get; }
        private readonly Tile[] tiles;
        private readonly Hex[] span;
        private readonly BridgeAccess[] access;

        internal ProceduralBoard(MapSize size, MapGenerationSettings settings, int attempt, Tile[] tiles, Dictionary<Hex, int> ports,
            List<GeneratedBuilding> structures, Hex[] span, BridgeAccess[] access)
        {
            Size = size; Settings = settings; Attempt = attempt;
            this.tiles = tiles; this.span = span; this.access = access;
            RoadPorts = new ReadOnlyDictionary<Hex, int>(ports);
            Structures = structures.AsReadOnly();
        }

        private ProceduralBoard(ProceduralBoard original, Tile[] tiles)
        {
            (Size, Settings, Attempt, RoadPorts, Structures, span, access) =
                (original.Size, original.Settings, original.Attempt, original.RoadPorts, original.Structures, original.span, original.access);
            this.tiles = tiles;
        }

        public ProceduralBoard WithSurfaceChanges(IEnumerable<(Hex Position, Tile Surface)> changes)
        {
            var updated = (Tile[])tiles.Clone();
            foreach (var change in changes)
            {
                var (column, row) = change.Position.ToOffset();
                if ((uint)column >= (uint)Size || (uint)row >= 17) throw new ArgumentOutOfRangeException(nameof(changes));
                updated[row * (int)Size + column] = change.Surface;
            }
            return new ProceduralBoard(this, updated);
        }

        public BattlefieldMap Create(MissionDefinition mission, BattlefieldEnvironment environment, out IReadOnlyList<MissionSite> sites,
            OptionalBattleRules optional = OptionalBattleRules.All)
        {
            var map = BattlefieldMap.Create(Size, hex =>
            {
                var (column, row) = hex.ToOffset();
                return tiles[row * (int)Size + column];
            }, environment);
            map.OptionalRules = optional;
            foreach (var structure in Structures) map.AddBuilding(structure.Create());
            if (span != null) map.AddBridge(new BattlefieldBridge("River crossing", 8, 1, span, access));
            sites = mission == null ? Array.Empty<MissionSite>() : MissionBoard.PlaceSites(map, mission);
            return map;
        }
    }
}
