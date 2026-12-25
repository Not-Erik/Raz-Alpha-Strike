using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private readonly Dictionary<Hex, MeshRenderer> urbanTerrain = new();
        private readonly Dictionary<Hex, MeshRenderer> urbanVolumes = new();
        private readonly List<Material> urbanMaterials = new();
        private MaterialPropertyBlock urbanTint;

        private void ConfigureUrban() => hud.ConfigureUrban(
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.Urban),
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.UrbanFire));

        private BattlefieldMap UrbanFixture(bool fire, bool overpass = false, bool showcase = false)
        {
            var conditions = new BattlefieldEnvironment(nextEnvironmentEnabled,
                wind: fire ? 1 : 0, windDirection: fire ? HexDirection.SouthEast : null, fireRules: fire && nextFireEnabled);
            var battlefield = BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                var point = hex.ToOffset();
                bool ramp = overpass && point is (6, 7) or (10, 7) || showcase && point is (15, 4) or (20, 6);
                if (showcase && point is (8, 4) or (8, 8)) return new Tile("clear", 2);
                if (showcase && point is (8, 3) or (7, 8)) return new Tile("clear", 1);
                return new Tile(showcase && point is (17, 5) or (18, 5) ? "rough" : "clear", ramp ? 1 : 0);
            }, conditions);
            void Building(string name, BuildingKind kind, int height, Hex[] cells, int? cf = null, bool wall = false)
                => battlefield.AddBuilding(new BattlefieldBuilding(name, kind, height, cells, cf, wall));
            Hex At(int x, int y) => Hex.FromOffset(x, y);
            Building("Foundry", BuildingKind.Heavy, 4, new[] { At(8, 9), At(9, 8), At(9, 9) });
            Building("Warehouse", BuildingKind.Medium, 2, new[] { At(7, 9), At(7, 10) });
            Building("Dispatch", BuildingKind.Light, 2, new[] { At(6, 9) });
            Building("Barricade", BuildingKind.Medium, 1, new[] { At(8, 10) }, wall: true);
            Building("Command post", BuildingKind.Hardened, 4, new[] { At(12, 10), At(12, 11) });
            Building("Bunker", BuildingKind.HeavyCastle, 4, new[] { At(16, 12), At(16, 13) });
            if (overpass) AddUrbanBridges(battlefield);
            if (showcase)
            {
                battlefield.AddBridge(new BattlefieldBridge("North elevated road", 7, 2,
                    new[] { At(16, 5), At(17, 5), At(18, 5), At(19, 5), At(18, 4) },
                    new BridgeAccess(At(16, 5), At(15, 4)), new BridgeAccess(At(19, 5), At(20, 6))));
                battlefield.AddBridge(new BattlefieldBridge("Upper crossing", 8, 4,
                    new[] { At(8, 5), At(8, 6), At(8, 7) },
                    new BridgeAccess(At(8, 5), At(8, 4)), new BridgeAccess(At(8, 7), At(8, 8))));
            }
            if (conditions.FireRules) conditions.AddZone(At(7, 9), EnvironmentalHex.Fire);
            return battlefield;
        }

        private void CreateUrbanVolumes()
        {
            urbanVolumes.Clear();
            if (map.Buildings.Count == 0) return;
            if (urbanMaterials.Count == 0)
                foreach (var color in new[] { new Color(0.62f, 0.53f, 0.42f), new Color(0.47f, 0.53f, 0.54f),
                    new Color(0.44f, 0.47f, 0.50f), new Color(0.37f, 0.40f, 0.47f),
                    new Color(0.36f, 0.37f, 0.40f), new Color(0.29f, 0.34f, 0.40f) })
                    urbanMaterials.Add(CreateMaterial(color));
            urbanTint ??= new MaterialPropertyBlock();
            foreach (var building in map.Buildings)
            {
                foreach (var hex in building.Footprint)
                {
                    var volume = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    volume.name = $"{building.Name} {hex.ToOffset()}";
                    volume.layer = TerrainLayer;
                    volume.transform.SetParent(terrainRoot.transform, false);
                    var renderer = volume.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = urbanMaterials[(int)building.Kind];
                    urbanVolumes.Add(hex, renderer);
                    SetUrbanVolume(hex, building, renderer, cutaway: false);
                }
            }
        }

        private void SetUrbanVolume(Hex hex, BattlefieldBuilding building, MeshRenderer renderer, bool cutaway)
        {
            if (building.Collapsed)
            {
                if (renderer.gameObject.activeSelf)
                {
                    if (selectedRenderer == renderer) SelectTerrain(hex, urbanTerrain[hex]);
                    renderer.gameObject.SetActive(false);
                    foreach (var entry in approachRenderers)
                        if (entry.Key.Access.Approach.Equals(hex) && entry.Key.Access.Roof)
                            entry.Value.gameObject.SetActive(false);
                    SetTerrainMaterials(urbanTerrain[hex], hex, map[hex]);
                }
                return;
            }
            float height = (cutaway ? 0.15f : building.Height) * ElevationStep;
            var (x, z) = hex.ToPlane();
            var position = new Vector3((float)x, map[hex].Elevation * ElevationStep + height / 2, (float)z);
            var scale = new Vector3(1.48f, height, building.IsWall ? 0.5f : 1.48f);
            if (renderer.transform.localPosition != position) renderer.transform.localPosition = position;
            if (renderer.transform.localScale != scale) renderer.transform.localScale = scale;
        }

        private void OnBuildingChanged(BattlefieldBuilding building)
        {
            foreach (var hex in building.Footprint)
            {
                if (!urbanVolumes.TryGetValue(hex, out var renderer)) continue;
                SetUrbanVolume(hex, building, renderer, cutaway: false);
                if (!building.Collapsed)
                {
                    renderer.GetPropertyBlock(urbanTint);
                    var baseColor = renderer.sharedMaterial.GetColor("_BaseColor");
                    urbanTint.SetColor("_BaseColor", Color.Lerp(baseColor * 0.45f, baseColor, (float)building.Cf / building.MaxCf));
                    renderer.SetPropertyBlock(urbanTint);
                }
            }
            if (building.Collapsed)
            {
                foreach (var piece in units.Visuals)
                    if (!piece.State.IsDestroyed && piece.State.Carrier == null && !piece.State.Airborne && !piece.State.OnBridgeDeck &&
                        map.BuildingAt(piece.State.Position) == building)
                        piece.transform.localPosition = MovementOverlay.Position(map, piece.State.Position, ElevationStep, piece.State.Definition.Profile);
                Physics.SyncTransforms();
            }
            RefreshProceduralStructures();
            RefreshRazgrizVisuals();
            hud.Inspect(Describe(previousHover), Describe(selected));
        }

        private void RefreshUrban()
        {
            foreach (var cell in urbanVolumes)
            {
                var building = map.BuildingAt(cell.Key);
                if (building.Collapsed) continue;
                bool cutaway = false;
                foreach (var piece in units.Visuals)
                    if (piece.State.Position.Equals(cell.Key) && !piece.State.IsDestroyed &&
                        piece.State.BuildingPosition == BuildingPosition.Interior && piece.State.Carrier == null)
                    {
                        cutaway = true;
                        break;
                    }
                SetUrbanVolume(cell.Key, building, cell.Value, cutaway);
            }
            RefreshProceduralStructures();
            RefreshRazgrizVisuals();
        }

        private string DescribeStructure(Hex hex)
        {
            if (map.BuildingAt(hex) is not { } building) return "";
            if (building.Collapsed) return $" · {building.Name} collapsed, CF 0/{building.MaxCf}";
            string interior = "";
            if (!building.IsWall)
            {
                bool occupied = false;
                foreach (var piece in units.Visuals)
                    if (piece.State.BuildingPosition == BuildingPosition.Interior && !piece.State.IsDestroyed &&
                        map.BuildingAt(piece.State.Position) == building)
                    {
                        occupied = true;
                        break;
                    }
                interior = occupied ? " · Interior occupied" : " · Interior vacant";
            }
            return $" · {building.Name} ({building.Kind}{(building.IsWall ? " wall" : "")}), {building.Height} levels, " +
                $"CF {building.Cf}/{building.MaxCf}, damage {building.MaxCf - building.Cf}{interior}";
        }

        private Hex? LegalBuildingMelee()
        {
            var attacker = units.Selected?.State;
            if (shotBuilding is { } prior && units.Turn.PreviewBuildingMelee(attacker, prior, out _)) return prior;
            foreach (var building in map.Buildings)
            foreach (var hex in building.Footprint)
                if (units.Turn.PreviewBuildingMelee(attacker, hex, out _)) return hex;
            foreach (var bridge in map.Bridges)
            foreach (var hex in bridge.Footprint)
                if (units.Turn.PreviewBuildingMelee(attacker, hex, out _)) return hex;
            return null;
        }

        private void SelectBuilding(Hex hex)
        {
            bool changed = !System.Nullable.Equals(shotBuilding, hex);
            bool melee = physicalSelected;
            ClearShot(keepTargetCamera: true);
            physicalSelected = melee;
            shotBuilding = hex;
            var building = map.StructureAt(hex);
            string name = building != null ? $"{building.Name} · CF {building.Cf}/{building.MaxCf}" : "Building";
            var focusPoint = MovementOverlay.Position(map, hex, ElevationStep);
            focusPoint.y = map.LiveBridgeAt(hex) is { } bridge ? bridge.DeckLevel * ElevationStep :
                focusPoint.y + map[hex].BuildingHeight * ElevationStep * 0.5f;
            if (changed) FocusTarget(transform.TransformPoint(focusPoint));
            if (melee)
            {
                shotLegal = units.Turn.PreviewBuildingMelee(units.Selected.State, hex, out var preview);
                if (shotLegal) hud.ShowPhysicalShot(name, preview, true);
                else hud.ShowUnavailablePhysicalShot(name, units.Selected.State.Position.Distance(hex));
                return;
            }
            buildingPreview = units.Turn.PreviewBuilding(units.Selected.State, hex);
            PreviewShot(hex, name, buildingPreview.Value, true);
        }
    }
}
