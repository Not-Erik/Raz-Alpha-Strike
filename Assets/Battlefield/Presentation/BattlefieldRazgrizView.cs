using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private sealed class RazgrizStructureView
        {
            internal BattlefieldBuilding Building;
            internal GameObject Intact, Ruin;
        }

        private sealed class RazgrizPlacement
        {
            internal RazgrizTerrainCatalog.Entry Asset, Upper, Accessory;
            internal Hex Anchor;
            internal int Facing;
            internal BattlefieldBuilding Building;
        }

        private RazgrizTerrainCatalog razgriz;
        private Mesh excavationMesh;
        private readonly List<RazgrizPlacement> razgrizPlacements = new();
        private readonly Dictionary<Hex, int> razgrizRoads = new();
        private readonly List<RazgrizStructureView> razgrizStructures = new();
        private readonly Dictionary<Hex, GameObject> razgrizCover = new();
        private readonly HashSet<Hex> razgrizCutouts = new();

        private void ConfigureRazgriz()
        {
            razgriz = Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (razgriz != null)
                hud.ConfigureRazgriz(() => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.RazgrizShowcase));
        }

        private void ClearRazgrizPlacements()
        {
            razgrizPlacements.Clear();
            razgrizRoads.Clear();
            razgrizStructures.Clear();
            razgrizCover.Clear();
            razgrizCutouts.Clear();
        }

        private BattlefieldMap RazgrizFixture(BattlefieldEnvironment environment)
        {
            static Hex At(int column, int row) => Hex.FromOffset(column, row);
            var forest = At(9, 12);
            var excavation = At(16, 7);
            for (int row = 4; row < 14; row++) Connect(At(12, row), HexDirection.North);
            Hex cross = At(12, 8);
            Connect(Connect(Connect(cross, HexDirection.NorthEast), HexDirection.SouthEast), HexDirection.NorthEast);
            Connect(Connect(cross, HexDirection.NorthWest), HexDirection.SouthWest);
            Connect(Connect(At(12, 11), HexDirection.SouthEast), HexDirection.SouthEast);

            var battlefield = BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                if (razgrizRoads.ContainsKey(hex)) return new Tile("paved", 0);
                if (hex.Equals(forest)) return new Tile("woods", 0);
                if (hex.Equals(excavation)) return new Tile("rough", 0);
                if (hex.Equals(At(18, 10))) return new Tile("clear", 1);
                return new Tile("clear", 0);
            }, environment);

            Add("residential_apartments__apartment_2_hex_ground_level", At(9, 8), 1, BuildingKind.Medium, 2,
                "urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1",
                "accessories__small_radar_dish");
            Add("urban_and_logistics_large_facilities__mech_bay_5_hex_l3", At(17, 12), 0, BuildingKind.Heavy, 3);
            Add("industry_and_agriculture__greenhouse_original_l1", At(18, 10), 0, BuildingKind.Light, 1);
            Add("residential_townhouses__townhouse_1_hex", At(11, 10), 5, BuildingKind.Light, 1);
            Add("nature__dense_star_forest_l2", forest, 0);
            Add("heavy_industry__excavation_pit_l0", excavation, 2);
            return battlefield;

            Hex Connect(Hex from, HexDirection direction)
            {
                int side = (int)direction;
                var to = from.Neighbor(direction);
                razgrizRoads.TryGetValue(from, out int start);
                razgrizRoads.TryGetValue(to, out int end);
                razgrizRoads[from] = start | (1 << side);
                razgrizRoads[to] = end | (1 << ((side + 3) % 6));
                return to;
            }

            void Add(string id, Hex anchor, int facing, BuildingKind? kind = null, int height = 0,
                string upperId = null, string accessoryId = null)
            {
                var entry = razgriz.Find(id);
                if (!razgriz.TryPlace(entry, anchor, facing, out _, out var cells) ||
                    cells.Any(cell => !battlefield.Contains(cell) || battlefield[cell].Elevation != battlefield[anchor].Elevation))
                    throw new System.InvalidOperationException("Razgriz fixture has a misaligned footprint: " + id);
                var placement = new RazgrizPlacement
                {
                    Asset = entry, Anchor = anchor, Facing = facing,
                    Upper = razgriz.Find(upperId), Accessory = razgriz.Find(accessoryId)
                };
                if (kind.HasValue)
                {
                    placement.Building = new BattlefieldBuilding(entry.name, kind.Value, height, cells);
                    battlefield.AddBuilding(placement.Building);
                }
                if (entry.RequiresCutout) razgrizCutouts.UnionWith(cells);
                razgrizPlacements.Add(placement);
            }
        }

        private Mesh RenderMeshFor(Hex hex)
        {
            if (!razgrizCutouts.Contains(hex)) return mesh;
            // Keep the ordinary hex collider for selection and movement. Only the terrain surface is recessed.
            return excavationMesh ??= HexGeometry.CreateMesh(excavation: true, separateWalls: StaticTerrainInstalled);
        }

        private void CreateRazgrizVisuals()
        {
            if (fixture != BattlefieldFixture.RazgrizShowcase) return;
            if (razgrizRoads.Count > 0)
            {
                LoadStreetMaterials();
                var roadShapes = new Dictionary<int, (RazgrizTerrainCatalog.Entry Entry, int Rotation)>();
                foreach (var entry in razgriz.assets)
                {
                    if (entry.role != "surface") continue;
                    int ports = RazgrizTerrainCatalog.RoadPorts(entry);
                    if (ports == 0) continue;
                    for (int rotation = 0; rotation < 6; rotation++)
                        roadShapes.TryAdd(StreetTiles.Rotate(ports, rotation), (entry, rotation));
                }
                foreach (var road in razgrizRoads)
                {
                    var hex = road.Key;
                    if (!roadShapes.TryGetValue(road.Value, out var shape))
                    {
                        CreateStreetRenderer($"Street {hex.ToOffset()}", hex, map[hex].SurfaceElevation, road.Value, deck: false);
                        continue;
                    }
                    var (x, z) = hex.ToPlane();
                    var origin = new Vector3((float)x, map[hex].SurfaceElevation * ElevationStep, (float)z);
                    var model = PlaceRazgrizModel(shape.Entry, origin, shape.Rotation, terrainRoot.transform);
                    ApplyRazgrizRoadPaint(model);
                }
            }

            foreach (var location in razgrizPlacements)
            {
                var entry = location.Asset;
                if (!razgriz.TryPlace(entry, location.Anchor, location.Facing, out var origin, out _)) continue;
                origin.y = map[location.Anchor].Elevation * ElevationStep;
                var intact = PlaceRazgrizModel(entry, origin, location.Facing, terrainRoot.transform);
                float stackHeight = 0;
                var top = entry;
                if (RazgrizTerrainCatalog.CanStack(entry, location.Upper))
                {
                    stackHeight = entry.stackStepUnits * razgriz.VerticalScale;
                    PlaceRazgrizModel(location.Upper, origin + Vector3.up * stackHeight, location.Facing, terrainRoot.transform)
                        .transform.SetParent(intact.transform, true);
                    top = location.Upper;
                }
                if (RazgrizTerrainCatalog.CanStack(top, location.Accessory))
                    PlaceRazgrizModel(location.Accessory, origin + Vector3.up * (stackHeight + top.actualHeightUnits * razgriz.VerticalScale),
                        location.Facing, terrainRoot.transform).transform.SetParent(intact.transform, true);

                if (location.Building != null)
                {
                    GameObject ruin = null;
                    var damaged = razgriz.DamagedVersion(entry.id);
                    if (damaged != null)
                    {
                        ruin = PlaceRazgrizModel(damaged, origin, location.Facing, terrainRoot.transform);
                        ruin.SetActive(false);
                    }
                    razgrizStructures.Add(new RazgrizStructureView { Building = location.Building, Intact = intact, Ruin = ruin });
                }
                else if (!entry.RequiresCutout)
                    razgrizCover.Add(location.Anchor, intact);
            }
            RefreshRazgrizVisuals();
        }

        private GameObject PlaceRazgrizModel(RazgrizTerrainCatalog.Entry entry, Vector3 origin, int facing, Transform parent)
        {
            var model = Instantiate(entry.prefab, parent);
            model.name = "Razgriz: " + entry.id;
            model.transform.SetLocalPositionAndRotation(origin, RazgrizTerrainCatalog.Rotation(facing));
            model.transform.localScale = new Vector3(razgriz.HorizontalScale, razgriz.VerticalScale, razgriz.HorizontalScale);
            foreach (var group in model.GetComponentsInChildren<LODGroup>()) group.RecalculateBounds();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            return model;
        }

        private void ApplyRazgrizRoadPaint(GameObject model)
        {
            var block = new MaterialPropertyBlock();
            block.SetVector("_CatalogHexOrigin", model.transform.position);
            block.SetFloat("_CatalogRoad", 1);
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var palette = renderer.sharedMaterials;
                var street = new Material[palette.Length];
                for (int i = 0; i < street.Length; i++) street[i] = streetMaterial;
                renderer.sharedMaterials = street;
                for (int i = 0; i < palette.Length; i++)
                {
                    block.SetColor("_CatalogColor", palette[i].GetColor("_BaseColor"));
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        private void RefreshRazgrizVisuals()
        {
            foreach (var feature in razgrizStructures)
            {
                bool collapsed = feature.Building.Collapsed;
                bool cutaway = false;
                if (!collapsed)
                    foreach (var piece in units.Visuals)
                        if (!piece.State.IsDestroyed && piece.State.Carrier == null &&
                            piece.State.BuildingPosition == BuildingPosition.Interior &&
                            map.BuildingAt(piece.State.Position) == feature.Building)
                        {
                            cutaway = true;
                            break;
                        }
                feature.Intact.SetActive(!collapsed && !cutaway);
                if (feature.Ruin != null) feature.Ruin.SetActive(collapsed);
                foreach (var hex in feature.Building.Footprint)
                    urbanVolumes[hex].enabled = cutaway;
            }
            foreach (var cover in razgrizCover)
            {
                bool occupied = false;
                foreach (var piece in units.Visuals)
                    if (!piece.State.IsDestroyed && !piece.State.Airborne &&
                        piece.State.Carrier == null && piece.State.Position.Equals(cover.Key))
                    {
                        occupied = true;
                        break;
                    }
                cover.Value.SetActive(!occupied);
            }
        }
    }
}
