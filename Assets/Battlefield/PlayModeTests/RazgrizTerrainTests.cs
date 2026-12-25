using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class RazgrizTerrainTests
    {
        [Test]
        public void SourcePitchAndOffsetsPreserveEveryFootprintInAllSixFacings()
        {
            var catalog = Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (catalog == null) Assert.Ignore("Restore the private catalog to validate all modeled footprints.");
            int roadMasks = 0;
            var combinations = new HashSet<int>();
            var anchor = Hex.FromOffset(12, 8);
            foreach (var entry in catalog.assets)
            {
                Assert.That(catalog.Find(entry.id), Is.SameAs(entry));
                var group = entry.prefab.GetComponent<LODGroup>();
                Assert.That(group.lodCount, Is.EqualTo(3), entry.id);
                var lods = group.GetLODs();
                Assert.That(lods.Select(lod => lod.screenRelativeTransitionHeight), Is.EqualTo(new[] { 0.22f, 0.08f, 0 }));
                Assert.That(lods.All(lod => lod.renderers.Length > 0), Is.True, entry.id);
                Assert.That(entry.prefab.GetComponentsInChildren<Collider>(true), Is.Empty, entry.id);
                var counts = lods.Select(lod => lod.renderers.Sum(renderer =>
                {
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    return Enumerable.Range(0, mesh.subMeshCount).Sum(index => (long)mesh.GetIndexCount(index));
                })).ToArray();
                Assert.That(counts[0], Is.GreaterThanOrEqualTo(counts[1]), entry.id);
                Assert.That(counts[1], Is.GreaterThanOrEqualTo(counts[2]), entry.id);
                if (entry.damaged && !string.IsNullOrEmpty(entry.variantOf))
                {
                    var original = catalog.Find(entry.variantOf);
                    Assert.That(original, Is.Not.Null, entry.id);
                    Assert.That(original.cellOffsets, Is.EqualTo(entry.cellOffsets), entry.id);
                }

                for (int facing = 0; facing < 6; facing++)
                {
                    Assert.That(catalog.TryPlace(entry, anchor, facing, out _, out var cells), Is.True, entry.id);
                    Assert.That(cells[0], Is.EqualTo(anchor));
                    Assert.That(cells.Distinct().Count(), Is.EqualTo(entry.hexCount));
                    if (entry.role == "surface") combinations.Add(StreetTiles.Rotate(RazgrizTerrainCatalog.RoadPorts(entry), facing));
                }
                if (entry.role == "surface") roadMasks++;
            }
            Assert.That(roadMasks, Is.EqualTo(13));
            Assert.That(combinations, Is.EquivalentTo(Enumerable.Range(1, 63)));
            var basePart = catalog.Find("residential_apartments__apartment_2_hex_ground_level");
            var extension = catalog.Find("urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1");
            Assert.That(RazgrizTerrainCatalog.CanStack(basePart, extension), Is.True);
            Assert.That(basePart.stackStepUnits * catalog.VerticalScale, Is.EqualTo(BattlefieldView.ElevationStep).Within(0.001f));
        }

        [Test]
        public void ExcavationChangesOnlyTheVisualInteriorOfTheSharedHex()
        {
            var original = HexGeometry.CreateMesh();
            var excavation = HexGeometry.CreateMesh(excavation: true);
            try
            {
                Assert.That(excavation.vertices[0].y, Is.LessThan(-0.13f));
                Assert.That(excavation.vertices.Skip(1).Take(6), Is.EqualTo(original.vertices.Skip(1).Take(6)));
                Assert.That(excavation.uv.Skip(1).Take(6), Is.EqualTo(original.uv.Skip(1).Take(6)));
                var indices = excavation.triangles;
                var points = excavation.vertices;
                int upwardFaces = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var normal = Vector3.Cross(points[indices[i + 1]] - a, points[indices[i + 2]] - a);
                    Assert.That(normal.y, Is.GreaterThanOrEqualTo(-0.00001f));
                    if (normal.y > 0.00001f) upwardFaces++;
                }
                Assert.That(upwardFaces, Is.EqualTo(30));
            }
            finally
            {
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(excavation);
            }
        }

        [UnityTest]
        public IEnumerator ShowcasePreservesLogicalTerrainAndUsesTransparentCatalogMaterials()
        {
            if (Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath) == null)
                Assert.Ignore("Restore the private catalog to exercise the live showcase.");
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            Click("Terrain Showcases");
            Click("Razgriz terrain showcase");
            yield return null;

            var roots = GameObject.Find("Terrain").transform;
            var pitCell = roots.Find("Hex 16,7");
            Assert.That(pitCell.GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("Excavation hex surface"));
            Assert.That(pitCell.GetComponent<MeshCollider>().sharedMesh.name, Is.EqualTo("Shared hex column"));
            var pit = roots.Find("Razgriz: heavy_industry__excavation_pit_l0");
            Assert.That(pit.GetComponent<LODGroup>().lodCount, Is.EqualTo(3));

            var glasshouse = roots.Find("Razgriz: industry_and_agriculture__greenhouse_original_l1");
            Assert.That(glasshouse.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep));
            Assert.That(glasshouse.GetComponentsInChildren<MeshRenderer>().SelectMany(renderer => renderer.sharedMaterials)
                .Any(material => material.GetColor("_BaseColor").a < 0.99f && material.renderQueue >= 3000 &&
                    material.GetFloat("_ZWrite") == 0), Is.True);
            var apartment = roots.Find("Razgriz: residential_apartments__apartment_2_hex_ground_level");
            var addition = apartment.Find("Razgriz: urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1");
            Assert.That(addition.position.y - apartment.position.y, Is.EqualTo(BattlefieldView.ElevationStep).Within(0.001f));
            Assert.That(roots.Cast<Transform>().Count(child => child.name.StartsWith("Razgriz: roads__")), Is.GreaterThan(12));
            Assert.That(Object.FindObjectsByType<UnitPiece>().Length, Is.EqualTo(4));

            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var map = (BattlefieldMap)typeof(BattlefieldView).GetField("map", privateInstance).GetValue(view);
            Assert.That(map[Hex.FromOffset(16, 7)].Elevation, Is.Zero);
            Assert.That(map[Hex.FromOffset(16, 7)].TerrainId, Is.EqualTo("rough"));
            var building = map.BuildingAt(Hex.FromOffset(9, 8));
            Assert.That(building.Footprint.Count, Is.EqualTo(2));
            Assert.That(building.Height, Is.EqualTo(2));
            Assert.That(map.BuildingAt(Hex.FromOffset(17, 12)).Footprint.Count, Is.EqualTo(5));

            var units = (BattlefieldUnits)typeof(BattlefieldView).GetField("units", privateInstance).GetValue(view);
            typeof(BattleTurn).GetMethod("DamageBuilding", privateInstance).Invoke(units.Turn,
                new object[] { building, building.Cf, "Razgriz appearance regression", null, false, true });
            Assert.That(building.Collapsed, Is.True);
            Assert.That(apartment.gameObject.activeSelf, Is.False);
            Assert.That(roots.Find("Razgriz: ruins_heavy_damage__apartment_2_hex_heavy_damage").gameObject.activeSelf, Is.True);
            Assert.That(map[Hex.FromOffset(9, 8)].TerrainId, Is.EqualTo("rubble"));
        }

        private static void Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            button.onClick.Invoke();
        }
    }
}
