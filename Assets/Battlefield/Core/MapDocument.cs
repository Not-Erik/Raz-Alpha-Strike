using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    public struct MapCell
    {
        public string terrain;
        public int elevation, waterSurface, iceDepth, rapids, roadPorts, roadStencil;
        public bool road, fieldwork, roundedWoods;

        public MapCell(Tile tile)
        {
            terrain = tile.TerrainId; elevation = tile.Elevation; waterSurface = tile.WaterSurface;
            iceDepth = tile.IceDepth; rapids = tile.RapidsFlow.HasValue ? (int)tile.RapidsFlow.Value : -1;
            roadPorts = roadStencil = 0; road = false; fieldwork = false; roundedWoods = false;
        }

        public Tile Tile => new(terrain, elevation, waterSurface: waterSurface,
            rapidsFlow: rapids < 0 ? null : (HexDirection?)rapids, iceDepth: iceDepth);
    }

    [Serializable]
    public sealed class MapFeature
    {
        public string label, asset, upper;
        public int rotation, height, kind, cf, deck;
        public bool wall, hangar, bridge, limitedRamp, fieldwork;
        public int[] cells = Array.Empty<int>();
        public int[] approaches = Array.Empty<int>(), entrances = Array.Empty<int>();
        public bool[] rooftops = Array.Empty<bool>();

        public MapFeature Copy() => new()
        {
            label = label, asset = asset, upper = upper, rotation = rotation, height = height, kind = kind,
            cf = cf, deck = deck, wall = wall, hangar = hangar, bridge = bridge, limitedRamp = limitedRamp, fieldwork = fieldwork,
            cells = (int[])cells.Clone(), approaches = (int[])approaches.Clone(),
            entrances = (int[])entrances.Clone(), rooftops = (bool[])rooftops.Clone()
        };
    }

    [Serializable]
    public sealed class MapDocument
    {
        public const int Version = 1;
        public int version = Version;
        public string name = "Untitled map";
        public string id;
        public int width;
        public MapCell[] cells;
        public MapFeature[] features = Array.Empty<MapFeature>();

        public MapSize Size => (MapSize)width;
        public int Index(Hex hex) { var (column, row) = hex.ToOffset(); return row * width + column; }
        public Hex HexAt(int index) => Hex.FromOffset(index % width, index / width);
        public bool Contains(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return (uint)column < (uint)width && (uint)row < 17;
        }

        public static MapDocument Blank(MapSize size) => Capture(BattlefieldMap.Create(size, _ => new Tile("clear", 0)));

        public static MapDocument Capture(BattlefieldMap map, IReadOnlyDictionary<Hex, int> roads = null)
        {
            var document = new MapDocument { width = map.Width, cells = new MapCell[map.Count] };
            for (int i = 0; i < map.Count; i++)
            {
                var hex = document.HexAt(i);
                document.cells[i] = new MapCell(map.BuildingAt(hex) is { Collapsed: true } ? map[hex] : map.RawTile(hex));
                document.cells[i].fieldwork = map.FieldworkAt(hex);
                if (roads != null && roads.TryGetValue(hex, out int ports))
                {
                    document.cells[i].roadPorts = ports;
                    document.cells[i].road = ports != 0 && document.cells[i].terrain != "water" && map.BridgeAt(hex) == null;
                }
            }
            var buildings = map.Buildings.Where(building => !building.Collapsed).Select(building => new MapFeature
            {
                label = building.Name, kind = (int)building.Kind, height = building.Height, cf = building.MaxCf,
                cells = building.Footprint.Select(document.Index).ToArray(), wall = building.IsWall, hangar = building.IsHangar
            });
            var bridges = map.Bridges.Where(bridge => !bridge.Collapsed).Select(bridge => new MapFeature
            {
                label = bridge.Name, bridge = true, deck = bridge.DeckLevel, cf = bridge.MaxCf,
                cells = bridge.Footprint.Select(document.Index).ToArray(), entrances = bridge.Accesses.Select(a => document.Index(a.Deck)).ToArray(),
                approaches = bridge.Accesses.Select(a => document.Index(a.Approach)).ToArray(), rooftops = bridge.Accesses.Select(a => a.Roof).ToArray()
            });
            document.features = buildings.Concat(bridges).ToArray();
            return document;
        }

        public MapDocument Copy() => new()
        {
            version = version, name = name, id = id, width = width, cells = (MapCell[])cells.Clone(),
            features = features.Select(feature => feature.Copy()).ToArray()
        };

        public IReadOnlyDictionary<Hex, int> Roads()
        {
            var map = new Dictionary<Hex, int>();
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].roadPorts > 0) map.Add(HexAt(i), cells[i].roadPorts);
            return map;
        }

        public BattlefieldMap Create(MissionDefinition mission, BattlefieldEnvironment environment, out IReadOnlyList<MissionSite> sites,
            OptionalBattleRules optional = OptionalBattleRules.All)
        {
            if (version != Version || width is not (16 or 32 or 48) || cells == null || cells.Length != width * 17 || features == null)
                throw new ArgumentException("Unsupported or incomplete map document.");
            foreach (var cell in cells)
                if (string.IsNullOrWhiteSpace(cell.terrain) || cell.roadPorts is < 0 or > 63 || cell.roadStencil is < 0 or > 63 || cell.rapids is < -1 or > 5 ||
                    cell.elevation is < -4096 or > 4096 || cell.waterSurface is < -4096 or > 4096)
                    throw new ArgumentException("Invalid terrain record.");
            foreach (var feature in features)
                if (feature == null || feature.cells == null || feature.cells.Length == 0 ||
                    feature.cells.Any(i => (uint)i >= cells.Length) || feature.cells.Distinct().Count() != feature.cells.Length ||
                    feature.rotation is < 0 or > 5 || feature.height is < 0 or > 32 ||
                    feature.bridge && (feature.approaches == null || feature.entrances == null || feature.rooftops == null ||
                    feature.approaches.Length != feature.entrances.Length || feature.approaches.Length != feature.rooftops.Length ||
                    feature.approaches.Any(i => (uint)i >= cells.Length) || feature.entrances.Any(i => (uint)i >= cells.Length)))
                    throw new ArgumentException("Invalid structure or asset footprint.");
            var map = BattlefieldMap.Create(Size, hex => cells[Index(hex)].Tile, environment);
            map.OptionalRules = optional;
            foreach (var feature in features)
                if (!feature.bridge && feature.height > 0)
                    map.AddBuilding(new BattlefieldBuilding(feature.label, (BuildingKind)feature.kind, feature.height,
                        feature.cells.Select(HexAt).ToArray(), feature.cf, feature.wall, feature.hangar));
            foreach (var feature in features)
                if (feature.bridge)
                {
                    var access = feature.approaches.Select((point, i) =>
                        new BridgeAccess(HexAt(feature.entrances[i]), HexAt(point), feature.rooftops[i])).ToArray();
                    if (feature.limitedRamp)
                        foreach (var entry in access)
                        {
                            var bank = map[entry.Approach];
                            int level = bank.SurfaceElevation + (entry.Roof ? bank.BuildingHeight : 0);
                            if (bank.TerrainId == "water" || Math.Abs(feature.deck - level) > 1)
                                throw new ArgumentException("This bridge requires dry approaches and ramps of at most one level.");
                        }
                    map.AddBridge(new BattlefieldBridge(feature.label, feature.cf, feature.deck, feature.cells.Select(HexAt).ToArray(), access));
                }
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].fieldwork)
                {
                    if (cells[i].terrain == "water") throw new ArgumentException("Fieldworks require dry terrain.");
                    map.CompleteFieldwork(HexAt(i));
                }
            sites = mission == null ? Array.Empty<MissionSite>() : MissionBoard.PlaceSites(map, mission);
            return map;
        }
    }
}
