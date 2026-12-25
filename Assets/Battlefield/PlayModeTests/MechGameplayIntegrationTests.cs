#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MechGameplayIntegrationTests
    {
        [TestCase(1, 40.64f)]
        [TestCase(2, 43.18f)]
        [TestCase(3, 45.72f)]
        [TestCase(4, 50.80f)]
        public void ClassHeightIncludesFullBaseInBothPreviewUnits(int size, float expected)
        {
            const float meshHeight = .0624f;
            float target = MechGameplayVisuals.HeightMm(null, size);
            Assert.That(target, Is.EqualTo(expected));
            foreach (var (mm, baseHeight) in new[] { (MechGameplayVisuals.UnityPerMm, UnitPiece.BaseHeight), (.001f, .001875f) })
            {
                float scale = MechGameplayVisuals.ClassScale(meshHeight, target, mm, baseHeight);
                Assert.That((baseHeight + meshHeight * scale) / mm, Is.EqualTo(expected).Within(.0001f));
            }
        }

        [UnityTest]
        public IEnumerator ScaleShowcaseUsesBothSideColorsAndRetainsFacingAndPicking()
        {
            var root = new GameObject("Scale showcase fixture");
            var hex = HexGeometry.CreateMesh();
            var board = BattlefieldMap.CreateGroundFixture();
            var pieces = new BattlefieldUnits(hex, Shader.Find("Universal Render Pipeline/Lit"));
            var expectedHeights = new[] { 40.64f, 43.18f, 45.72f, 50.80f };
            try
            {
                pieces.Reset(root.transform, board, BattlefieldView.ElevationStep, 0, 0, 0, fixture: BattlefieldFixture.MechScaleShowcase);
                Assert.That(pieces.Visuals, Has.Count.EqualTo(8));
                for (int i = 0; i < pieces.Visuals.Count; i++)
                {
                    var piece = pieces.Visuals[i];
                    bool allied = i % 2 == 0;
                    Assert.That(piece.State.Team, Is.EqualTo(allied ? Team.Allied : Team.Enemy));
                    Assert.That(piece.State.Facing, Is.EqualTo(HexDirection.South));
                    Assert.That(piece.transform.Find("Front indicator"), Is.Null);
                    var renderer = piece.transform.Find("Team base").GetComponent<MeshRenderer>();
                    Assert.That((Color32)renderer.sharedMaterials[0].GetColor("_BaseColor"),
                        Is.EqualTo(allied ? new Color32(0x14, 0x28, 0x3D, 255) : new Color32(0x3D, 0x14, 0x18, 255)));
                    Assert.That(renderer.sharedMaterials[1].GetFloat("_Opacity"), Is.EqualTo(1));
                    Assert.That(piece.ModelBounds.min.y, Is.EqualTo(UnitPiece.BaseHeight).Within(.0001f));
                    // Only the solid shell defines the base height. The emissive halo extends beyond it.
                    var baseMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var baseVertices = baseMesh.vertices;
                    var shellHeights = baseMesh.GetTriangles(0)
                        .Select(vertex => renderer.transform.TransformPoint(baseVertices[vertex]).y).ToArray();
                    float baseBottom = shellHeights.Min();
                    float top = piece.transform.position.y + piece.ModelBounds.max.y;
                    if (piece.HasPreparedModel)
                    {
                        var lod0 = piece.GetComponentInChildren<LODGroup>().GetLODs()[0].renderers;
                        top = lod0.Max(modelRenderer => modelRenderer.bounds.max.y);
                        Assert.That(lod0.Min(modelRenderer => modelRenderer.bounds.min.y),
                            Is.EqualTo(shellHeights.Max()).Within(.0001f));
                    }
                    Assert.That((top - baseBottom) / MechGameplayVisuals.UnityPerMm,
                        Is.EqualTo(expectedHeights[i / 2]).Within(.001f));
                    Assert.That(piece.GetComponent<BoxCollider>().size.y,
                        Is.EqualTo(UnitPiece.PreviousBaseHeight + 2 * BattlefieldView.ElevationStep).Within(.0001f));
                }
                yield return null;
            }
            finally
            {
                Object.Destroy(root);
                Object.Destroy(hex);
            }
        }

        [Test]
        public void ReviewedCatalogResolvesConsistentlyAcrossViewsAndPreservesPaintedSculpts()
        {
            string path = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            if (!File.Exists(path) || Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/GameplayMappings") == null)
                Assert.Ignore("Requires the local catalog and reviewed miniature collection.");
            var database = LocalUnitDatabase.Load(path);
            var cards = database.Query(new UnitCatalogQuery());
            var assets = MechPaintCatalog.Load().ToDictionary(entry => entry.assetId);
            foreach (var card in cards)
            {
                string model = MechGameplayVisuals.CatalogAsset(card);
                if (card.UnitClass is "BattleMech" or "IndustrialMech" or "BattleArmor" or "CombatVehicle"
                    or "SupportVehicle" or "Vtol" or "ConventionalInfantry")
                    Assert.That(model, Is.Not.Null, card.Chassis);
                if (model != null)
                {
                    Assert.That(assets.ContainsKey(model), Is.True, card.Chassis);
                    Assert.That(assets[model].spanMm == 0, Is.EqualTo(card.UnitClass is "BattleMech" or "IndustrialMech"), card.Chassis);
                    if (card.UnitClass == "BattleArmor")
                        Assert.That(assets[model].chassisId, Is.EqualTo("vehicle-pack-jump-infantry"));
                    if (card.UnitClass == "Vtol")
                        Assert.That(assets[model].motive, Is.EqualTo("v"));
                }
                if (!database.GetEligibility(card.Id).CanDeploy) continue;
                Assert.That(database.TryCreateDefinition(card.Id, 4, out var unit, out var error), Is.True, error);
                Assert.That(MechGameplayVisuals.AssetIdFor(unit), Is.EqualTo(model), card.Chassis);
                var stock = CampaignCard.Stock(database, Guid.Empty, card.Id).Slot;
                Assert.That(MechGameplayVisuals.AssetIdFor(stock.Definition, stock.DisplayAsset), Is.EqualTo(model), card.Chassis);
            }

            CatalogUnit Card(string chassis, string variant) =>
                cards.Single(card => card.Chassis == chassis && card.Variant == variant);
            string Model(string chassis, string variant) => MechGameplayVisuals.CatalogAsset(Card(chassis, variant));

            string original = Model("Catapult", "CPLT-C1");
            string alternate = Model("Catapult", "CPLT-K2");
            Assert.That(original, Is.Not.Null);
            Assert.That(alternate, Is.Not.Null.And.Not.EqualTo(original));
            Assert.That(Model("Catapult", "CPLT-C4"), Is.EqualTo(original));
            Assert.That(Model("Locust", "LCT-1V"), Is.Not.EqualTo(Model("Locust", "LCT-1E")));
            Assert.That(Model("Hetzer Wheeled Assault Gun", "(LRM)"), Is.Not.Null);
            Assert.That(assets[Model("Hetzer Wheeled Assault Gun", "(AC10)")].motive, Is.EqualTo("w"));
            Assert.That(Model("Mackie", "MSK-6S"), Is.Not.Null);
            var fox = Card("Arctic Fox", "AF1");
            Assert.That(MechGameplayVisuals.MappingFor(fox.Id).exact, Is.False);
            Assert.That(MechGameplayVisuals.HeightMm(fox.Id, 1), Is.EqualTo(40.64f));
            Assert.That(cards.Where(c => c.Chassis == "Arctic Fox").Select(MechGameplayVisuals.CatalogAsset).Distinct().Count(), Is.EqualTo(1));
            var kodiak = cards.First(card => card.Chassis == "Kodiak II");
            Assert.That(MechGameplayVisuals.MappingFor(kodiak.Id).assetChassis, Is.EqualTo("Kodiak"));

            var draft = new ArmyDraft(database) { Historical = false };
            Assert.That(draft.TryAdd(Card("Catapult", "CPLT-K2").Id, out var slot), Is.Null);
            slot.PaintAsset = original;
            slot.PaintScheme = "Existing paint";
            var deployed = draft.Snapshot().Units.Single();
            Assert.That(MechGameplayVisuals.AssetIdFor(deployed), Is.EqualTo(original));
            Assert.That(deployed.VisualPaint, Is.EqualTo(slot.PaintScheme));
            slot.ModelAsset = alternate;
            deployed = draft.Snapshot().Units.Single();
            Assert.That(MechGameplayVisuals.AssetIdFor(deployed), Is.EqualTo(alternate));
            Assert.That(deployed.VisualPaint, Is.Null);
        }

        [Test]
        public void MissingVehicleAssignmentUsesAnImportedTrackedHullRatherThanAnAutomaticMech()
        {
            var models = MechPaintCatalog.Load();
            if (!models.Any(m => m.motive == "t")) Assert.Ignore("Requires the local vehicle collection.");
            var profile = new UnitProfile("fixture", UnitKind.CombatVehicle, false, 0, 4, 2, 1, "2", "2", "0", 0, 4, 2,
                motive: GroundMotive.Tracked);
            var definition = new UnitDefinition("visual-fixture", "Atlas", 12, profile).WithVisual("missing-fixture-model", null);
            var root = new GameObject("Vehicle preview fixture");
            try
            {
                var asset = MechGameplayVisuals.AssetIdFor(definition);
                Assert.That(models.Single(m => m.assetId == asset).motive, Is.EqualTo("t"));
                Assert.That(MechGameplayVisuals.TryAttach(definition, root.transform, null, out var visual), Is.True);
                Assert.That(root.GetComponentInChildren<LODGroup>().lodCount, Is.EqualTo(3));
                MechGameplayVisuals.Release(visual.Source);
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator ShowcasePreservesUnitsAndUsesPreparedLodsAndHeat()
        {
            string catalogPath = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            if (!File.Exists(catalogPath) || !File.Exists(Path.Combine(MechGameplayVisuals.PaintRoot, "GameplayMappings.json")))
                Assert.Ignore("Set ALPHASTRIKE_PHASE8_TEST_CATALOG and ALPHASTRIKE_TEST_MECH_MAPPINGS for this integration test.");
            var database = LocalUnitDatabase.Load(catalogPath);
            var lineup = BattlefieldView.BuildMechShowcase(database);
            Assert.That(lineup, Is.Not.Null);
            Assert.That(lineup, Has.Count.EqualTo(8));
            var distinct = new[] { "Light", "Medium", "Heavy", "Assault" };
            for (int i = 0; i < lineup.Count; i++)
            {
                var mapping = MechGameplayVisuals.MappingFor(lineup[i].Id);
                Assert.That(mapping.weightClass, Is.EqualTo(distinct[i / 2]));
                Assert.That(mapping.exact, Is.EqualTo(i % 2 == 0));
            }

            var root = new GameObject("Showcase fixture");
            var hex = HexGeometry.CreateMesh();
            var board = BattlefieldMap.CreateGroundFixture();
            var pieces = new BattlefieldUnits(hex, Shader.Find("Universal Render Pipeline/Lit"));
            try
            {
                pieces.Reset(root.transform, board, BattlefieldView.ElevationStep, 0, 0, 0, catalogLineup: lineup);
                Assert.That(pieces.Visuals, Has.Count.EqualTo(8));
                for (int i = 0; i < lineup.Count; i++)
                {
                    UnitPiece unit = pieces.Visuals[i];
                    Assert.That(unit.State.Definition, Is.SameAs(lineup[i]));
                    Assert.That(pieces.Roster.TryGet(unit.State.Position, out var occupant), Is.True);
                    Assert.That(occupant, Is.SameAs(unit.State));
                    Assert.That(unit.HasPreparedModel, Is.True, lineup[i].DisplayName);
                    Assert.That(unit.transform.Find("Front indicator"), Is.Null);
                    float height = unit.ModelBounds.max.y / MechGameplayVisuals.UnityPerMm;
                    Assert.That(height, Is.EqualTo(MechGameplayVisuals.HeightMm(lineup[i].Id, lineup[i].Profile.Size)).Within(.01f));
                    Assert.That(unit.ModelBounds.min.y, Is.EqualTo(UnitPiece.BaseHeight).Within(.0001f));
                    Assert.That(unit.GetComponent<BoxCollider>().size.y,
                        Is.EqualTo(UnitPiece.PreviousBaseHeight + 2 * BattlefieldView.ElevationStep).Within(.0001f));
                    Assert.That(unit.GetComponentsInChildren<Collider>(), Has.Length.EqualTo(1));
                    var group = unit.GetComponentInChildren<LODGroup>();
                    var levels = group.GetLODs();
                    Assert.That(levels.Select(level => level.screenRelativeTransitionHeight),
                        Is.EqualTo(new[] { .12f, .055f, .001f }));
                    var materials = levels.Select(level => level.renderers.Single().sharedMaterial).ToArray();
                    Assert.That(materials.All(material => material == materials[0]), Is.True);
                    Assert.That(materials[0].GetFloat("_AOStrength"), Is.EqualTo(.3f));
                    Assert.That(materials[0].GetFloat("_OutlineEnabled"), Is.Zero);
                }

                var heated = pieces.Visuals.First(unit => unit.State.TracksHeat).State.Definition;
                var warmRoster = new UnitRoster(BattlefieldMap.CreateGroundFixture());
                var snapshot = new UnitReadout(heated.Profile, heated.Profile.Armor, heated.Profile.Structure, HeatStage.Two);
                Assert.That(warmRoster.TryPlace(heated, Team.Allied, new Hex(5, 7), HexDirection.North,
                    out var warm, snapshot), Is.True);
                var sample = new GameObject("Heat test BattleMech").AddComponent<UnitPiece>();
                sample.transform.SetParent(root.transform, false);
                var body = Resources.Load<Material>("UnitBodyHeat");
                sample.Initialize(warm, null, hex, body, body);
                sample.HeatPlayback = PlaybackSpeed.Instant;
                sample.SetSelected(true);
                yield return null;
                var props = new MaterialPropertyBlock();
                foreach (var lod in sample.GetComponentInChildren<LODGroup>().GetLODs())
                {
                    lod.renderers[0].GetPropertyBlock(props);
                    Assert.That(props.GetColor("_EmissionColor").maxColorComponent, Is.GreaterThan(.1f));
                }
                sample.gameObject.SetActive(false);
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    Measure(pieces.Visuals, root.transform);
            }
            finally
            {
                pieces.Dispose();
                Object.Destroy(root);
                Object.Destroy(hex);
            }

        }

        [UnityTest]
        public IEnumerator SubstituteReadsPaintAndTemplateFromItsPreparedAsset()
        {
            string catalogPath = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            if (!File.Exists(catalogPath) || !File.Exists(Path.Combine(MechGameplayVisuals.PaintRoot, "GameplayMappings.json")))
                Assert.Ignore("Set ALPHASTRIKE_PHASE8_TEST_CATALOG and ALPHASTRIKE_TEST_MECH_MAPPINGS for this integration test.");
            var database = LocalUnitDatabase.Load(catalogPath);
            var lineup = BattlefieldView.BuildMechShowcase(database);
            Assert.That(lineup, Is.Not.Null);
            var mapping = MechGameplayVisuals.MappingFor(lineup[1].Id);
            Assert.That(mapping.exact, Is.False);
            string resolvedId = MechGameplayVisuals.AssetIdFor(lineup[1]);
            Assert.That(resolvedId, Is.Not.Null, "The substitute needs an installed visual.");
            var asset = MechPaintCatalog.Load().Single(entry => entry.assetId == resolvedId);
            string root = Path.Combine(Path.GetTempPath(), "Phase8Paint-" + Guid.NewGuid().ToString("N"));
            var mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.up },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up },
                triangles = new[] { 0, 1, 2 }
            };
            MechGameplayVisuals.VisualSet visual = null;
            MechGameplayVisuals.VisualSet unpainted = null;
            try
            {
                var surface = new MechPaintSurface(mesh, asset.Resolution);
                using var paint = new MechPaintDocument(surface);
                using var region = new MechPaintDocument(surface, categorical: true);
                var rgb = new Color32(9, 81, 141, 255);
                var colors = new Color32[MechRegionDocument.Definitions.Length];
                int tertiary = MechRegionDocument.TertiaryId;
                colors[tertiary] = rgb;
                paint.Apply(new[] { 0 }, false, rgb);
                region.Apply(new[] { 0 }, false, MechRegionDocument.Encode(tertiary));
                var schemes = new MechPaintSchemes(root, asset.chassisId, asset.assetId, asset.Resolution);
                string patternId = MechPatternLibrary.Collection + "/Sample.png";
                string patternFile = Path.Combine(root, "Patterns", patternId);
                Directory.CreateDirectory(Path.GetDirectoryName(patternFile));
                File.WriteAllBytes(patternFile, Texture2D.whiteTexture.EncodeToPNG());
                var patterns = new MechPattern[MechPattern.Count];
                patterns[2] = new MechPattern { id = patternId, scale = .75f, rotation = 20 };
                schemes.Save("Combined", paint, colors, patterns);
                var templates = new MechRegionTemplates(schemes.Folder, asset.chassisId, asset.assetId, asset.Resolution);
                templates.Save(MechRegionTemplates.DefaultName, region);
                unpainted = MechGameplayVisuals.LoadSet(asset, (asset.assetId, null), root);
                Assert.That(unpainted, Is.Not.Null);
                Assert.That(unpainted.Regions, Is.Null);
                Assert.That(unpainted.Palette, Is.Null);
                visual = MechGameplayVisuals.LoadSet(asset, (asset.assetId, "Combined"), root);
                Assert.That(visual, Is.Not.Null);
                Assert.That(visual.Material.GetTexture("_PaintMap"), Is.SameAs(visual.Paint));
                Assert.That(visual.Material.GetTexture("_RegionIdMap"), Is.SameAs(visual.Regions));
                Assert.That(visual.Material.GetTexture("_RegionPalette"), Is.SameAs(visual.Palette));
                Assert.That(visual.Regions.filterMode, Is.EqualTo(FilterMode.Point));
                Assert.That(visual.Regions.isDataSRGB, Is.False);
                Assert.That(visual.Palette.width, Is.GreaterThan(tertiary));
                Assert.That(visual.Patterns.Active, Is.True);
                Assert.That(visual.Material.GetVector("_PatternEnabled"), Is.EqualTo(new Vector4(0, 0, 1, 0)));
                Assert.That(visual.Paint.isDataSRGB, Is.True);
                Assert.That(visual.Material.GetFloat("_RegionView"), Is.Zero);
                Assert.That(lineup[1].Id, Is.Not.EqualTo(mapping.chassisId));
                yield return null;
            }
            finally
            {
                if (unpainted != null)
                {
                    unpainted.References = 1;
                    MechGameplayVisuals.Release(unpainted);
                }
                if (visual != null)
                {
                    visual.References = 1;
                    MechGameplayVisuals.Release(visual);
                }
                Object.Destroy(mesh);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void Measure(System.Collections.Generic.IReadOnlyList<UnitPiece> units, Transform parent)
        {
            var camera = new GameObject("Showcase performance camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 11;
            camera.transform.SetParent(parent, false);
            Vector3 center = units.Aggregate(Vector3.zero, (sum, piece) => sum + piece.transform.position) / units.Count;
            camera.transform.position = center + new Vector3(0, 16, -13);
            camera.transform.LookAt(center);
            var light = new GameObject("Showcase performance light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.SetParent(parent, false);
            light.transform.rotation = Quaternion.Euler(40, -30, 0);
            var target = new RenderTexture(1280, 720, 24);
            var pixel = new Texture2D(1, 1);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                var groups = units.Select(piece => piece.GetComponentInChildren<LODGroup>()).ToArray();
                for (int level = 0; level < 3; level++)
                {
                    foreach (var group in groups) group.ForceLOD(level);
                    for (int i = 0; i < 4; i++) Frame();
                    var stopwatch = new Stopwatch();
                    var times = new double[24];
                    for (int i = 0; i < times.Length; i++)
                    {
                        stopwatch.Restart();
                        Frame();
                        times[i] = stopwatch.Elapsed.TotalMilliseconds;
                    }
                    Array.Sort(times);
                    int triangles = groups.Sum(group => (int)group.GetLODs()[level].renderers[0]
                        .GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3);
                    Debug.Log(FormattableString.Invariant(
                        $"Phase8 render {SystemInfo.graphicsDeviceName} 1280x720 LOD{level}: {triangles} triangles, median {(times[11]+times[12])*.5:F2} ms, p95 {times[22]:F2} ms."));
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                Object.Destroy(target);
                Object.Destroy(pixel);
            }

            void Frame()
            {
                camera.Render();
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(640, 360, 1, 1), 0, 0, false);
            }
        }
    }
}
#endif
