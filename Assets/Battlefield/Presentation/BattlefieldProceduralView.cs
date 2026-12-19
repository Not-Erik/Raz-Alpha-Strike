using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private ProceduralBoard generatedBoard;
        private RazgrizTerrainCatalog proceduralCatalog;
        private readonly List<(BattlefieldBuilding Building, GameObject Intact, GameObject Ruin)> proceduralVolumes = new();

        private void ShowGeneratedShowcase(int index)
        {
            switch (index)
            {
                case 0:
                    ShowMissionFixture(MissionKind.Breakthrough, MapSize.Small,
                        new MapGenerationSettings(55211, MapBiome.Grassland, MapBiome.Forest, water: 66, roads: 70));
                    break;
                case 1:
                    ShowMissionFixture(MissionKind.ObjectiveRaid, MapSize.Standard,
                        new MapGenerationSettings(84192, MapBiome.Urban, MapBiome.Industrial, vegetation: 40, urban: 85, roads: 85));
                    break;
                case 2:
                    ShowMissionFixture(MissionKind.Recon, MapSize.Large,
                        new MapGenerationSettings(91757, MapBiome.Arctic, MapBiome.Mountain, elevation: 85, water: 80, roughness: 65));
                    break;
            }
        }

        private void CreateProceduralStructures()
        {
            proceduralVolumes.Clear();
            if (generatedBoard == null) return;
            proceduralCatalog ??= Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (proceduralCatalog == null) return;
            foreach (var spec in generatedBoard.Structures)
            {
                string id = spec.Style switch
                {
                    GeneratedBuildingStyle.Townhouse => "residential_townhouses__townhouse_1_hex",
                    GeneratedBuildingStyle.Apartments => "residential_apartments__apartment_2_hex_ground_level",
                    _ => "industry_and_agriculture__greenhouse_original_l1"
                };
                var entry = proceduralCatalog.Find(id);
                if (entry?.prefab == null) continue;
                var building = map.BuildingAt(spec.Cells[0]);
                for (int facing = 0; facing < 6; facing++)
                {
                    if (!proceduralCatalog.TryPlace(entry, spec.Cells[0], facing, out var origin, out var occupied) ||
                        occupied.Length != spec.Cells.Count || !occupied.All(spec.Cells.Contains)) continue;
                    origin.y = map[spec.Cells[0]].Elevation * ElevationStep;
                    var upper = spec.Style == GeneratedBuildingStyle.Apartments
                        ? proceduralCatalog.Find("urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1")
                        : null;
                    if (spec.Height > 1 && (upper?.prefab == null || !RazgrizTerrainCatalog.CanStack(entry, upper))) break;
                    var intact = Place(entry, origin, facing, terrainRoot.transform);
                    if (upper != null)
                    {
                        var stacked = Place(upper, origin + Vector3.up * entry.stackStepUnits * proceduralCatalog.VerticalScale,
                            facing, terrainRoot.transform);
                        stacked.transform.SetParent(intact.transform, true);
                    }
                    var damage = proceduralCatalog.DamagedVersion(entry.id);
                    GameObject ruin = null;
                    if (damage?.prefab != null && proceduralCatalog.TryPlace(damage, spec.Cells[0], facing, out var ruinOrigin, out var ruinCells) &&
                        ruinCells.Length == spec.Cells.Count && ruinCells.All(spec.Cells.Contains))
                    {
                        ruinOrigin.y = origin.y;
                        ruin = Place(damage, ruinOrigin, facing, terrainRoot.transform);
                        ruin.SetActive(false);
                    }
                    proceduralVolumes.Add((building, intact, ruin));
                    foreach (var hex in spec.Cells) urbanVolumes[hex].enabled = false;
                    break;
                }
            }

            GameObject Place(RazgrizTerrainCatalog.Entry entry, Vector3 origin, int facing, Transform parent)
            {
                var model = Instantiate(entry.prefab, parent);
                model.name = "Generated: " + entry.id;
                model.transform.SetLocalPositionAndRotation(origin, RazgrizTerrainCatalog.Rotation(facing));
                model.transform.localScale = new Vector3(proceduralCatalog.HorizontalScale, proceduralCatalog.VerticalScale,
                    proceduralCatalog.HorizontalScale);
                foreach (var lod in model.GetComponentsInChildren<LODGroup>()) lod.RecalculateBounds();
                foreach (var renderer in model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
                return model;
            }
        }

        private void RefreshProceduralStructures()
        {
            foreach (var (building, intact, ruin) in proceduralVolumes)
            {
                bool occupied = false;
                if (!building.Collapsed)
                    foreach (var piece in units.Visuals)
                        if (!piece.State.IsDestroyed && !piece.State.Withdrawn && piece.State.Carrier == null &&
                            piece.State.BuildingPosition == BuildingPosition.Interior && map.BuildingAt(piece.State.Position) == building)
                        { occupied = true; break; }
                intact.SetActive(!building.Collapsed && !occupied);
                if (ruin != null) ruin.SetActive(building.Collapsed);
                foreach (var cell in building.Footprint) urbanVolumes[cell].enabled = occupied;
            }
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Action<int> openGeneratedShowcase;
        internal void ConfigureGeneratedShowcases(Action<int> open) => openGeneratedShowcase = open;

        private void DrawGeneratedShowcases()
        {
            if (openGeneratedShowcase == null) return;
            AddScenario("Generated · River valley", () => openGeneratedShowcase(0));
            AddScenario("Generated · Industrial district", () => openGeneratedShowcase(1));
            AddScenario("Generated · Alpine frontier", () => openGeneratedShowcase(2));
        }
    }
}
