using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private readonly Dictionary<Hex, MeshRenderer> evolvingTerrain = new();
        private const float TerrainFoundation = 1.1f;
        private float terrainBaseHeight;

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
            units.Turn.BridgeChanged += RefreshBridgeView;
            units.Turn.BuildingChanged += RefreshBuildingView;
            if (!editingPreview)
            {
                units.Turn.DamageAllocated += ShowAllocatedImpact;
                units.Turn.ArtilleryLaunched += ShowArtilleryLaunch;
                foreach (var building in map.Buildings) visualStructureCf[building] = building.Cf;
                foreach (var bridge in map.Bridges) visualStructureCf[bridge] = bridge.Cf;
            }
            AttachBattleAudio();
        }

        private void DetachMapVisualEvents()
        {
            DetachBattleAudio();
            if (map != null) map.TerrainChanged -= RefreshChangedHex;
            if (units?.Turn is not { } turn) return;
            turn.BridgeChanged -= RefreshBridgeView;
            turn.BuildingChanged -= RefreshBuildingView;
            turn.DamageAllocated -= ShowAllocatedImpact;
            turn.ArtilleryLaunched -= ShowArtilleryLaunch;
            visualStructureCf.Clear();
        }

        private readonly Dictionary<BattlefieldStructure, int> visualStructureCf = new();

        private void ShowAllocatedImpact(UnitState unit, int armor, int structure) =>
            combatFeedback.AllocatedImpact(units.Find(unit), armor + structure, animation.Speed);

        private void ShowArtilleryLaunch(UnitState unit, Hex point, bool missile) =>
            combatFeedback.ArtilleryLaunch(units.Find(unit), AudioPoint(point), missile, animation.Speed);

        private void RefreshBuildingView(BattlefieldBuilding building)
        {
            OnBuildingChanged(building);
            if (!editingPreview) ShowStructureImpact(building);
        }

        private void RefreshBridgeView(BattlefieldBridge bridge)
        {
            OnBridgeChanged(bridge);
            if (!editingPreview) ShowStructureImpact(bridge);
        }

        private void ShowStructureImpact(BattlefieldStructure structure)
        {
            if (visualStructureCf.TryGetValue(structure, out int before) && before > structure.Cf)
            {
                var center = transform.TransformPoint(MovementOverlay.Position(map, structure.Footprint[0], ElevationStep));
                tacticalAudio?.Play(structure.Collapsed ? "sfx.combat.destruction.building_collapse" : "sfx.combat.hit.building", center);
                combatFeedback.ArtilleryBurst(center + Vector3.up * .2f, structure.Collapsed ? 2 : 0, animation.Speed);
            }
            visualStructureCf[structure] = structure.Cf;
        }

        // Unity reserves OnTerrainChanged for its native Terrain message.
        private void RefreshChangedHex(Hex hex)
        {
            if (!evolvingTerrain.TryGetValue(hex, out var renderer)) return;
            var tile = map[hex];
            var cell = renderer.transform;
            var position = cell.localPosition;
            position.y = tile.Elevation * ElevationStep;
            cell.localPosition = position;
            float requiredBase = position.y - TerrainFoundation;
            if (requiredBase < terrainBaseHeight - .001f)
            {
                terrainBaseHeight = requiredBase;
                foreach (var neighbor in evolvingTerrain.Values) FitTerrainColumn(neighbor.transform);
            }
            else FitTerrainColumn(cell);
            SetTerrainMaterials(renderer, hex, tile);
            RefreshWater(hex, tile);
            RefreshVegetation(hex, tile, RoundedWoodsAt(hex));
            Physics.SyncTransforms();
        }

        private void FitTerrainColumn(Transform cell)
        {
            var scale = cell.localScale;
            scale.y = cell.localPosition.y - terrainBaseHeight;
            cell.localScale = scale;
        }
    }
}
