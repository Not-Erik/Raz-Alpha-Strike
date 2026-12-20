using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private readonly Dictionary<Hex, MeshRenderer> evolvingTerrain = new();

        private static BattlefieldMap CreateComplianceMap(MapSize size, BattlefieldEnvironment environment) =>
            BattlefieldMap.Create(size, hex => hex.ToOffset() switch
            {
                (4, 3) or (4, 4) => new Tile("heavy-woods", 0),
                (5, 3) => new Tile("light-woods", 0),
                (6, 4) => new Tile("ultra-woods", 0),
                (7, 10) => new Tile("light-jungle", 0),
                (7, 11) => new Tile("heavy-jungle", 0),
                (7, 12) => new Tile("ultra-jungle", 0),
                (8, 6) => new Tile("magma-crust", 0),
                (9, 6) => new Tile("magma-liquid", 0),
                (10, 6) => new Tile("swamp", 0),
                (10, 7) => new Tile("mud", 0),
                (9, 7) => new Tile("quicksand", 0),
                (11, 5) or (11, 6) => new Tile("paved", 0),
                (11, 7) or (11, 8) => new Tile("thin-ice", 0),
                (12, 7) or (12, 8) => new Tile("ice", 0),
                (12, 10) or (12, 11) => new Tile("water", -1, rapidsFlow: HexDirection.North),
                (12, 12) => new Tile("water", -1),
                (5, 7) => new Tile("snow", 0),
                (6, 7) => new Tile("tundra", 0),
                (6, 8) => new Tile("ultra-rough", 0),
                _ => new Tile("clear", 0)
            }, environment);

        private void AttachMapVisualEvents()
        {
            CreateVegetation();
            map.TerrainChanged += RefreshChangedHex;
            units.Turn.BridgeChanged += OnBridgeChanged;
            units.Turn.BuildingChanged += OnBuildingChanged;
            AttachBattleAudio();
        }

        private void DetachMapVisualEvents()
        {
            DetachBattleAudio();
            if (map != null) map.TerrainChanged -= RefreshChangedHex;
            if (units?.Turn is not { } turn) return;
            turn.BridgeChanged -= OnBridgeChanged;
            turn.BuildingChanged -= OnBuildingChanged;
        }

        // Unity reserves OnTerrainChanged for its native Terrain message.
        private void RefreshChangedHex(Hex hex)
        {
            if (!evolvingTerrain.TryGetValue(hex, out var renderer)) return;
            var tile = map[hex];
            var cell = renderer.transform;
            var position = cell.localPosition;
            var scale = cell.localScale;
            float bottom = position.y - scale.y;
            position.y = tile.Elevation * ElevationStep;
            cell.localPosition = position;
            scale.y = Mathf.Max(0.1f, position.y - bottom);
            cell.localScale = scale;
            SetTerrainMaterials(renderer, hex, tile);
            RefreshWater(hex, tile);
            RefreshVegetation(hex, tile, RoundedWoodsAt(hex));
            Physics.SyncTransforms();
        }
    }
}
