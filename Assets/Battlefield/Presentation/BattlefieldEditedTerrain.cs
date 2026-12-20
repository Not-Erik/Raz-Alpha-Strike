using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private Mesh editedExcavation;
        private Material fieldworkInk;
        private readonly HashSet<Hex> editedCutouts = new();

        private static string GeneratedAssetId(GeneratedBuildingStyle style) => style switch
        {
            GeneratedBuildingStyle.Townhouse => "residential_townhouses__townhouse_1_hex",
            GeneratedBuildingStyle.Apartments => "residential_apartments__apartment_2_hex_ground_level",
            _ => "industry_and_agriculture__greenhouse_original_l1"
        };

        private void AddGeneratedAssets(MapDocument document, ProceduralBoard board)
        {
            proceduralCatalog ??= Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (proceduralCatalog == null) return;
            foreach (var spec in board.Structures)
            {
                var feature = document.features.FirstOrDefault(item => item.height > 0 &&
                    item.cells.Length == spec.Cells.Count && item.cells.Contains(document.Index(spec.Cells[0])));
                if (feature == null) continue;
                var id = GeneratedAssetId(spec.Style);
                var entry = proceduralCatalog.Find(id);
                for (int facing = 0; facing < 6; facing++)
                    if (proceduralCatalog.TryPlace(entry, spec.Cells[0], facing, out _, out var footprint) &&
                        footprint.Length == spec.Cells.Count && footprint.All(spec.Cells.Contains))
                    {
                        feature.cells = footprint.Select(document.Index).ToArray();
                        feature.asset = id;
                        feature.rotation = facing;
                        if (spec.Style == GeneratedBuildingStyle.Apartments)
                            feature.upper = "urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1";
                        break;
                    }
            }
        }

        private void PrepareEditedSurface()
        {
            editedCutouts.Clear();
            if (editedBoard == null) return;
            proceduralCatalog ??= Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (proceduralCatalog == null) return;
            foreach (var feature in editedBoard.features)
                if (proceduralCatalog.Find(feature.asset) is { RequiresCutout: true, prefab: not null })
                    editedCutouts.UnionWith(feature.cells.Select(editedBoard.HexAt));
        }

        private Mesh EditedSurfaceMesh(Hex hex, Mesh normal) => editedCutouts.Contains(hex)
            ? editedExcavation ??= HexGeometry.CreateMesh(excavation: true, separateWalls: StaticTerrainInstalled) : normal;

        private void CreateEditedFieldworks()
        {
            if (editedBoard == null) return;
            for (int i = 0; i < editedBoard.cells.Length; i++)
            {
                if (!editedBoard.cells[i].fieldwork || editedBoard.features.Any(feature => feature.cells.Contains(i) &&
                    proceduralCatalog?.Find(feature.asset)?.role == "trench")) continue;
                fieldworkInk ??= CreateMaterial(new Color(.42f, .29f, .18f));
                var hex = editedBoard.HexAt(i);
                var (x, z) = hex.ToPlane();
                var item = new GameObject("Fieldwork " + hex.ToOffset(), typeof(LineRenderer));
                item.transform.SetParent(terrainRoot.transform, false);
                item.transform.localPosition = new Vector3((float)x, map[hex].Elevation * ElevationStep + .017f, (float)z);
                var line = item.GetComponent<LineRenderer>();
                line.sharedMaterial = fieldworkInk;
                line.useWorldSpace = false;
                line.alignment = LineAlignment.TransformZ;
                item.transform.localRotation = Quaternion.Euler(90, 0, 0);
                line.startWidth = line.endWidth = .12f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.positionCount = 4;
                line.SetPositions(new[] { new Vector3(-.52f,.27f,0), new Vector3(-.30f,-.14f,0),
                    new Vector3(.30f,-.14f,0), new Vector3(.52f,.27f,0) });
            }
        }

        private void CreateEditedCatalogStructures()
        {
            if (proceduralCatalog == null) return;
            foreach (var feature in editedBoard.features)
            {
                var entry = proceduralCatalog.Find(feature.asset);
                if (entry?.prefab == null) continue;
                var anchor = editedBoard.HexAt(feature.cells[0]);
                if (proceduralCatalog.HasVegetation && RazgrizTerrainCatalog.IsVegetationModel(entry.id) &&
                    proceduralCatalog.Find(RazgrizTerrainCatalog.VegetationId(map[anchor].TerrainId))?.prefab != null)
                    continue;
                if (!Matches(entry, out var pivot)) continue;
                pivot.y = map[anchor].Elevation * ElevationStep;
                var intact = PlaceMapPrefab(entry, pivot, feature.rotation, terrainRoot.transform, "Edited: ");
                var upper = proceduralCatalog.Find(feature.upper);
                if (upper?.prefab != null && RazgrizTerrainCatalog.CanStack(entry, upper))
                {
                    var extension = PlaceMapPrefab(upper, pivot + Vector3.up * (upper.role == "roof_accessory" ? entry.actualHeightUnits : entry.stackStepUnits) *
                        proceduralCatalog.VerticalScale,
                        feature.rotation, terrainRoot.transform, "Edited: ");
                    extension.transform.SetParent(intact.transform, true);
                }
                var building = map.BuildingAt(anchor);
                if (feature.height <= 0 || building == null) continue;
                GameObject ruin = null;
                var damage = proceduralCatalog.DamagedVersion(entry.id);
                if (damage?.prefab != null && Matches(damage, out var ruinPivot))
                {
                    ruinPivot.y = pivot.y;
                    ruin = PlaceMapPrefab(damage, ruinPivot, feature.rotation, terrainRoot.transform, "Edited: ");
                    ruin.SetActive(false);
                }
                proceduralVolumes.Add((building, intact, ruin));
                foreach (var hex in building.Footprint) urbanVolumes[hex].enabled = false;

                bool Matches(RazgrizTerrainCatalog.Entry shape, out Vector3 origin) =>
                    proceduralCatalog.TryPlace(shape, anchor, feature.rotation, out origin, out var footprint) &&
                    footprint.Length == feature.cells.Length && footprint.All(cell => feature.cells.Contains(editedBoard.Index(cell)));
            }
        }
    }
}
