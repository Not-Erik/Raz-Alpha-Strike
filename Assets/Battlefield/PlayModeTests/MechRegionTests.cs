#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MechRegionTests
    {
        private const int Tertiary = MechRegionDocument.TertiaryId;

        [UnityTest, Explicit("Writes comparison renders using the local camouflage library.")]
        public IEnumerator CapturePatternQualityAt1080p()
        {
            RequirePilot();
            string patterns = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_PATTERNS");
            if (!Directory.Exists(patterns))
                Assert.Ignore("Set ALPHASTRIKE_TEST_PATTERNS to a local pattern library for this capture.");
            foreach (string file in Directory.EnumerateFiles(patterns, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(MechPatternLibrary.Root, Path.GetRelativePath(patterns, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(file, copy, overwrite: true);
            }
            MechPatternLibrary.Local.RefreshIndex();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            preview.SelectChassis("Atlas");
            preview.SetPainting(true);
            var panel = preview.Painting;
            panel.SetMode(MechPaintingPanel.Mode.Recolor);
            panel.ChooseRegion(1);
            var regions = panel.Regions;
            var mask = regions.Mask.Texture;
            var ids = Enumerable.Repeat(MechRegionDocument.Encode(1), mask.width * mask.height).ToArray();
            mask.SetPixels32(ids);
            mask.Apply(false);
            regions.SetColor(1, default);
            using var capture = new Capture(preview.PreviewCamera, 1920, 1080);
            if (!capture.Available) Assert.Ignore("Render comparison requires a graphics device.");
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Reports",
                "MiniaturePattern1080-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
            Directory.CreateDirectory(directory);
            var examples = new[]
            {
                ("Camouflage", "Standard Camouflage/Akira/Akira Desert.jpg"),
                ("Geometric", "Standard Camouflage/Checker/Checker Board Blue.jpg"),
                ("Faction", "Draconis Combine/Alshain Avengers/11th Alshain Avengers.jpg")
            };
            foreach (var (name, path) in examples)
            {
                string id = MechPatternLibrary.Collection + "/" + path;
                Assert.That(MechPatternLibrary.Local.Entries, Does.Contain(id));
                regions.SetPattern(0, new MechPattern { id = id, scale = .46f, rotation = 17, x = .1f });
                yield return null;
                capture.Save(Path.Combine(directory, name + ".png"));
            }
            string atlasId = MechPaintCatalog.Load().First(entry => entry.chassisId == "atlas").assetId;
            preview.EnterFromGame(() => { }, MechPaintingPanel.Access.Player, atlasId);
            panel.SetMode(MechPaintingPanel.Mode.Recolor);
            var canvas = preview.GetComponentInChildren<Canvas>();
            var cameraMode = canvas.renderMode;
            int originalMask = preview.PreviewCamera.cullingMask;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = preview.PreviewCamera;
            canvas.planeDistance = .2f;
            preview.PreviewCamera.cullingMask |= 1 << canvas.gameObject.layer;
            try
            {
                preview.GetComponentsInChildren<Button>(true).Single(button => button.name == "Patterns").onClick.Invoke();
                yield return null;
                capture.Save(Path.Combine(directory, "PatternGrid.png"));
                var swatch = preview.GetComponentsInChildren<HudHint>().First(hint => hint.name == "Pattern swatch 24");
                swatch.OnPointerEnter(null);
                yield return null;
                capture.Save(Path.Combine(directory, "PatternTooltip.png"));
                swatch.OnPointerExit(null);
                var search = preview.GetComponentsInChildren<TMP_InputField>(true).Single(field => field.name == "Search patterns");
                search.text = "Checker";
                yield return null;
                capture.Save(Path.Combine(directory, "Picker.png"));
                panel.ClosePalette();
                capture.Save(Path.Combine(directory, "Recolor.png"));
            }
            finally
            {
                canvas.renderMode = cameraMode;
                preview.PreviewCamera.cullingMask = originalMask;
            }
            Debug.Log("Pattern comparison renders: " + directory);
        }

        [UnityTest]
        public IEnumerator PatternsLinkAnyArmorPairAndRoundTripWithIndependentColors()
        {
            RequirePilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            preview.SetPainting(true);
            var panel = preview.Painting;
            panel.SetMode(MechPaintingPanel.Mode.Recolor);
            var regions = panel.Regions;
            var primary = new Color32(211, 70, 62, 255);
            var tertiary = new Color32(43, 150, 189, 255);
            regions.SetColor(1, primary);
            regions.SetColor(Tertiary, tertiary);
            var first = new MechPattern { id = MechPatternLibrary.Collection + "/Test.png", scale = .8f, rotation = 20, x = .2f, y = -.1f };
            Assert.That(regions.SetPattern(0, first), Is.True);
            Assert.That(regions.TogglePatternLink(0, 2), Is.True);
            Assert.That(regions.Patterns[2], Is.EqualTo(regions.Patterns[0]));
            Assert.That(regions.Patterns[1].linked, Is.False);
            Assert.That(regions.TogglePatternLink(2, 1), Is.True);
            Assert.That(regions.Patterns.All(setting => setting.Equals(regions.Patterns[0])), Is.True);
            first.rotation = -35;
            Assert.That(regions.SetPattern(1, first), Is.True);
            Assert.That(regions.Patterns.All(setting => setting.rotation == -35), Is.True);
            Assert.That(regions.TogglePatternLink(0, 2), Is.True);
            first.y = .4f;
            regions.SetPattern(2, first);
            Assert.That(regions.Patterns[0].y, Is.EqualTo(-.1f));
            Assert.That(regions.UndoColor(), Is.True);
            Assert.That(regions.Patterns[2].y, Is.EqualTo(-.1f));
            Assert.That(regions.RedoColor(), Is.True);
            Assert.That(regions.Patterns[2].y, Is.EqualTo(.4f));
            Assert.That(regions.Colors[1], Is.EqualTo(primary));
            Assert.That(regions.Colors[Tertiary], Is.EqualTo(tertiary));

            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikePatternScheme-" + Guid.NewGuid().ToString("N"));
            try
            {
                var schemes = new MechPaintSchemes(root, "pilot", "painting-fixture", panel.Document.Texture.width);
                schemes.Save("Linked Camo", panel.Document, regions.Colors, regions.Patterns);
                var paint = schemes.Load("Linked Camo", out var colors, out var patterns);
                Assert.That(paint, Is.EqualTo(panel.Document.Texture.GetPixels32()));
                Assert.That(colors, Is.EqualTo(regions.Colors));
                Assert.That(patterns, Is.EqualTo(regions.Patterns));
                Assert.That(regions.HasUnsavedColors, Is.True);
                regions.MarkColorsSaved();
                Assert.That(regions.HasUnsavedColors, Is.False);
                schemes.Save("Legacy", panel.Document, colors);
                schemes.Load("Legacy", out _, out var legacy);
                Assert.That(legacy, Is.Null);
                var invalid = (MechPattern[])patterns.Clone();
                invalid[2].id = MechPatternLibrary.Collection + "/../Outside.png";
                Assert.Throws<InvalidDataException>(() => schemes.Save("Invalid", panel.Document, colors, invalid));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

            var button = preview.GetComponentsInChildren<Button>(true).Single(item => item.name == "Patterns");
            panel.ChooseRegion(3);
            Assert.That(button.gameObject.activeInHierarchy, Is.False);
            panel.ChooseRegion(2);
            Assert.That(button.gameObject.activeInHierarchy, Is.True);
            button.onClick.Invoke();
            Assert.That(panel.PaletteOpen, Is.True);
            var picker = preview.GetComponentsInChildren<RectTransform>(true).Single(item => item.name == "Armor pattern picker");
            var recolor = (RectTransform)picker.parent.Find("Paint and Recolor panel");
            Canvas.ForceUpdateCanvases();
            var pickerCorners = new Vector3[4];
            var recolorCorners = new Vector3[4];
            picker.GetWorldCorners(pickerCorners);
            if (MechPatternLibrary.Local.Entries.Count > 30)
            {
                var swatches = picker.GetComponentsInChildren<Button>().Where(item => item.name.StartsWith("Pattern swatch ")).ToArray();
                Assert.That(swatches.Length, Is.EqualTo(30));
                Assert.That(swatches.Take(5).Select(item => ((RectTransform)item.transform).anchoredPosition.x).Distinct().Count(), Is.EqualTo(5));
                Assert.That(swatches[0].GetComponent<HudHint>().Explanation, Is.Not.Empty);
                picker.GetComponentsInChildren<Button>().Single(item => item.name == "Next pattern page").onClick.Invoke();
                Assert.That(swatches[0].GetComponent<HudHint>().Explanation, Is.EqualTo(MechPatternLibrary.Name(MechPatternLibrary.Local.Entries.ElementAt(30))));
            }
            recolor.GetWorldCorners(recolorCorners);
            Assert.That(pickerCorners, Is.EqualTo(recolorCorners));
            Assert.That(recolor.gameObject.activeInHierarchy, Is.False);
            Assert.That(preview.GetComponentsInChildren<TMP_InputField>(true)
                .Single(field => field.name == "Pattern Scale").text, Is.EqualTo("0.8"));
            panel.ClosePalette();
            Assert.That(panel.PaletteOpen, Is.False);
            Assert.That(recolor.gameObject.activeInHierarchy, Is.True);
            Assert.That(button.gameObject.activeInHierarchy, Is.True);
            Assert.That(regions.Patterns[1].rotation, Is.EqualTo(-35));
        }

        [Test]
        public void QualityTilesAndThumbnailsHaveSeparateBoundedLifetimes()
        {
            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikePatternCache-" + Guid.NewGuid().ToString("N"));
            string id = MechPatternLibrary.Collection + "/Colors.png";
            var library = new MechPatternLibrary(root);
            var constrained = new MechPatternLibrary(root, detailBudget: 0);
            try
            {
                Write(id, 16);
                Write("Derived/SharpV1/Model/" + id + ".png", 512);
                Write("Derived/SharpV1/Preview/" + id + ".png", 144);
                Assert.That(library.Entries, Is.EqualTo(new[] { id }));
                var model = library.Acquire(id);
                var second = library.Acquire(id);
                var thumb = library.Acquire(id, preview: true);
                Assert.That(model.width, Is.EqualTo(512));
                Assert.That(second, Is.SameAs(model));
                Assert.That(thumb.width, Is.EqualTo(144));
                Assert.That(constrained.Acquire(id).width, Is.EqualTo(16));
                Assert.That(constrained.DetailBytes, Is.Zero);
                library.Release(id, preview: true);
                library.Release(id);
                Assert.That(library.DetailBytes, Is.GreaterThan(0));
                library.Release(id);
                Assert.That(library.DetailBytes, Is.Zero);
            }
            finally
            {
                library.Release(id, preview: true);
                library.Release(id);
                library.Release(id);
                constrained.Release(id);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }

            void Write(string relative, int width)
            {
                string path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var texture = new Texture2D(width, width / 2, TextureFormat.RGB24, false);
                try
                {
                    texture.SetPixels32(Enumerable.Repeat((Color32)Color.red, width * (width / 2)).ToArray());
                    texture.Apply(false);
                    File.WriteAllBytes(path, texture.EncodeToPNG());
                }
                finally { Object.Destroy(texture); }
            }
        }

        [UnityTest]
        public IEnumerator LinkedPatternsHaveOneRenderedPhaseAtEveryLod()
        {
            RequirePilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            preview.SetPainting(true);
            var regions = preview.Painting.Regions;
            var material = preview.SelectedModel.GetLODs()[0].renderers[0].sharedMaterial;
            var mask = regions.Mask.Texture;
            var tint = new Color32(199, 181, 153, 255);
            regions.SetColor(1, tint);
            regions.SetColor(2, tint);
            regions.SetColor(Tertiary, tint);
            var allPrimary = Enumerable.Repeat(MechRegionDocument.Encode(1), mask.width * mask.height).ToArray();
            var mixed = allPrimary.Select((_, index) => MechRegionDocument.Encode(
                ((index % mask.width) * 3 / mask.width) switch { 0 => 1, 1 => 2, _ => Tertiary })).ToArray();
            using var render = new Capture(preview.PreviewCamera);
            if (!render.Available) Assert.Ignore("Render comparison requires a graphics device.");
            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikePatternRender-" + Guid.NewGuid().ToString("N"));
            string id = MechPatternLibrary.Collection + "/Stripes.png";
            var texture = new Texture2D(32, 32, TextureFormat.RGB24, false);
            using var binding = new MechPatternBinding(new MechPatternLibrary(root));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, MechPatternLibrary.Collection));
                texture.SetPixels32(Enumerable.Range(0, 1024)
                    .Select(pixel => pixel % 32 < 16 ? (Color32)Color.white : (Color32)Color.black).ToArray());
                texture.Apply(false);
                File.WriteAllBytes(Path.Combine(root, id), texture.EncodeToPNG());
                var linked = new MechPattern { id = id, rotation = 24, scale = .37f, linked = true, x = .11f, y = -.07f };
                binding.Apply(material, new[] { linked, linked, linked });
                Assert.That(binding.Active, Is.True);
                preview.SetPainting(false);
                for (int i = 0; i < 3; i++)
                {
                    preview.SelectLod(i);
                    yield return null;
                    Put(allPrimary);
                    var continuous = render.Pixels();
                    Put(mixed);
                    Assert.That(Difference(continuous, render.Pixels()), Is.LessThan(12), $"LOD {i} linked phase");
                    var shifted = linked;
                    shifted.x += .5f;
                    binding.Apply(material, new[] { linked, shifted, shifted });
                    Assert.That(Difference(continuous, render.Pixels()), Is.GreaterThan(70), $"LOD {i} independent phase");
                    binding.Apply(material, new[] { linked, linked, linked });
                }
            }
            finally
            {
                Object.Destroy(texture);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }

            void Put(Color32[] pixels)
            {
                mask.SetPixels32(pixels);
                mask.Apply(false);
            }
        }

        [UnityTest]
        public IEnumerator RegionMasksAndPaintSchemesRoundTripOnEveryPilot()
        {
            RequirePilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikeRegions-" + Guid.NewGuid().ToString("N"));
            var custom = new Color32(22, 92, 155, 255);
            var manual = new Color32(226, 52, 168, 255);
            using var renderer = new Capture(preview.PreviewCamera);
            try
            {
                foreach (var (chassis, _) in MechCelPreview.Pilot)
                {
                    preview.SelectChassis(chassis);
                    preview.SetPainting(true);
                    var panel = preview.Painting;
                    var regions = panel.Regions;
                    var mask = regions.Mask;
                    var paint = panel.Document;
                    var surface = mask.Surface;
                    var levels = preview.SelectedModel.GetLODs();
                    var material = levels[0].renderers[0].sharedMaterial;
                    Color32[] blankPaint = paint.Texture.GetPixels32();
                    Color32[] initialMask = mask.Texture.GetPixels32();

                    panel.SetMode(MechPaintingPanel.Mode.Regions);
                    panel.ChooseRegion(Tertiary);
                    panel.SelectEntire();
                    panel.Apply();
                    Assert.That(mask.Texture.GetPixels32().Any(pixel => pixel.r == Tertiary), Is.True, chassis);
                    Assert.That(paint.Texture.GetPixels32(), Is.EqualTo(blankPaint), chassis);
                    int face = Enumerable.Range(0, surface.TriangleCount).First(i => surface.Texels(i).Any());
                    int point = surface.Texels(face).First();
                    panel.ChooseRegion(2);
                    panel.SelectTriangle(face, false, 25);
                    panel.Apply();
                    var assigned = mask.Texture.GetPixels32();
                    Assert.That(assigned[point].r, Is.EqualTo(2), chassis);
                    Assert.That(assigned.Any(pixel => pixel.r == Tertiary), Is.True, chassis);
                    panel.History(false);
                    Assert.That(mask.Texture.GetPixels32()[point].r, Is.EqualTo(Tertiary), chassis);
                    panel.History(true);
                    Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(assigned), chassis);

                    string id = chassis.ToLowerInvariant().Replace(' ', '-');
                    string assetId = Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/{chassis}/PaintAssetId").text.Trim();
                    var scheme = new MechPaintSchemes(root, id, assetId);
                    var templates = new MechRegionTemplates(scheme.Folder, id, assetId);
                    templates.Save("Combat test", mask);
                    templates.Save(MechRegionTemplates.DefaultName, mask);
                    Assert.That(templates.HasDefault, Is.True);
                    string metadataPath = Path.Combine(templates.Folder, "template-combat test", "regions.json");
                    string metadata = File.ReadAllText(metadataPath).Replace("#808080", "#000000").Replace("#8000FF", "#808080");
                    File.WriteAllText(metadataPath, metadata); // Legacy display colors must not invalidate exact IDs.
                    using (var restored = new MechPaintDocument(surface, categorical: true))
                    {
                        restored.Replace(new MechRegionTemplates(scheme.Folder, id, assetId).Load("Combat test"));
                        Assert.That(restored.Texture.GetPixels32(), Is.EqualTo(assigned), chassis);
                        Assert.That(templates.Load(MechRegionTemplates.DefaultName), Is.EqualTo(assigned), chassis);
                    }
                    Assert.Throws<InvalidDataException>(() => new MechRegionTemplates(scheme.Folder, id, "other").Load("Combat test"));
                    Assert.That(mask.Texture.isDataSRGB, Is.False);
                    Assert.That(mask.Texture.format, Is.EqualTo(TextureFormat.RGBA32));
                    Assert.That(MechRegionDocument.LegendColor(0), Is.EqualTo(new Color32(128, 128, 128, 255)));
                    Assert.That(MechRegionDocument.LegendColor(5), Is.EqualTo(new Color32(128, 0, 255, 255)));
                    Assert.That(mask.Texture.filterMode, Is.EqualTo(FilterMode.Point));
                    Assert.That(mask.Texture.mipmapCount, Is.EqualTo(1));

                    panel.SetMode(MechPaintingPanel.Mode.Recolor);
                    regions.SetColor(1, new Color32(179, 85, 41, 255));
                    regions.SetColor(2, new Color32(135, 48, 102, 255));
                    var primary = regions.Colors[1];
                    var secondary = regions.Colors[2];
                    panel.ChooseRegion(Tertiary);
                    var before = renderer.Pixels();
                    panel.SetColor(custom);
                    panel.Apply();
                    Assert.That(regions.Colors[Tertiary], Is.EqualTo(custom));
                    Assert.That(regions.Colors[1], Is.EqualTo(primary));
                    Assert.That(regions.Colors[2], Is.EqualTo(secondary));
                    Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(assigned), chassis);
                    Assert.That(paint.Texture.GetPixels32(), Is.EqualTo(blankPaint), chassis);
                    if (renderer.Available) Assert.That(Difference(before, renderer.Pixels()), Is.GreaterThan(100), chassis);
                    panel.History(false);
                    Assert.That(regions.Colors[Tertiary].a, Is.Zero);
                    panel.History(true);
                    Assert.That(regions.Colors[Tertiary], Is.EqualTo(custom));

                    panel.SetMode(MechPaintingPanel.Mode.Paint);
                    panel.SetColor(manual);
                    panel.SelectEntire();
                    panel.Apply();
                    var painted = paint.Texture.GetPixels32();
                    scheme.Save("Region test", paint, regions.Colors);
                    using (var restored = new MechPaintDocument(surface))
                    {
                        restored.Replace(new MechPaintSchemes(root, id, assetId).Load("Region test", out var colors));
                        Assert.That(restored.Texture.GetPixels32(), Is.EqualTo(painted), chassis);
                        Assert.That(colors, Is.EqualTo(regions.Colors), chassis);
                    }
                    if (renderer.Available)
                    {
                        var withManualPaint = renderer.Pixels();
                        regions.SetColor(Tertiary, new Color32(68, 221, 42, 255));
                        Assert.That(Difference(withManualPaint, renderer.Pixels()), Is.LessThan(50), chassis);
                    }

                    preview.SetPainting(false);
                    regions.SetView(true, false);
                    for (int level = 0; level < levels.Length; level++)
                    {
                        preview.SelectLod(level);
                        var lodMaterial = levels[level].renderers[0].sharedMaterial;
                        Assert.That(lodMaterial, Is.SameAs(material));
                        Assert.That(lodMaterial.GetTexture("_RegionIdMap"), Is.SameAs(mask.Texture));
                        Assert.That(lodMaterial.GetTexture("_RegionPalette"), Is.SameAs(regions.Palette));
                        Assert.That(lodMaterial.GetTexture("_PaintMap"), Is.SameAs(paint.Texture));
                        if (renderer.Available)
                        {
                            yield return null;
                            var diagnostic = renderer.Pixels();
                            Assert.That(diagnostic.Count(pixel => pixel.g > 65 && pixel.g > pixel.r + 25 && pixel.b > pixel.r + 25),
                                Is.GreaterThan(50), $"{chassis} LOD{level} region render");
                        }
                    }
                    if (renderer.Available)
                    {
                        var shaded = renderer.Pixels();
                        float ao = material.GetFloat("_AOStrength");
                        material.SetFloat("_AOStrength", 0);
                        var flatAo = renderer.Pixels();
                        material.SetFloat("_AOStrength", ao);
                        Assert.That(shaded.Where((pixel, i) => Math.Abs(pixel.g - flatAo[i].g) > 2).Count(),
                            Is.GreaterThan(25), $"{chassis} region AO");
                    }
                    regions.SetView(false, false);
                    mask.Replace(initialMask);
                    yield return null;
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [UnityTest]
        public IEnumerator LegacyTemplatesAndSchemesPreserveExistingRegions()
        {
            RequirePilot();
            yield return Open();
            yield return null;
            var preview = Object.FindAnyObjectByType<MechCelPreview>();
            preview.SetPainting(true);
            using var mask = new MechPaintDocument(preview.Painting.Regions.Mask.Surface, categorical: true);
            int count = MechRegionDocument.LegacyRegionCount;
            var palette = new Color32[count];
            var legacyMask = mask.Texture.GetPixels32();
            int[] owned = Enumerable.Range(0, legacyMask.Length).Where(pixel => mask.Surface.Owners[pixel] >= 0)
                .Take(count).ToArray();
            for (int id = 0; id < count; id++)
            {
                legacyMask[owned[id]] = MechRegionDocument.Encode(id);
                palette[id] = new Color32((byte)(31 * id), 100, 220, 255);
            }
            mask.Replace(legacyMask);

            string root = Path.Combine(Path.GetTempPath(), "AlphaStrikeLegacyRegions-" + Guid.NewGuid().ToString("N"));
            try
            {
                var schemes = new MechPaintSchemes(root, "legacy", "test", mask.Texture.width);
                var templates = new MechRegionTemplates(schemes.Folder, "legacy", "test", mask.Texture.width);
                templates.Save("Legacy", mask);
                RemoveTertiaryDefinition();
                Assert.That(templates.Load("Legacy"), Is.EqualTo(mask.Texture.GetPixels32()));
                legacyMask[owned[0]] = MechRegionDocument.Encode(Tertiary);
                mask.Replace(legacyMask);
                templates.Save("Legacy", mask);
                RemoveTertiaryDefinition();
                Assert.Throws<InvalidDataException>(() => templates.Load("Legacy"));

                var paint = preview.Painting.Document;
                schemes.Save("Legacy palette", paint, palette);
                Assert.That(schemes.Load("Legacy palette", out var colors), Is.EqualTo(paint.Texture.GetPixels32()));
                Assert.That(colors.Take(count), Is.EqualTo(palette));
                Assert.That(colors[Tertiary].a, Is.Zero);
                schemes.Save("Paint only", paint);
                Assert.That(schemes.Load("Paint only", out var paintOnly), Is.EqualTo(paint.Texture.GetPixels32()));
                Assert.That(paintOnly, Is.Null);

                void RemoveTertiaryDefinition()
                {
                    string path = Path.Combine(templates.Folder, "template-legacy", "regions.json");
                    string metadata = File.ReadAllText(path);
                    string legacy = Regex.Replace(metadata, ",\\s*\\{\\s*\"id\"\\s*:\\s*7\\s*,[^}]+\\}", "");
                    Assert.That(legacy, Is.Not.EqualTo(metadata));
                    File.WriteAllText(path, legacy);
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [UnityTest]
        public IEnumerator RegionBrushAndKeyboardUseOneUndoAndRespectTextFocus()
        {
            RequirePilot();
            yield return Open();
            yield return null;
            var background = InputSystem.settings.backgroundBehavior;
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var preview = Object.FindAnyObjectByType<MechCelPreview>();
                preview.SetPainting(true);
                preview.GetComponentsInChildren<Button>().Single(button => button.name == "Dev Regions").onClick.Invoke();
                var panel = preview.Painting;
                var mask = panel.Regions.Mask;
                var camera = preview.PreviewCamera;
                var material = preview.SelectedModel.GetLODs()[0].renderers[0].sharedMaterial;
                preview.GetComponentsInChildren<Button>().Single(button => button.name == "Unassigned off").onClick.Invoke();
                Assert.That(material.GetFloat("_RegionView"), Is.EqualTo(3));
                preview.GetComponentsInChildren<Button>().Single(button => button.name == "Regions on").onClick.Invoke();
                Assert.That(material.GetFloat("_RegionView"), Is.EqualTo(2));

                preview.GetComponentsInChildren<Button>().Single(button => button.name == "Tertiary Color").onClick.Invoke();
                Vector2 point = default;
                for (int y = 1; y <= 4 && panel.SelectionCount == 0; y++)
                    for (int x = 1; x <= 4 && panel.SelectionCount == 0; x++)
                    {
                        point = camera.ViewportToScreenPoint(new Vector3(x / 5f, y / 5f, 0));
                        panel.UpdateBrush(camera, point, true, false, false);
                    }
                Assert.That(panel.SelectionCount, Is.GreaterThan(0));
                Assert.That(panel.HighlightVisible, Is.True);
                var before = mask.Texture.GetPixels32();
                panel.UpdateBrush(camera, point, true, true, true);
                panel.UpdateBrush(camera, point + Vector2.right * 12, true, false, true);
                panel.UpdateBrush(camera, point + Vector2.right * 24, true, false, false);
                var after = mask.Texture.GetPixels32();
                Assert.That(after.Any(pixel => pixel.r == Tertiary), Is.True);

                var input = preview.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Template name");
                input.ActivateInputField();
                yield return null;
                Assert.That(input.isFocused, Is.True);
                yield return Press(Key.Z);
                Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(after));
                input.DeactivateInputField();
                EventSystem.current.SetSelectedGameObject(null);
                yield return Press(Key.Z);
                Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(before));
                yield return Press(Key.Y);
                Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(after));

                panel.SetMode(MechPaintingPanel.Mode.Paint);
                panel.SelectEntire();
                panel.Apply();
                Assert.That(panel.Document.Texture.GetPixels32().Any(pixel => pixel.a != 0), Is.True);
                yield return Press(Key.Z);
                Assert.That(panel.Document.Texture.GetPixels32().All(pixel => pixel.a == 0), Is.True);
                yield return Press(Key.Y);
                Assert.That(panel.Document.Texture.GetPixels32().Any(pixel => pixel.a != 0), Is.True);
                Assert.That(mask.Texture.GetPixels32(), Is.EqualTo(after));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            }

            IEnumerator Press(Key key)
            {
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl, key));
                yield return null;
                Assert.That(keyboard[key].isPressed, Is.True);
                Assert.That(keyboard.leftCtrlKey.isPressed, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }

        private static int Difference(Color32[] a, Color32[] b) => Enumerable.Range(0, a.Length).Count(i =>
            Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 25);

        private static void RequirePilot()
        {
            var (chassis, model) = MechCelPreview.Pilot[0];
            if (Resources.Load<GameObject>($"{MechCelPreview.ResourceRoot}/{chassis}/{model}") == null)
                Assert.Ignore("Import the local painting pilot through the AlphaStrike Tools menu.");
        }

        private static AsyncOperation Open() => EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MechCelPreview.unity", new LoadSceneParameters(LoadSceneMode.Single));

        internal sealed class Capture : IDisposable
        {
            private readonly Camera camera;
            private readonly RenderTexture target;
            private readonly Texture2D capture;
            internal bool Available => target != null;

            internal Capture(Camera camera, int width = 256, int height = 256)
            {
                this.camera = camera;
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
                target = new RenderTexture(width, height, 24);
                capture = new Texture2D(width, height, TextureFormat.RGB24, false);
            }

            internal Color32[] Pixels(Action beforeRender = null)
            {
                if (!Available) return Array.Empty<Color32>();
                var oldTarget = RenderTexture.active;
                var oldRect = camera.rect;
                camera.targetTexture = target;
                camera.rect = new Rect(0, 0, 1, 1);
                try
                {
                    Canvas.ForceUpdateCanvases();
                    beforeRender?.Invoke();
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                    return capture.GetPixels32();
                }
                finally
                {
                    camera.targetTexture = null;
                    camera.rect = oldRect;
                    RenderTexture.active = oldTarget;
                }
            }

            internal void Save(string path, Action beforeRender = null)
            {
                Pixels(beforeRender);
                File.WriteAllBytes(path, capture.EncodeToPNG());
            }

            public void Dispose()
            {
                if (target != null) Object.Destroy(target);
                if (capture != null) Object.Destroy(capture);
            }
        }
    }
}
#endif
