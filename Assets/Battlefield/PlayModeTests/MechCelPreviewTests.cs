#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace AlphaStrike.Battlefield
{
    public sealed class MechCelPreviewTests
    {
        private static readonly int[][] Counts =
        {
            new[] { 40386, 20193, 8077 }, new[] { 23474, 11736, 4694 }, new[] { 21888, 10944, 4376 },
            new[] { 42234, 21116, 8446 }, new[] { 33650, 16824, 6730 }
        };

        [UnityTest]
        public IEnumerator PainterAndBattlefieldUseTheSameFrontForAuditedSculpts()
        {
            RequireLocalPilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            var entries = MechPaintCatalog.Load();
            string[] reversed = { "anh-1x4", "ANV-3M BN Edition", "bkp-prime-4-1", "bl6-knt2", "cda-1a4",
                "cts-6y-bn", "whm-iic1-4" };
            string[] forward = { "Locust", "Hunchback", "Timber Wolf", "Atlas", "King Crab" };
            Assert.That(Vector3.Dot(preview.PreviewCamera.transform.forward, Vector3.back), Is.GreaterThan(.8f));

            var mount = new GameObject("Orientation test mount").transform;
            mount.localRotation = Quaternion.Euler(0, 120, 0);
            try
            {
                foreach (var entry in entries)
                {
                    if (entry.spanMm > 0) continue;
                    bool backwards = reversed.Contains(entry.DisplayName);
                    float automatic = backwards ? 180f : 0f;
                    int? saved = DatabaseOverrides.SavedYaw(entry.assetId);
                    float expected = saved.HasValue ? saved.Value : automatic;
                    Assert.That(entry.AutomaticYaw, Is.EqualTo(automatic), entry.DisplayName);
                    Assert.That(entry.VisualYaw, Is.EqualTo(expected), entry.DisplayName);
                    if (!backwards && !forward.Contains(entry.DisplayName) && !saved.HasValue) continue;
                    var expectedFront = Quaternion.Euler(0, expected - automatic, 0) * Vector3.forward;
                    Vector3 rawFront = backwards ? Vector3.back : Vector3.forward;
                    preview.SelectAsset(entry.assetId);
                    var painterModel = preview.SelectedModel;
                    var pedestal = preview.transform.Find("Stationary alignment hex");
                    var modelBounds = MechGameplayVisuals.ModelBounds(painterModel);
                    float top = painterModel.transform.TransformPoint(modelBounds.max).y;
                    Assert.That((top - pedestal.position.y) * 1000f,
                        Is.EqualTo(MechGameplayVisuals.HeightMm(null, 0, entry.assetId)).Within(.001f), entry.DisplayName);
                    Assert.That(Vector3.Dot(painterModel.transform.TransformDirection(rawFront), expectedFront),
                        Is.EqualTo(1f).Within(.0001f), entry.DisplayName);
                    Assert.That(MechGameplayVisuals.TryAttach(null, entry.chassis, 3, mount, null, out var visual, assigned: entry.assetId),
                        Is.True, entry.DisplayName);
                    var tactical = mount.GetChild(mount.childCount - 1).GetComponent<LODGroup>();
                    try
                    {
                        Assert.That(Vector3.Dot(tactical.transform.TransformDirection(rawFront), mount.TransformDirection(expectedFront)),
                            Is.EqualTo(1f).Within(.0001f), entry.DisplayName);
                        Assert.That(tactical.transform.localPosition.x, Is.Zero);
                        Assert.That(tactical.transform.localPosition.z, Is.Zero);
                        Assert.That(visual.Bounds.min.y, Is.EqualTo(UnitPiece.BaseHeight).Within(.0001f));
                        var painterLevels = painterModel.GetLODs();
                        var tacticalLevels = tactical.GetLODs();
                        Assert.That(tacticalLevels.Length, Is.EqualTo(3));
                        for (int level = 0; level < 3; level++)
                            Assert.That(tacticalLevels[level].renderers[0].GetComponent<MeshFilter>().sharedMesh,
                                Is.SameAs(painterLevels[level].renderers[0].GetComponent<MeshFilter>().sharedMesh), entry.DisplayName);
                    }
                    finally
                    {
                        Object.Destroy(tactical.gameObject);
                        MechGameplayVisuals.Release(visual.Source);
                    }
                    yield return null;
                }
            }
            finally { Object.Destroy(mount.gameObject); }
        }

        [UnityTest]
        public IEnumerator PreviewPreservesLodsAndPaintImportContract()
        {
            RequireLocalPilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            Assert.That(preview.ModelCount, Is.GreaterThanOrEqualTo(MechCelPreview.Pilot.Count));
            var defaults = new Material(Resources.Load<Shader>(MechCelPreview.ShaderResource));
            try
            {
                Assert.That(defaults.GetFloat("_OutlineEnabled"), Is.Zero);
                Assert.That(defaults.GetFloat("_AOStrength"), Is.EqualTo(.30f));
            }
            finally
            {
                Object.Destroy(defaults);
            }

            for (int i = 0; i < MechCelPreview.Pilot.Count; i++)
            {
                string chassis = MechCelPreview.Pilot[i].Chassis;
                preview.SelectChassis(chassis);
                var group = preview.SelectedModel;
                Assert.That(preview.GetComponentsInChildren<LODGroup>(), Has.Length.EqualTo(1));
                var levels = group.GetLODs();
                Assert.That(levels, Has.Length.EqualTo(3));
                var material = levels[0].renderers[0].sharedMaterial;
                Assert.That(material.shader.name, Is.EqualTo("AlphaStrike/BattleMech Cel"));
                Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
                Assert.That(material.GetFloat("_AOStrength"), Is.EqualTo(.30f));
                for (int level = 0; level < levels.Length; level++)
                {
                    var renderer = levels[level].renderers[0];
                    Assert.That(renderer.name, Does.EndWith($"_LOD{level}"));
                    Assert.That(renderer.sharedMaterial, Is.SameAs(material));
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.GetIndexCount(0) / 3, Is.EqualTo(Counts[i][level]));
                    Assert.That(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), Is.True);
                    Assert.That(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2), Is.True);
                    Assert.That(mesh.bounds.min.y, Is.EqualTo(0).Within(.00001f));
                    var silhouette = levels[level].renderers[1];
                    Assert.That(silhouette.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
                    Assert.That(silhouette.sharedMaterial.shader, Is.SameAs(material.shader));
                    Assert.That(silhouette.forceRenderingOff, Is.True);
                }
                CheckTexture(material, "_AOMap", false, FilterMode.Bilinear);
                CheckTexture(material, "_PaintMap", true, FilterMode.Bilinear);
                CheckTexture(material, "_RegionIdMap", false, FilterMode.Point);
            }

            preview.SelectLod(2);
            preview.SetOutline(true);
            Assert.That(preview.SelectedLod, Is.EqualTo(2));
            Assert.That(preview.GetComponentsInChildren<MeshRenderer>().Count(m => m.name == "Outline" && !m.forceRenderingOff), Is.EqualTo(3));
            foreach (var material in Materials(preview)) material.SetFloat("_AOStrength", 1);
            preview.ResetPreview();
            Assert.That(preview.SelectedLod, Is.Zero);
            Assert.That(Materials(preview).All(m => m.GetFloat("_AOStrength") == .30f), Is.True);
            Assert.That(preview.GetComponentsInChildren<MeshRenderer>().Where(m => m.name == "Outline")
                .All(m => m.forceRenderingOff), Is.True);
        }

        [UnityTest]
        public IEnumerator RenderRespondsToOutlinePaintAmbientOcclusionThresholdsAndHeat()
        {
            RequireLocalPilot();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Rendering requires a graphics device.");
            yield return Open();
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            yield return null;
            preview.SelectLod(0);
            yield return null;
            preview.enabled = false;
            preview.PreviewCamera.rect = new Rect(0, 0, 1, 1);

            var camera = preview.PreviewCamera;
            camera.orthographicSize = .035f;
            var target = new RenderTexture(768, 432, 24);
            var reader = new Texture2D(768, 432, TextureFormat.RGBA32, false);
            var paint = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            paint.SetPixel(0, 0, new Color(.12f, .7f, .23f, 1));
            paint.Apply();
            var materials = Materials(preview);
            var block = new MaterialPropertyBlock();
            int originalQuality = QualitySettings.GetQualityLevel();
            try
            {
                var baseline = Capture();
                string screenshot = Environment.GetEnvironmentVariable("MECH_CEL_CAPTURE");
                if (!string.IsNullOrEmpty(screenshot)) System.IO.File.WriteAllBytes(screenshot, reader.EncodeToPNG());
                preview.SetOutline(true);
                var outline = Capture();
                Assert.That(Difference(baseline, outline), Is.GreaterThan(50), "Outline pixels");

                preview.SetOutline(false);
                foreach (var material in materials) material.SetFloat("_AOStrength", 0);
                var noAo = Capture();
                Assert.That(Difference(baseline, noAo), Is.GreaterThan(100), "AO pixels");

                foreach (var material in materials) material.SetFloat("_LightThreshold", .95f);
                var thresholds = Capture();
                Assert.That(Difference(noAo, thresholds), Is.GreaterThan(100), "Light threshold pixels");
                foreach (var material in materials) material.SetFloat("_ShadowThreshold", .52f);
                var shadowThreshold = Capture();
                Assert.That(Difference(thresholds, shadowThreshold), Is.GreaterThan(100), "Shadow threshold pixels");

                foreach (var material in materials) material.SetTexture("_PaintMap", paint);
                var painted = Capture();
                Assert.That(Difference(shadowThreshold, painted), Is.GreaterThan(100), "Runtime paint pixels");

                block.SetColor("_EmissionColor", new Color(.6f, .09f, 0));
                foreach (var renderer in preview.GetComponentsInChildren<MeshRenderer>())
                    renderer.SetPropertyBlock(block);
                var heated = Capture();
                Assert.That(Difference(painted, heated), Is.GreaterThan(100), "Existing heat property block pixels");

                preview.SelectLod(2);
                // Move every LOD through the normal culling frame before capture.
                yield return null;
                Assert.That(Difference(heated, Capture()), Is.GreaterThan(100), "LOD selection pixels");

                int mobileQuality = Array.IndexOf(QualitySettings.names, "Mobile");
                if (mobileQuality >= 0 && mobileQuality != originalQuality)
                {
                    QualitySettings.SetQualityLevel(mobileQuality, true);
                    yield return null;
                    var mobile = Capture();
                    preview.SetOutline(true);
                    Assert.That(Difference(mobile, Capture()), Is.GreaterThan(50), "Mobile URP forward outline pixels");
                    Assert.That(materials.All(m => !ShaderUtil.ShaderHasError(m.shader)), Is.True);
                }
            }
            finally
            {
                QualitySettings.SetQualityLevel(originalQuality, true);
                camera.targetTexture = null;
                Object.Destroy(paint);
                Object.Destroy(reader);
                Object.Destroy(target);
            }

            Color32[] Capture()
            {
                var previous = RenderTexture.active;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                reader.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                RenderTexture.active = previous;
                return reader.GetPixels32();
            }
        }

        [UnityTest]
        public IEnumerator MeasureSelectedChassisRendering()
        {
            RequireLocalPilot();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Rendering requires a graphics device.");
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            var camera = preview.PreviewCamera;
            var target = new RenderTexture(1280, 720, 24);
            camera.rect = new Rect(0, 0, 1, 1);
            camera.orthographicSize = .035f;
            camera.targetTexture = target;
            camera.enabled = false;
            preview.enabled = false;
            var stopwatch = new Stopwatch();
            try
            {
                foreach (var (level, outline) in new[] { (0, false), (0, true), (1, false), (2, false) })
                {
                    preview.SelectLod(level);
                    preview.SetOutline(outline);
                    yield return null;
                    for (int i = 0; i < 8; i++) RenderAndWait();
                    var frames = new double[32];
                    for (int i = 0; i < frames.Length; i++)
                    {
                        stopwatch.Restart();
                        RenderAndWait();
                        frames[i] = stopwatch.Elapsed.TotalMilliseconds;
                    }
                    Array.Sort(frames);
                    int visibleTriangles = Counts[0][level];
                    string timing = FormattableString.Invariant(
                        $"synchronized median {(frames[15] + frames[16]) * .5:F2} ms, P95 {frames[30]:F2} ms.");
                    Debug.Log($"MechCel performance 1280x720 {SystemInfo.graphicsDeviceName}, "
                              + $"LOD{level} outline={outline}, {visibleTriangles} source triangles: {timing}");
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(target);
            }

            void RenderAndWait()
            {
                camera.Render();
                var readback = AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1);
                readback.WaitForCompletion();
                Assert.That(readback.hasError, Is.False, "Camera GPU readback");
            }
        }

        private static AsyncOperation Open() => EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MechCelPreview.unity", new LoadSceneParameters(LoadSceneMode.Single));

        private static Material[] Materials(MechCelPreview preview) => preview.GetComponentsInChildren<LODGroup>()
            .Select(group => group.GetLODs()[0].renderers[0].sharedMaterial).ToArray();

        private static void RequireLocalPilot()
        {
            var (chassis, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{chassis}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
        }

        private static void CheckTexture(Material material, string property, bool srgb, FilterMode filter)
        {
            var texture = (Texture2D)material.GetTexture(property);
            Assert.That(texture, Is.Not.Null, property);
            Assert.That((texture.width, texture.height, texture.mipmapCount), Is.EqualTo((512, 512, 1)), property);
            Assert.That(texture.filterMode, Is.EqualTo(filter), property);
            Assert.That(texture.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), property);
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            Assert.That(importer.sRGBTexture, Is.EqualTo(srgb), property);
            Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), property);
            if (property == "_RegionIdMap")
                Assert.That(texture.format, Is.EqualTo(TextureFormat.R8).Or.EqualTo(TextureFormat.RGBA32));
        }

        private static int Difference(Color32[] a, Color32[] b)
        {
            int changed = 0;
            for (int i = 0; i < a.Length; i++)
                if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 12) changed++;
            return changed;
        }
    }
}
#endif
