#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class VehicleCollectionTests
    {
        [Test]
        public void VehicleScaleIsProportionalAndFitsTheHexAtEveryFacing()
        {
            var armored = new MechPaintCatalog.Entry { spanMm = 38 };
            var infantry = new MechPaintCatalog.Entry { spanMm = 17 };
            var span = new Vector3(.03f, .015f, .04f);
            float large = armored.FitVehicleScale(span);
            float small = infantry.FitVehicleScale(span);
            Assert.That(large * span.z, Is.EqualTo(38 * MechGameplayVisuals.UnityPerMm).Within(1e-4));
            Assert.That(small / large, Is.EqualTo(17f / 38).Within(1e-4));
            Assert.That(armored.FitVehicleScale(Vector3.one) * Mathf.Sqrt(2),
                Is.LessThanOrEqualTo(2 * StreetTiles.Apothem));
            armored.objectHexes = 7;
            armored.spanMm = 102;
            Assert.That(armored.FitVehicleScale(span) * span.z,
                Is.GreaterThan(2 * StreetTiles.Apothem));
        }

        [UnityTest]
        public IEnumerator ImportedModelsResolveFromCatalogAndAppearInPlayableShowcase()
        {
            var models = MechPaintCatalog.Load().Where(entry => entry.spanMm > 0).ToArray();
            if (models.Length == 0) Assert.Ignore("Private vehicle and infantry collection is not restored.");
            Assert.That(models, Has.Length.EqualTo(48));
            string catalogPath = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            if (string.IsNullOrWhiteSpace(catalogPath) || !File.Exists(catalogPath))
                Assert.Ignore("Local MekBay catalog was not supplied.");
            var database = LocalUnitDatabase.Load(catalogPath);
            var byAsset = models.ToDictionary(entry => entry.assetId, StringComparer.Ordinal);
            var mappings = new HashSet<string>(StringComparer.Ordinal);
            var existingLocks = database.Query(new UnitCatalogQuery { UnitClass = "SpheroidDropShip", ApplyCutoff = false });
            var union = existingLocks.First(card => card.Chassis == "Union");
            Assert.That(database.TryCreateDefinition(union.Id, 4, out _, out _, applyCutoff: false), Is.False);
            Assert.That(MechGameplayVisuals.AssetIdFor(union.Id, union.Chassis, union.Size ?? 1, null, false), Is.Not.Null);
            foreach (var card in database.Query(new UnitCatalogQuery { PlayableOnly = true, ApplyCutoff = false }))
            {
                if (card.UnitClass is not ("CombatVehicle" or "SupportVehicle" or "Vtol" or "ConventionalInfantry")) continue;
                string asset = MechGameplayVisuals.AssetIdFor(card.Id, card.Chassis, card.Size ?? 1, null, false);
                if (asset == null) continue;
                Assert.That(database.TryCreateDefinition(card.Id, 4, out var unit, out _, applyCutoff: false), Is.True);
                string movement = unit.Profile.Motive switch
                {
                    GroundMotive.Tracked => "t", GroundMotive.Wheeled => "w", GroundMotive.Hover => "h",
                    GroundMotive.Vtol => "v", GroundMotive.Foot => "f", GroundMotive.Motorized => "m", _ => ""
                };
                Assert.That(byAsset[asset].motive, Is.EqualTo(movement), card.Chassis);
                Assert.That(MechGameplayVisuals.AssetIdFor(unit), Is.EqualTo(asset));
                mappings.Add(movement);
            }
            Assert.That(mappings, Is.SupersetOf(new[] { "t", "w", "h", "v" }));
            var previewCard = database.Query(new UnitCatalogQuery { UnitClass = "Vtol", PlayableOnly = true, ApplyCutoff = false })
                .First(card => MechGameplayVisuals.AssetIdFor(card.Id, card.Chassis, card.Size ?? 1, null, false) != null);
            var previewRoot = new GameObject("Database model preview", typeof(RectTransform), typeof(RawImage), typeof(CatalogModelPreview));
            try
            {
                var preview = previewRoot.GetComponent<CatalogModelPreview>();
                preview.Initialize(previewRoot.GetComponent<RawImage>());
                Assert.That(preview.Show(previewCard, null), Is.True, "The database preview must instantiate the mapped prefab.");
            }
            finally { Object.Destroy(previewRoot); }
            var lineup = BattlefieldView.BuildVehicleShowcase(database);
            Assert.That(lineup.Count, Is.EqualTo(45));
            var doc = BattlefieldView.VehicleShowcaseMap();
            Assert.That(doc.features.Any(entry => entry.cells.Length == 7), Is.True);
            Assert.That(doc.features.Any(entry => entry.cells.Length == 3), Is.True);
            var board = doc.Create(null, new BattlefieldEnvironment(), out _);
            Assert.That(board.Buildings, Is.Empty, "Scenario props must not add gameplay obstacles.");
            var root = new GameObject("Vehicle showcase fixture");
            var hex = HexGeometry.CreateMesh();
            var units = new BattlefieldUnits(hex, Shader.Find("Universal Render Pipeline/Lit"));
            try
            {
                units.Reset(root.transform, board, BattlefieldView.ElevationStep, 0, 0, 0, catalogLineup: lineup);
                Assert.That(units.Visuals, Has.Count.EqualTo(45));
                foreach (var piece in units.Visuals)
                {
                    Assert.That(piece.HasPreparedModel, Is.True, piece.name);
                    Assert.That(piece.ModelBounds.min.y, Is.EqualTo(UnitPiece.BaseHeight).Within(.001f), piece.name);
                    Assert.That(piece.GetComponentsInChildren<LODGroup>().Single().lodCount, Is.EqualTo(3));
                    Assert.That(piece.ModelBounds.size.x, Is.LessThan(2 * StreetTiles.Apothem));
                    Assert.That(piece.ModelBounds.size.z, Is.LessThan(2 * StreetTiles.Apothem));
                    var levels = piece.GetComponentInChildren<LODGroup>().GetLODs();
                    var material = levels[0].renderers[0].sharedMaterial;
                    foreach (var level in levels)
                    {
                        var renderer = level.renderers.Single();
                        Assert.That(renderer.sharedMaterial, Is.SameAs(material));
                        Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(
                            UnityEngine.Rendering.VertexAttribute.TexCoord0), Is.True);
                    }
                }
            }
            finally
            {
                units.Dispose();
                Object.Destroy(root);
                Object.Destroy(hex);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator VehiclePaintUsesOneAtlasAndMaterialAcrossAllLods()
        {
            var entry = MechPaintCatalog.Load().FirstOrDefault(model => model.chassisId == "vehicle-pack-warrior");
            if (entry == null) Assert.Ignore("Private Warrior model is not restored.");
            var root = Path.Combine(Path.GetTempPath(), "AlphaStrike-VehiclePaint-" + Guid.NewGuid().ToString("N"));
            var prefab = Resources.Load<GameObject>(entry.modelPath);
            var lods = prefab.GetComponent<LODGroup>().GetLODs();
            var mesh = lods[0].renderers[0].GetComponent<MeshFilter>().sharedMesh;
            var surface = new MechPaintSurface(mesh, entry.Resolution);
            MechGameplayVisuals.VisualSet visual = null;
            try
            {
                using var paint = new MechPaintDocument(surface);
                int face = surface.Owners.First(owner => owner >= 0);
                paint.Apply(new[] { face }, false, new Color32(209, 84, 37, 255));
                var schemes = new MechPaintSchemes(root, entry.chassisId, entry.assetId, entry.Resolution);
                schemes.Save("Verification", paint, new Color32[MechRegionDocument.Definitions.Length]);
                visual = MechGameplayVisuals.LoadSet(entry, (entry.assetId, "Verification"), root);
                Assert.That(visual.Paint, Is.Not.Null);
                Assert.That(visual.Material.GetTexture("_PaintMap"), Is.SameAs(visual.Paint));
                Assert.That(visual.Material.GetTexture("_AOMap"), Is.Not.Null);
                Assert.That(entry.AutomaticYaw, Is.EqualTo(180));
                for (int i = 0; i < lods.Length; i++)
                {
                    var uv = lods[i].renderers[0].GetComponent<MeshFilter>().sharedMesh.uv;
                    Assert.That(uv.Any(point => point != Vector2.zero), Is.True);
                    Assert.That(uv.All(point => point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1), Is.True);
                }
            }
            finally
            {
                MechGameplayVisuals.Release(visual);
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
            yield return null;
        }
    }
}
#endif
