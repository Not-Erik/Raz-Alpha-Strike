#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MechPaintingTests
    {
        [Test]
        public void SeamsJoinGeometricallyAndKeepSeparatePaintGutters()
        {
            var mesh = new Mesh
            {
                vertices = new[]
                {
                    Vector3.zero, Vector3.right, Vector3.up,
                    Vector3.up, Vector3.right, Vector3.one - Vector3.forward,
                    Vector3.one - Vector3.forward, Vector3.right, Vector3.right + Vector3.forward
                },
                uv = new[]
                {
                    new Vector2(.10f,.10f), new Vector2(.20f,.10f), new Vector2(.10f,.20f),
                    new Vector2(.70f,.70f), new Vector2(.80f,.70f), new Vector2(.70f,.80f),
                    new Vector2(.60f,.60f), new Vector2(.65f,.60f), new Vector2(.60f,.65f)
                },
                triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }
            };
            try
            {
                var surface = new MechPaintSurface(mesh);
                Assert.That(surface.Pick(new Vector3(.2f, .2f, 1), Vector3.back), Is.Zero);
                Assert.That(surface.Connected(0, 25), Is.EqualTo(new[] { 0, 1 }));
                Assert.That(surface.Connected(0, 90), Is.EqualTo(new[] { 0, 1, 2 }));
                Assert.That(surface.Owners[surface.Texels(0).First()], Is.Not.EqualTo(surface.Owners[surface.Texels(1).First()]));

                using var document = new MechPaintDocument(surface);
                Assert.That(document.Apply(new[] { 0 }, false, new Color32(210, 70, 25, 255)), Is.True);
                var pixels = document.Texture.GetPixels32();
                Assert.That(surface.Texels(1).All(p => pixels[p].a == 0), Is.True);
                int padded = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a == 0 || surface.Owners[i] >= 0) continue;
                    Assert.That(surface.Padding[i], Is.GreaterThanOrEqualTo(0));
                    Assert.That(surface.Owners[surface.Padding[i]], Is.EqualTo(surface.Owners[surface.Texels(0).First()]));
                    padded++;
                }
                Assert.That(padded, Is.GreaterThan(0));
                Assert.That(document.Undo(), Is.True);
                Assert.That(document.Texture.GetPixels32().All(c => c.a == 0), Is.True);
                Assert.That(document.Redo(), Is.True);
                Assert.That(document.Texture.GetPixels32(), Is.EqualTo(pixels));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [UnityTest]
        public IEnumerator FivePilotsPaintHighlightPreviewAndPersistIndependentSchemes()
        {
            var (first, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{first}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MechCelPreview.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            Assert.That(preview.ModelCount, Is.EqualTo(5));
            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikePaintTest-" + Guid.NewGuid().ToString("N"));
            var red = new Color32(220, 38, 40, 255);
            var blue = new Color32(30, 75, 220, 255);
            bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            var render = graphics ? new RenderTexture(256, 256, 24) : null;
            var capture = graphics ? new Texture2D(256, 256, TextureFormat.RGB24, false) : null;
            try
            {
                for (int i = 0; i < MechCelPreview.Pilot.Count; i++)
                {
                    string chassis = MechCelPreview.Pilot[i].Chassis;
                    preview.SelectFocus(i);
                    preview.SetPainting(true);
                    preview.SelectLod(2);
                    Assert.That(preview.SelectedLod, Is.Zero, chassis);
                    var editor = preview.Painting;
                    Assert.That(editor.Active, Is.True, chassis);
                    var document = editor.Document;
                    Assert.That(document, Is.Not.Null, chassis);
                    var group = preview.transform.Find(chassis).GetComponent<LODGroup>();
                    var levels = group.GetLODs();
                    var material = levels[0].renderers[0].sharedMaterial;
                    var ao = material.GetTexture("_AOMap");
                    float aoStrength = material.GetFloat("_AOStrength");
                    var camera = preview.PreviewCamera;
                    if (graphics && i == 0)
                    {
                        var blank = Capture(camera);
                        editor.SelectEntire();
                        Assert.That(PixelDifference(blank, Capture(camera)), Is.GreaterThan(100), "Selection overlay pixels");
                        editor.Pick(new Ray(Vector3.one * 100, Vector3.up));
                    }
                    for (int y = 1; y < 5 && editor.SelectionCount == 0; y++)
                        for (int x = 1; x < 5 && editor.SelectionCount == 0; x++)
                            editor.Pick(camera.ViewportPointToRay(new Vector3(x / 5f, y / 5f)));
                    Assert.That(editor.SelectionCount, Is.EqualTo(1), chassis);
                    Assert.That(editor.HighlightVisible, Is.True, chassis);
                    Assert.That(document.Texture.GetPixels32().All(pixel => pixel.a == 0), Is.True);
                    int seed = Enumerable.Range(0, document.Surface.TriangleCount)
                        .First(face => document.Surface.Texels(face).Any() && document.Surface.Connected(face, 25).Count > 1);
                    editor.SelectTriangle(seed, true, 25);
                    Assert.That(editor.SelectionCount, Is.GreaterThan(1), chassis);
                    var covered = new HashSet<int>(document.Surface.Connected(seed, 25).SelectMany(document.Surface.Texels));
                    editor.SetColor(red);
                    editor.Apply();
                    Assert.That(editor.HighlightVisible, Is.False);
                    var painted = document.Texture.GetPixels32();
                    Assert.That(painted.Any(pixel => pixel.Equals(red)), Is.True, chassis);
                    Assert.That(Enumerable.Range(0, painted.Length).All(pixel => painted[pixel].a == 0 ||
                        covered.Contains(pixel) || covered.Contains(document.Surface.Padding[pixel])), Is.True, chassis);
                    Assert.That(document.Undo(), Is.True);
                    Assert.That(document.Texture.GetPixels32().All(pixel => pixel.a == 0), Is.True);
                    Assert.That(document.Redo(), Is.True);

                    var asset = Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/{chassis}/PaintAssetId");
                    Assert.That(asset.text, Does.Match(@"painting-pilot/[a-z0-9-]+:[a-f0-9]{64}"));
                    string id = chassis.ToLowerInvariant().Replace(' ', '-');
                    var store = new MechPaintSchemes(root, id, asset.text.Trim());
                    store.Save("Red details", document);
                    var redExport = document.Texture.GetPixels32();
                    editor.SelectEntire();
                    Assert.That(editor.SelectionCount, Is.EqualTo(document.Surface.TriangleCount));
                    editor.SetColor(blue);
                    editor.Apply();
                    store.Save("Blue coat", document);
                    var blueExport = document.Texture.GetPixels32();
                    Assert.That(blueExport.Any(pixel => pixel.Equals(blue)), Is.True, chassis);
                    Assert.That(document.Replace(null), Is.True);
                    using var restored = new MechPaintDocument(document.Surface);
                    var reopened = new MechPaintSchemes(root, id, asset.text.Trim());
                    Assert.That(reopened.Names(), Is.EqualTo(new[] { "blue coat", "red details" }));
                    Assert.That(restored.Replace(reopened.Load("Red details")), Is.True);
                    Assert.That(restored.Texture.GetPixels32(), Is.EqualTo(redExport), chassis);
                    Assert.That(restored.Replace(reopened.Load("Blue coat")), Is.True);
                    Assert.That(restored.Texture.GetPixels32(), Is.EqualTo(blueExport), chassis);
                    Assert.That(document.Replace(reopened.Load("Blue coat")), Is.True);
                    Assert.Throws<InvalidDataException>(() => new MechPaintSchemes(root, id, "other-asset").Load("Blue coat"));

                    preview.SetPainting(false);
                    for (int lod = 0; lod < levels.Length; lod++)
                    {
                        preview.SelectLod(lod);
                        Assert.That(preview.SelectedLod, Is.EqualTo(lod));
                        var levelMaterial = levels[lod].renderers[0].sharedMaterial;
                        Assert.That(levelMaterial.GetTexture("_PaintMap"), Is.SameAs(document.Texture), chassis);
                        Assert.That(levelMaterial.GetTexture("_AOMap"), Is.SameAs(ao), chassis);
                        Assert.That(levelMaterial.GetFloat("_AOStrength"), Is.EqualTo(aoStrength));
                        if (graphics)
                        {
                            yield return null;
                            var paintedLod = Capture(camera);
                            levelMaterial.SetFloat("_PaintStrength", 0);
                            try
                            {
                                Assert.That(PixelDifference(paintedLod, Capture(camera)), Is.GreaterThan(100),
                                    $"{chassis} LOD{lod} paint pixels");
                            }
                            finally { levelMaterial.SetFloat("_PaintStrength", 1); }
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
                if (render != null) Object.Destroy(render);
                if (capture != null) Object.Destroy(capture);
            }

            Color32[] Capture(Camera camera)
            {
                var previous = RenderTexture.active;
                var previousRect = camera.rect;
                camera.targetTexture = render;
                camera.rect = new Rect(0, 0, 1, 1);
                camera.Render();
                RenderTexture.active = render;
                capture.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0, false);
                camera.targetTexture = null;
                camera.rect = previousRect;
                RenderTexture.active = previous;
                return capture.GetPixels32();
            }

            static int PixelDifference(Color32[] a, Color32[] b) => Enumerable.Range(0, a.Length).Count(i =>
                Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 30);
        }
    }
}
#endif
