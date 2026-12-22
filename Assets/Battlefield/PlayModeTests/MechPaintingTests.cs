#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MechPaintingTests
    {
        [TestCase(10f, .75f)]
        [TestCase(64f, 2f)]
        public void BrushCursorUsesFixedScreenPixelWidths(float radius, float scale)
        {
            using var helper = new VertexHelper();
            MechBrushCursor.Draw(helper, radius / scale, 1 / scale);
            Check(Color.black, 5, 5);
            Check(Color.white, 2, 3.5f);

            void Check(Color32 ink, float width, float crosshairLength)
            {
                var ring = new List<float>();
                bool crosshair = false;
                var vertex = new UIVertex();
                for (int i = 0; i < helper.currentVertCount; i++)
                {
                    helper.PopulateUIVertex(ref vertex, i);
                    if (!vertex.color.Equals(ink)) continue;
                    float x = Mathf.Abs(vertex.position.x) * scale;
                    float y = Mathf.Abs(vertex.position.y) * scale;
                    if (y < .001f && x > 6) ring.Add(x);
                    if (Mathf.Abs(x - crosshairLength) < .001f && Mathf.Abs(y - width / 2) < .001f)
                        crosshair = true;
                }
                Assert.That(ring.Min(), Is.EqualTo(radius - width / 2).Within(.001f));
                Assert.That(ring.Max(), Is.EqualTo(radius + width / 2).Within(.001f));
                Assert.That(crosshair, Is.True);
            }
        }

        [Test]
        public void AreaBrushIncludesPartialAndSubpixelFacesAndRejectsOccludedGeometry()
        {
            var points = new[]
            {
                new Vector3(20, 20, 1), new Vector3(20, 28, 1), new Vector3(44, 20, 1),
                new Vector3(24.2f, 24.4f, 2), new Vector3(24.2f, 24.8f, 2), new Vector3(24.6f, 24.4f, 2),
                new Vector3(23, 23, 2), new Vector3(23, 30, 2), new Vector3(32, 23, 2),
                new Vector3(26.1f, 25.3f, .6f), new Vector3(26.1f, 25.34f, .6f), new Vector3(26.15f, 25.3f, .6f),
                new Vector3(26.9f, 26.9f, .5f), new Vector3(26.9f, 27, .5f), new Vector3(27, 26.9f, .5f),
                new Vector3(36.1f, 25.1f, .5f), new Vector3(36.1f, 25.15f, .5f), new Vector3(36.2f, 25.1f, .5f)
            };
            var result = new List<int>();
            var brush = new MechSurfaceBrush(points, Enumerable.Range(0, points.Length).ToArray());
            brush.Index(points, new Rect(0, 0, 60, 60), .01f, 5);
            brush.Intersect(new Vector2(25, 25), new Vector2(25, 25), 2, result);
            Assert.That(result, Is.EquivalentTo(new[] { 0, 2, 3 }));
            brush.Intersect(new Vector2(25, 25), new Vector2(25, 25), .25f, result);
            Assert.That(result, Is.EquivalentTo(new[] { 0 }), "The back face is visible only outside this circle.");
            brush.Intersect(new Vector2(25, 25), new Vector2(42, 25), .3f, result);
            CollectionAssert.Contains(result, 5, "A tiny face between drag events must be hit.");
            CollectionAssert.DoesNotContain(result, 1);

            var crossing = new[]
            {
                new Vector3(0,0,1), new Vector3(0,10,1), new Vector3(10,0,1),
                new Vector3(0,0,.5f), new Vector3(0,10,.5f), new Vector3(10,0,1.5f)
            };
            brush = new MechSurfaceBrush(crossing, Enumerable.Range(0, crossing.Length).ToArray());
            brush.Index(crossing, new Rect(0, 0, 10, 10), .01f, 5);
            brush.Intersect(new Vector2(5, 2), new Vector2(5, 2), 1, result);
            Assert.That(result, Is.EquivalentTo(new[] { 0, 1 }));
            brush.Intersect(new Vector2(3, 2), new Vector2(3, 2), .5f, result);
            Assert.That(result, Is.EquivalentTo(new[] { 1 }));
        }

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
                Assert.That(document.Undo(), Is.True);
                var stroke = new Color32(0, 145, 255, 255);
                document.BeginStroke(stroke);
                document.PaintStroke(new[] { 0 });
                document.PaintStroke(new[] { 0, 1 });
                Assert.That(document.EndStroke(), Is.True);
                var painted = document.Texture.GetPixels32();
                Assert.That(surface.Texels(0).Concat(surface.Texels(1)).All(p => painted[p].Equals(stroke)), Is.True);
                Assert.That(document.Undo(), Is.True);
                Assert.That(document.CanUndo, Is.False);
                Assert.That(document.Texture.GetPixels32().All(c => c.a == 0), Is.True);
                Assert.That(document.Redo(), Is.True);
                Assert.That(document.Texture.GetPixels32(), Is.EqualTo(painted));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ThinUvSliverCoversEveryIntersectedCellWithoutPaintingItsNeighbor()
        {
            float size = MechPaintSurface.Size;
            var mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.up,
                    Vector3.forward, Vector3.forward + Vector3.right, Vector3.forward + Vector3.up },
                uv = new[]
                {
                    new Vector2(100.1f, 100.1f) / size, new Vector2(100.4f, 100.1f) / size, new Vector2(100.1f, 112.8f) / size,
                    new Vector2(102.1f, 100.1f) / size, new Vector2(102.4f, 100.1f) / size, new Vector2(102.1f, 112.8f) / size
                },
                triangles = new[] { 0, 1, 2, 5, 4, 3 }
            };
            try
            {
                var surface = new MechPaintSurface(mesh);
                var sliver = Enumerable.Range(100, 13).Select(y => y * (int)size + 100).ToArray();
                var neighbor = sliver.Select(pixel => pixel + 2).ToArray();
                Assert.That(surface.Texels(0), Is.EqualTo(sliver));
                Assert.That(surface.Texels(1), Is.EqualTo(neighbor));
                using var paint = new MechPaintDocument(surface);
                using var mask = new MechPaintDocument(surface, categorical: true);
                paint.Apply(new[] { 0 }, false, new Color32(37, 75, 150, 255));
                mask.Apply(new[] { 0 }, false, MechRegionDocument.Encode(5));
                var coverage = paint.Texture.GetPixels32();
                var ids = mask.Texture.GetPixels32();
                Assert.That(sliver.All(pixel => coverage[pixel].a == 255 && ids[pixel].r == 5), Is.True);
                Assert.That(neighbor.All(pixel => coverage[pixel].a == 0 && ids[pixel].r == 0), Is.True);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [UnityTest]
        public IEnumerator DatabaseAndRosterPainterModesShareTheSceneAndReturnToTheBattlefield()
        {
            var catalog = MechPaintCatalog.Load();
            if (catalog.Length == 0) Assert.Ignore("Local painting assets are unavailable.");
            Assert.That(catalog.All(entry => DatabaseOverrides.ValidAssetId(entry.assetId)), Is.True);
            yield return SceneManager.LoadSceneAsync("Battlefield");
            yield return null;
            var battlefield = Object.FindAnyObjectByType<BattlefieldView>();
            var scene = battlefield.gameObject.scene;
            MainMenuTestNavigation.Open();
            Find<Button>(battlefield.transform, "Editors").onClick.Invoke();
            Find<Button>(battlefield.transform, "Database Editor").onClick.Invoke();
            Find<Button>(battlefield.transform, "Unit Models").onClick.Invoke();
            yield return null;
            var list = battlefield.GetComponentsInChildren<Button>(true).First(button => button.name == "Database entries row 1");
            list.onClick.Invoke();
            Find<Button>(battlefield.transform, "Model Editor").onClick.Invoke();
            yield return new WaitUntil(() => !battlefield.gameObject.activeSelf);
            var editor = Object.FindAnyObjectByType<MechCelPreview>();
            Assert.That(Find<Button>(editor.transform, "Dev Regions").gameObject.activeInHierarchy, Is.True);
            Assert.That(Find<Button>(editor.transform, "Paint").gameObject.activeInHierarchy, Is.False);
            Assert.That(Find<Button>(editor.transform, "Save alignment").gameObject.activeInHierarchy, Is.True);
            var hex = Find<MeshRenderer>(editor.transform, "Stationary alignment hex");
            var indicator = Find<MeshRenderer>(editor.transform, "Stationary forward +Z");
            Assert.That(hex.sharedMaterials[1].shader, Is.SameAs(Resources.Load<Shader>("MiniatureBaseFace")));
            Assert.That(indicator.sharedMaterial.shader, Is.SameAs(Resources.Load<Shader>(MechCelPreview.ShaderResource)));
            editor.Painting.SetMode(MechPaintingPanel.Mode.Recolor);
            editor.Painting.ChooseRegion(1);
            Find<Button>(editor.transform, "Patterns").onClick.Invoke();
            yield return null;
            Assert.That(Find<Button>(editor.transform, "Save alignment").gameObject.activeInHierarchy, Is.False);
            Assert.That(hex.gameObject.activeInHierarchy, Is.True);
            editor.Painting.ClosePalette();
            yield return null;
            Assert.That(Find<Button>(editor.transform, "Save alignment").gameObject.activeInHierarchy, Is.True);
            Find<Button>(editor.transform, "Return to Database").onClick.Invoke();
            yield return new WaitUntil(() => battlefield.gameObject.activeSelf);
            Find<Button>(battlefield.transform, "Return from Database Editor").onClick.Invoke();
            battlefield.OpenPaintEditor(MechPaintingPanel.Access.Player, catalog[0].assetId, null, null, null, Team.Enemy);
            yield return new WaitUntil(() => !battlefield.gameObject.activeSelf);

            var painter = Object.FindAnyObjectByType<MechCelPreview>();
            var painterBase = Find<MeshRenderer>(painter.transform, "Stationary alignment hex");
            Assert.That((Color32)painterBase.sharedMaterials[1].GetColor("_Tint"), Is.EqualTo(new Color32(0x80, 0x2E, 0x35, 255)));
            Assert.That(painter.ModelCount, Is.EqualTo(catalog.Length));
            Assert.That(painter.GetComponentsInChildren<LODGroup>(), Has.Length.EqualTo(1));
            Assert.That(painter.Painting.SurfaceMode, Is.True);
            Assert.That(painter.Painting.HasUnsavedChanges, Is.False);
            var panel = painter.Painting;
            var document = panel.Document;
            panel.SelectEntire();
            panel.SetColor(new Color32(16, 32, 48, 255));
            panel.Apply();
            Assert.That(document.HasUnsavedChanges, Is.True);
            panel.SetMode(MechPaintingPanel.Mode.Recolor);
            panel.History(false);
            Assert.That(document.HasUnsavedChanges, Is.False, "History crosses Paint and Recolor.");
            panel.History(true);
            panel.SetMode(MechPaintingPanel.Mode.Paint);
            Assert.That(Find<Button>(painter.transform, "Dev Regions").gameObject.activeInHierarchy, Is.False);
            var back = Find<Button>(painter.transform, "Return to Army Builder");
            back.onClick.Invoke();
            var keep = Find<Button>(painter.transform, "Keep painting");
            Assert.That(keep.gameObject.activeInHierarchy, Is.True);
            keep.onClick.Invoke();
            Assert.That(keep.gameObject.activeInHierarchy, Is.False);
            Assert.That(panel.HasUnsavedChanges, Is.True);
            Assert.That(document.Undo(), Is.True);
            Assert.That(panel.HasUnsavedChanges, Is.False);
            Assert.That(document.Redo(), Is.True);
            back.onClick.Invoke();
            Find<Button>(painter.transform, "Discard and return").onClick.Invoke();
            yield return new WaitUntil(() => battlefield.gameObject.activeSelf);

            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
            Assert.That(painter == null, Is.True);
            Assert.That(Find<Button>(battlefield.transform, "Database Editor").gameObject.activeInHierarchy, Is.True);

            static T Find<T>(Transform root, string name) where T : Component =>
                root.GetComponentsInChildren<T>(true).Single(component => component.name == name);
        }

        [UnityTest]
        public IEnumerator CollectionBuildsAdjacencyAndEditsOnlyForSelectedChassis()
        {
            var entries = MechPaintCatalog.Load().Where(entry =>
                entry.modelPath.StartsWith(MechCelPreview.ResourceRoot + "/Collection/", StringComparison.Ordinal)).ToArray();
            if (entries.Length == 0) Assert.Ignore("Import prepared painting collection assets to run this check.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MechCelPreview.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            foreach (var entry in entries)
            {
                preview.SelectAsset(entry.assetId);
                preview.SetPainting(true);
                var panel = preview.Painting;
                var paint = panel.Document;
                Assert.That(paint, Is.Not.Null, entry.chassis);
                Assert.That(paint.Texture.width, Is.EqualTo(entry.Resolution), entry.chassis);
                var region = panel.Regions.Mask;
                Assert.That(region.Texture.width, Is.EqualTo(entry.Resolution), entry.chassis);
                int face = Enumerable.Range(0, paint.Surface.TriangleCount)
                    .First(i => paint.Surface.Texels(i).Any());
                var color = new Color32(49, 113, 179, 255);
                paint.Apply(new[] { face }, false, color);
                region.Apply(new[] { face }, false, MechRegionDocument.Encode(3));
                int pixel = paint.Surface.Texels(face).First();
                Assert.That(paint.Texture.GetPixels32()[pixel], Is.EqualTo(color), entry.chassis);
                Assert.That(region.Texture.GetPixels32()[pixel].r, Is.EqualTo(3), entry.chassis);
                var levels = preview.SelectedModel.GetLODs();
                Assert.That(levels, Has.Length.EqualTo(3), entry.chassis);
                foreach (var level in levels)
                {
                    var material = level.renderers[0].sharedMaterial;
                    Assert.That(material.GetTexture("_PaintMap"), Is.SameAs(paint.Texture), entry.chassis);
                    Assert.That(material.GetTexture("_RegionIdMap"), Is.SameAs(region.Texture), entry.chassis);
                }
                if (entry.Resolution > MechPaintSurface.Size)
                {
                    string root = Path.Combine(Path.GetTempPath(), "AlphaStrikeDense-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        var schemes = new MechPaintSchemes(root, entry.chassisId, entry.assetId, entry.Resolution);
                        var templates = new MechRegionTemplates(schemes.Folder, entry.chassisId, entry.assetId, entry.Resolution);
                        schemes.Save("Dense", paint);
                        templates.Save("Dense", region);
                        Assert.That(schemes.Load("Dense")[pixel], Is.EqualTo(color), entry.chassis);
                        Assert.That(templates.Load("Dense")[pixel], Is.EqualTo(MechRegionDocument.Encode(3)), entry.chassis);
                    }
                    finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
                }
                Assert.That(paint.Undo(), Is.True, entry.chassis);
                Assert.That(region.Undo(), Is.True, entry.chassis);
                yield return null;
                Assert.That(preview.GetComponentsInChildren<LODGroup>(true), Has.Length.EqualTo(1), entry.chassis);
            }
            Debug.Log($"Collection run validated paint and regions on {entries.Length} chassis.");
        }

        [UnityTest]
        public IEnumerator ChassisPickerAndColorControlsStayInSync()
        {
            var (first, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{first}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MechCelPreview.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            Find<Button>("Change BattleMech").onClick.Invoke();
            var results = Find<ScrollRect>("Chassis results");
            Assert.That(VisibleRows(), Is.Ordered.Using<string>(StringComparer.OrdinalIgnoreCase));
            Assert.That(VisibleRows(), Does.Contain("King Crab"));
            Find<TMP_InputField>("Search chassis").text = "crab";
            Assert.That(VisibleRows(), Does.Contain("King Crab"));
            Assert.That(VisibleRows().Length, Is.LessThan(preview.ModelCount));
            Find<Button>("King Crab").onClick.Invoke();
            Assert.That(preview.GetComponentsInChildren<LODGroup>().Single().name, Is.EqualTo("King Crab"));

            preview.SetPainting(true);
            preview.SelectLod(2);
            Assert.That(preview.SelectedLod, Is.Zero);
            var buttons = preview.GetComponentsInChildren<Button>();
            Assert.That(buttons.Select(button => button.name), Has.None.EqualTo("Cycle LOD"));
            Assert.That(buttons.Count(button => button.name.StartsWith("Palette ", StringComparison.Ordinal)), Is.EqualTo(128));
            var hex = Find<TMP_InputField>("Paint hex");
            var swatch = Find<Image>("Color preview");
            var red = Find<TMP_InputField>("Paint R");
            var green = Find<TMP_InputField>("Paint G");
            var blue = Find<TMP_InputField>("Paint B");
            Canvas.ForceUpdateCanvases();
            Assert.That(hex.textViewport.rect.height, Is.GreaterThan(hex.textComponent.fontSize));
            Assert.That(swatch.rectTransform.rect.height, Is.GreaterThan(20));

            Find<Button>("Palette 42").onClick.Invoke();
            var selected = MechPaintPalette.Presets[42];
            Assert.That(hex.text, Is.EqualTo("#" + ColorUtility.ToHtmlStringRGB(selected)));
            Assert.That((Color32)swatch.color, Is.EqualTo(selected));
            hex.text = "#0180FE";
            Assert.That((red.text, green.text, blue.text), Is.EqualTo(("1", "128", "254")));
            Assert.That((Color32)swatch.color, Is.EqualTo(new Color32(1, 128, 254, 255)));
            green.text = "64";
            Assert.That(hex.text, Is.EqualTo("#0140FE"));
            Assert.That((Color32)swatch.color, Is.EqualTo(new Color32(1, 64, 254, 255)));
            preview.Painting.SelectEntire();
            Find<Button>("Apply paint").onClick.Invoke();
            var paintedDocument = preview.Painting.Document;
            var painted = paintedDocument.Texture.GetPixels32();
            Find<Button>("Change BattleMech").onClick.Invoke();
            Find<Button>("Atlas").onClick.Invoke();
            Assert.That((Color32)Find<Button>("Recent 1").image.color, Is.EqualTo(new Color32(1, 64, 254, 255)));
            yield return null;
            Assert.That(preview.GetComponentsInChildren<LODGroup>(true), Has.Length.EqualTo(1));
            Assert.That(paintedDocument.Surface, Is.Null);
            Assert.That(paintedDocument.Texture, Is.Null);
            preview.SelectChassis("King Crab");
            Assert.That(preview.Painting.Document.Texture.GetPixels32(), Is.EqualTo(painted));
            Assert.That(preview.Painting.Document.Undo(), Is.True);
            Assert.That(preview.Painting.Document.Redo(), Is.True);

            T Find<T>(string name) where T : Component =>
                preview.GetComponentsInChildren<T>().Single(component => component.name == name);
            string[] VisibleRows() => results.content.GetComponentsInChildren<Button>().Select(button => button.name).ToArray();
        }

        [UnityTest]
        public IEnumerator PaletteViewsShareExactColorsAndPersistCustomSlots()
        {
            var (first, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{first}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
            const string key = MechPaintPalette.CustomColorsKey;
            bool hadSavedColors = PlayerPrefs.HasKey(key);
            string savedColors = PlayerPrefs.GetString(key);
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                PlayerPrefs.DeleteKey(key);
                yield return OpenPreview();
                yield return null;
                var preview = Object.FindAnyObjectByType<MechCelPreview>();
                preview.SetPainting(true);
                Assert.That(preview.Painting.SurfaceMode, Is.True);
                Assert.That(Find<Slider>(preview.transform, "Brush Size").value, Is.EqualTo(15));
                Assert.That(Find<Slider>(preview.transform, "Normal angle").value, Is.EqualTo(25));
                foreach (var name in new[] { "Normal angle", "Brush Size" })
                    VerifySliderBounds(Find<Slider>(preview.transform, name));

                var compact = preview.transform.Find("Preview controls/Controls panel/Painting controls");
                var expanded = preview.transform.Find("Preview controls/Expanded palette/Palette window");
                var compactHex = Find<TMP_InputField>(compact, "Paint hex");
                var expandedHex = Find<TMP_InputField>(expanded, "Paint hex");
                foreach (var view in new[] { compact, expanded })
                    Assert.That(view.GetComponentsInChildren<Button>(true)
                        .Count(button => button.name.StartsWith("Custom color ", StringComparison.Ordinal)), Is.EqualTo(32));

                var expand = Find<Button>(compact, "Expand Palette");
                Find<Button>(compact, "Palette 17").onClick.Invoke();
                Assert.That(compactHex.text, Is.EqualTo("#EDAA82"));
                expand.onClick.Invoke();
                Assert.That(preview.Painting.PaletteOpen, Is.True);
                Assert.That(Find<Button>(compact, "Triangle").IsInteractable(), Is.False);
                Assert.That(expandedHex.text, Is.EqualTo(compactHex.text));
                foreach (var (index, hex) in new[] { (80, "#808080"), (88, "#00FFFF"), (96, "#BFBFBF"),
                             (104, "#80FFFF"), (112, "#404040"), (120, "#008080") })
                {
                    Find<Button>(expanded, "Palette " + index).onClick.Invoke();
                    Assert.That(expandedHex.text, Is.EqualTo(hex));
                }
                var camera = preview.PreviewCamera;
                var rotation = camera.transform.rotation;
                float zoom = camera.orthographicSize;
                var point = camera.ViewportToScreenPoint(new Vector3(.5f, .5f, 0));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Right));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState
                {
                    position = (Vector2)point + new Vector2(30, 20), delta = new Vector2(30, 20), scroll = new Vector2(0, 120)
                }.WithButton(MouseButton.Right).WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
                yield return null;
                Assert.That(camera.transform.rotation, Is.EqualTo(rotation));
                Assert.That(camera.orthographicSize, Is.EqualTo(zoom));
                Assert.That(preview.Painting.Document.CanUndo, Is.False);
                Assert.That(preview.Painting.HighlightVisible, Is.False);

                Find<Button>(expanded, "Palette 79").onClick.Invoke();
                Assert.That(compactHex.text, Is.EqualTo("#500B25"));
                expandedHex.text = "#1256BC";
                Assert.That(compactHex.text, Is.EqualTo("#1256BC"));
                Assert.That(Find<TMP_InputField>(compact, "Paint R").text, Is.EqualTo("18"));
                Assert.That(Find<TMP_InputField>(expanded, "Paint B").text, Is.EqualTo("188"));
                var red = Find<TMP_InputField>(expanded, "Paint R");
                var green = Find<TMP_InputField>(expanded, "Paint G");
                red.text = "-5";
                red.onEndEdit.Invoke(red.text);
                Assert.That(red.text, Is.EqualTo("0"));
                Assert.That(compactHex.text, Is.EqualTo("#0056BC"));
                green.text = "999";
                green.onEndEdit.Invoke(green.text);
                Assert.That(green.text, Is.EqualTo("255"));
                Assert.That(compactHex.text, Is.EqualTo("#00FFBC"));
                green.text = "";
                green.onEndEdit.Invoke(green.text);
                Assert.That(green.text, Is.EqualTo("255"));
                red.text = "18";
                green.text = "69";
                Assert.That(expandedHex.text, Is.EqualTo("#1245BC"));
                Assert.That(Find<TMP_InputField>(compact, "Paint G").text, Is.EqualTo("69"));
                var customColor = new Color32(0x12, 0x45, 0xBC, 255);
                Assert.That((Color32)Find<Image>(compact, "Color preview").color, Is.EqualTo(customColor));
                VerifyRenderedPalette(expanded, Find<Canvas>(preview.transform, "Preview controls"));
                Find<Button>(expanded, "Save Color").onClick.Invoke();
                Assert.That((Color32)Find<Button>(compact, "Custom color 1").image.color, Is.EqualTo(customColor));
                Find<Button>(expanded, "Close palette").onClick.Invoke();
                VerifyRenderedPalette(compact, Find<Canvas>(preview.transform, "Preview controls"));

                compactHex.text = "#FFFFFF";
                Find<Button>(compact, "Custom color 1").onClick.Invoke();
                Assert.That(compactHex.text, Is.EqualTo("#1245BC"));
                compactHex.text = "#315479";
                RightClick(Find<Button>(compact, "Custom color 1"));
                Find<Button>(compact, "Replace custom color").onClick.Invoke();
                Assert.That((Color32)Find<Button>(expanded, "Custom color 1").image.color,
                    Is.EqualTo(new Color32(0x31, 0x54, 0x79, 255)));
                preview.SelectChassis("Atlas");
                Assert.That((Color32)Find<Button>(compact, "Custom color 1").image.color,
                    Is.EqualTo(new Color32(0x31, 0x54, 0x79, 255)));

                yield return OpenPreview();
                yield return null;
                preview = Object.FindAnyObjectByType<MechCelPreview>();
                preview.SetPainting(true);
                compact = preview.transform.Find("Preview controls/Controls panel/Painting controls");
                var slot = Find<Button>(compact, "Custom color 1");
                slot.onClick.Invoke();
                Assert.That(Find<TMP_InputField>(compact, "Paint hex").text, Is.EqualTo("#315479"));
                RightClick(slot);
                Find<Button>(compact, "Delete custom color").onClick.Invoke();
                Assert.That(PlayerPrefs.GetString(key).Split(',')[0], Is.Empty);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                if (hadSavedColors) PlayerPrefs.SetString(key, savedColors);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }

            static AsyncOperation OpenPreview() => EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/MechCelPreview.unity", new LoadSceneParameters(LoadSceneMode.Single));
            static T Find<T>(Transform root, string name) where T : Component =>
                root.GetComponentsInChildren<T>(true).Single(component => component.name == name);
            static void RightClick(Button button) => ExecuteEvents.Execute(button.gameObject,
                new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Right },
                ExecuteEvents.pointerClickHandler);
        }

        private static void VerifySliderBounds(Slider slider)
        {
            var bounds = (RectTransform)slider.transform;
            float start = slider.value;
            foreach (float value in new[] { slider.minValue, slider.maxValue })
            {
                slider.SetValueWithoutNotify(value);
                Canvas.ForceUpdateCanvases();
                Assert.That(slider.handleRect.rect.height, Is.EqualTo(MechPaintPalette.SliderHandleHeight));
                foreach (var graphic in new[] { slider.handleRect, slider.fillRect })
                {
                    var corners = new Vector3[4];
                    graphic.GetWorldCorners(corners);
                    foreach (var point in corners)
                    {
                        Vector2 local = bounds.InverseTransformPoint(point);
                        Assert.That(local.x, Is.InRange(bounds.rect.xMin - .01f, bounds.rect.xMax + .01f), slider.name);
                        Assert.That(local.y, Is.InRange(bounds.rect.yMin - .01f, bounds.rect.yMax + .01f), slider.name);
                    }
                }
            }
            slider.SetValueWithoutNotify(start);
        }

        private static void VerifyRenderedPalette(Transform view, Canvas canvas)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            using var target = new TemporaryPaletteTarget();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = target.Camera;
            try
            {
                Canvas.ForceUpdateCanvases();
                target.Camera.Render();
                RenderTexture.active = target.Render;
                target.Pixels.ReadPixels(new Rect(0, 0, target.Render.width, target.Render.height), 0, 0);
                var buttons = view.GetComponentsInChildren<Button>().Where(button =>
                    button.name.StartsWith("Palette ", StringComparison.Ordinal)).ToArray();
                for (int i = 0; i < buttons.Length; i++)
                {
                    var rect = (RectTransform)buttons[i].transform;
                    var pixel = RectTransformUtility.WorldToScreenPoint(target.Camera, rect.TransformPoint(rect.rect.center));
                    Color32 actual = target.Pixels.GetPixel((int)pixel.x, (int)pixel.y);
                    Color32 expected = MechPaintPalette.Presets[i];
                    Assert.That(actual.r, Is.EqualTo(expected.r).Within(2), buttons[i].name);
                    Assert.That(actual.g, Is.EqualTo(expected.g).Within(2), buttons[i].name);
                    Assert.That(actual.b, Is.EqualTo(expected.b).Within(2), buttons[i].name);
                }
            }
            finally
            {
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                Canvas.ForceUpdateCanvases();
            }
        }

        private sealed class TemporaryPaletteTarget : IDisposable
        {
            private readonly RenderTexture previous = RenderTexture.active;
            internal readonly RenderTexture Render = new(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            internal readonly Texture2D Pixels = new(1280, 720, TextureFormat.RGB24, false);
            internal readonly Camera Camera = new GameObject("Palette test camera").AddComponent<Camera>();

            internal TemporaryPaletteTarget()
            {
                Camera.enabled = false;
                Camera.targetTexture = Render;
            }

            public void Dispose()
            {
                RenderTexture.active = previous;
                Camera.targetTexture = null;
                Object.Destroy(Camera.gameObject);
                Object.Destroy(Render);
                Object.Destroy(Pixels);
            }
        }

        [UnityTest]
        public IEnumerator SurfaceBrushPreviewsAndPaintsOneStrokeOnEveryPilot()
        {
            var (first, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{first}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MechCelPreview.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            var camera = preview.PreviewCamera;
            for (int i = 0; i < MechCelPreview.Pilot.Count; i++)
            {
                preview.SelectChassis(MechCelPreview.Pilot[i].Chassis);
                preview.SetPainting(true);
                var panel = preview.Painting;
                preview.GetComponentsInChildren<Button>().Single(button => button.name == "Surface").onClick.Invoke();
                var size = preview.GetComponentsInChildren<Slider>().Single(slider => slider.name == "Brush Size");
                Assert.That(size.interactable, Is.True);
                size.value = 12;
                var aim = Vector2.zero;
                for (int y = 1; y <= 4 && panel.SelectionCount == 0; y++)
                    for (int x = 1; x <= 4 && panel.SelectionCount == 0; x++)
                    {
                        aim = camera.ViewportToScreenPoint(new Vector3(x / 5f, y / 5f, 0));
                        panel.UpdateBrush(camera, aim, true, false, false);
                    }
                Assert.That(panel.SelectionCount, Is.GreaterThan(0), MechCelPreview.Pilot[i].Chassis);
                Assert.That(panel.HighlightVisible, Is.True);
                Assert.That(panel.Document.Texture.GetPixels32().All(pixel => pixel.a == 0), Is.True);
                panel.UpdateBrush(camera, aim, true, true, true);
                panel.UpdateBrush(camera, aim + Vector2.right * 20, true, false, true);
                panel.UpdateBrush(camera, aim + Vector2.right * 25, true, false, false);
                Assert.That(panel.Document.Texture.GetPixels32().Any(pixel => pixel.a > 0), Is.True);
                Assert.That(panel.Document.Undo(), Is.True);
                Assert.That(panel.Document.CanUndo, Is.False);
                Assert.That(panel.Document.Texture.GetPixels32().All(pixel => pixel.a == 0), Is.True);
                preview.SetPainting(false);
                yield return null;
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
            Assert.That(preview.ModelCount, Is.GreaterThanOrEqualTo(MechCelPreview.Pilot.Count));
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
                    preview.SelectChassis(MechCelPreview.Pilot[i].Chassis);
                    preview.SetPainting(true);
                    preview.SelectLod(2);
                    Assert.That(preview.SelectedLod, Is.Zero, chassis);
                    var editor = preview.Painting;
                    Assert.That(editor.Active, Is.True, chassis);
                    var document = editor.Document;
                    Assert.That(document, Is.Not.Null, chassis);
                    var group = preview.SelectedModel;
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
                    preview.GetComponentsInChildren<Button>().Single(button => button.name == "Triangle").onClick.Invoke();
                    // Aim the real viewport rays inside the miniature's projected bounds.
                    // Fixed viewport fractions can fall between limbs on smaller classes.
                    var bounds = MechGameplayVisuals.ModelBounds(group);
                    Vector3 low = Vector3.one, high = Vector3.zero;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        var point = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                            (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                        var screenPoint = camera.WorldToViewportPoint(group.transform.TransformPoint(point));
                        low = Vector3.Min(low, screenPoint);
                        high = Vector3.Max(high, screenPoint);
                    }
                    for (int y = 1; y < 10 && editor.SelectionCount == 0; y++)
                        for (int x = 1; x < 10 && editor.SelectionCount == 0; x++)
                            editor.Pick(camera.ViewportPointToRay(new Vector3(
                                Mathf.Lerp(low.x, high.x, x / 10f), Mathf.Lerp(low.y, high.y, y / 10f))));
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
