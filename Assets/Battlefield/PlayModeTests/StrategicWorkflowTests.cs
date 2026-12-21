using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.StrategicOverrides;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicWorkflowTests
    {
        private string folder, oldPath;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "AlphaStrike-Strategic-" + Guid.NewGuid().ToString("N"));
            oldPath = Environment.GetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA");
            Environment.SetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA", folder);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA", oldPath);
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }

        [Test]
        public void OverridesPersistSeparatelyAndOccupiedHexRequiresExplicitResolution()
        {
            var atlas = Fixture();
            var path = Path.Combine(folder, StrategicCatalog.FileName);
            StrategicCatalogFile.Write(path, atlas);
            var data = new Document { Systems = new[]
            {
                new SystemEdit { Id = "terra-test", Name = "New Atlas" },
                new SystemEdit { Id = CustomPrefix + "1", Name = "Colony", X = .1, Y = .2, Facts = new[]
                {
                    Fact("faction", 30611231, "F"), Fact("battlemechProduction", 30611231, "Test B-8"),
                    Fact("gravity", 0, "0.8")
                } }
            } };
            Assert.Throws<InvalidDataException>(() => Apply(atlas, data, new System.Collections.Generic.HashSet<string> { CustomPrefix + "1" }));
            data.Systems[1].Relocate = true;
            Write(PathName, data, false);
            Assert.Throws<IOException>(() => Write(PathName, data, false));
            var result = Apply(StrategicCatalogFile.Read(path), Read(PathName));
            var colony = result.Systems.Single(s => s.Id == CustomPrefix + "1");
            Assert.That((colony.Q, colony.R), Is.Not.EqualTo((0, 0)));
            Assert.That((colony.X, colony.Y), Is.EqualTo((.1, .2)));
            Assert.That(colony.Ownership(30611231).Owners, Is.EqualTo(new[] { "F" }));
            var profile = new StrategicPlanetaryProfile(colony, 30611231);
            Assert.That(profile.Gravity, Is.EqualTo(.8));
            Assert.That(profile.Primary("battlemechProduction").Evidence, Is.EqualTo(StrategicEvidence.Override));
            Assert.That(atlas.Systems.First(s => s.Id == "terra-test").Name, Is.EqualTo("Home"));
            Assert.That(result.Systems.First(s => s.Id == "terra-test").Name, Is.EqualTo("New Atlas"));
        }

        [Test]
        public void InvalidOwnerDateEconomicRatingAndUnknownCapitalAreRejected()
        {
            var baseline = Fixture();
            var patch = new SystemEdit { Id = "terra-test" };
            var data = new Document { Systems = new[] { patch } };
            foreach (var invalid in new[] { Fact("faction", 30611231, "unknown"), Fact("wealth", 0, "6"), Fact("population", 30610230, "1") })
            {
                patch.Facts = new[] { invalid };
                Assert.Throws<InvalidDataException>(() => Apply(baseline, data));
            }
            patch.Facts = Array.Empty<StrategicFact>();
            data.Factions = new[] { new FactionEdit { Id = "F", CapitalSystemId = "missing" } };
            Assert.Throws<InvalidDataException>(() => Apply(baseline, data));
            data.Factions[0].CapitalSystemId = "colony-test";
            var snapshot = new StrategicAtlas(Apply(baseline, data)).Snapshot(30611231);
            Assert.That(snapshot.Capitals, Does.ContainKey("colony-test"));
        }

        [UnityTest]
        public IEnumerator AtlasCanDisposeAfterUnityDestroysItsNativeCameraAndLayers()
        {
            var viewport = new GameObject("Atlas disposal fixture", typeof(RectTransform));
            using var renderer = new StrategicMapRenderer((RectTransform)viewport.transform);
            try
            {
                renderer.Systems(new[] { (Vector2.zero, Color.white, 0) });
                UnityEngine.Object.Destroy(GameObject.Find("Strategic atlas native rendering"));
                yield return null;
                Assert.DoesNotThrow(renderer.Dispose);
            }
            finally
            {
                UnityEngine.Object.Destroy(viewport);
            }
        }

        [Test]
        public async System.Threading.Tasks.Task AtlasReusesItsGraphAndPoliticalGeometryUntilDataChanges()
        {
            StrategicCatalogFile.Write(Path.Combine(folder, StrategicCatalog.FileName), Fixture());
            var load = StrategicAtlasCache.Load();
            Assert.That(StrategicAtlasCache.Load(), Is.SameAs(load));
            var atlas = await load;
            var cache = StrategicAtlasCache.For(atlas);
            var snapshot = await cache.Snapshot(30611231);
            Assert.That(await cache.Snapshot(30611231), Is.SameAs(snapshot));
            Assert.That(StrategicAtlasCache.For(await StrategicAtlasCache.Load()).Graph, Is.SameAs(cache.Graph));
            Assert.That(StrategicMapView.PoliticalGeometry(atlas, snapshot, 3),
                Is.SameAs(StrategicMapView.PoliticalGeometry(atlas, snapshot, 3)));
            await cache.Graph;
            Write(PathName, new Document { Systems = new[] { new SystemEdit { Id = "terra-test", Name = "Updated" } } }, false);
            var changed = await StrategicAtlasCache.Load();
            Assert.That(changed, Is.Not.SameAs(atlas));
            Assert.That(changed.Systems["terra-test"].Name, Is.EqualTo("Updated"));
            Assert.That(StrategicMapRenderer.MarkerRadius(.02f), Is.EqualTo(2.6f));
            Assert.That(StrategicMapRenderer.MarkerRadius(64), Is.EqualTo(7.2f));
        }

        [UnityTest]
        public IEnumerator MainMenuAtlasSearchRouteModesAndDatabaseOverridesUseTheSameLocalFiles()
        {
            StrategicCatalogFile.Write(Path.Combine(folder, StrategicCatalog.FileName), Fixture());
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Strategic Map");
            yield return WaitUntil(() => GameObject.Find("Frame atlas") != null &&
                UnityEngine.Object.FindObjectsByType<HudText>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Any(t => t.text.Contains("2 systems", StringComparison.Ordinal)));
            Edit("Find system", "Former Home");
            Click("Strategic search result 1");
            yield return WaitUntil(() => GameObject.Find("Set route origin").GetComponent<Button>().interactable);
            Click("Set route origin");
            Edit("Find system", "Colony");
            Click("Strategic search result 1");
            StringAssert.Contains("1 jumps", GameObject.Find("System information").GetComponent<HudText>().text);
            StringAssert.Contains("10 LY", GameObject.Find("System information").GetComponent<HudText>().text);
            Assert.That(GameObject.Find("Hex pitch 5 LY"), Is.Null);
            Assert.That(GameObject.Find("Strategic panel title").transform.parent.name, Is.EqualTo("Strategic information"));
            Click("Strategic map mode");
            yield return null;
            ClickCaption("Environment");
            Click("Historical presets");
            yield return null;
            Click("Battle for Terra");
            yield return WaitUntil(() => GameObject.Find("Strategic date").GetComponent<TMP_InputField>().text == "3151-01-01");
            Click("Strategic menu");
            Click("Return from Strategic Map");
            Click("Editors");
            Click("Database Editor");
            Click("Systems");
            yield return WaitUntil(() => GameObject.Find("New").GetComponent<Button>().interactable);
            Click("New");
            Edit("Original X (LY)", "4", finish: true);
            Edit("Original Y (LY)", "4", finish: true);
            Click("Save");
            Assert.That(Read(PathName).Systems.Single().Name, Is.EqualTo("Custom system"));
            Click("Undo");
            Assert.That(Read(PathName).Systems, Is.Empty);
            Click("Redo");
            Assert.That(Read(PathName).Systems, Has.Length.EqualTo(1));
            Click("Factions");
            Click("Return from Database Editor");
        }

#if UNITY_EDITOR
        [UnityTest, Explicit("Captures the local atlas at 1920×1080 without requiring desktop focus.")]
        public IEnumerator CaptureStrategicAtlasAt1080p()
        {
            Environment.SetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA", oldPath);
            if (!File.Exists(Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName)))
                Assert.Ignore("The graphics capture uses the local atlas.");
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var camera = Camera.main;
            using var capture = new MechRegionTests.Capture(camera, 1920, 1080);
            if (!capture.Available) Assert.Ignore("The atlas capture requires a graphics device.");
            var view = UnityEngine.Object.FindAnyObjectByType<BattlefieldView>();
            var canvas = GameObject.Find("Battlefield HUD").GetComponent<Canvas>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            var originalMode = canvas.renderMode;
            float originalScale = scaler.scaleFactor;
            int originalMask = camera.cullingMask;
            var layout = new RenderTexture(1920, 1080, 24);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .2f;
            var source = new System.Threading.Tasks.TaskCompletionSource<StrategicAtlas>();
            string reports = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Reports"));
            try
            {
                var map = view.OpenBenchmarkAtlas(atlas: source.Task);
                Save("Loading");
                var task = StrategicAtlasCache.Load();
                yield return WaitUntil(() => task.IsCompleted);
                Assert.That(task.IsCompletedSuccessfully, Is.True);
                source.SetResult(task.Result);
                yield return WaitUntil(() => map.BenchmarkReady);
                yield return new WaitForSecondsRealtime(.18f);
                Save("Overview");
                map.BenchmarkFrame(Vector2.zero, new Vector2(1000, 820), 0);
                yield return new WaitForSecondsRealtime(.18f);
                Save("Regional");
                map.BenchmarkFrame(Vector2.zero, new Vector2(140, 100), 0);
                yield return new WaitForSecondsRealtime(.18f);
                Save("Local");
                Click("Strategic filters");
                Save("Filters");
                Click("Close filters");
                Click("Strategic menu");
                Save("Context");
                Click("Return from Strategic Map");
                Assert.That(GameObject.Find("Main Menu"), Is.Not.Null);
            }
            finally
            {
                camera.targetTexture = null;
                camera.cullingMask = originalMask;
                canvas.renderMode = originalMode;
                canvas.scaleFactor = scaler.scaleFactor = originalScale;
                UnityEngine.Object.Destroy(layout);
            }

            void Save(string name)
            {
                camera.targetTexture = layout;
                canvas.scaleFactor = scaler.scaleFactor = 1.2f;
                Canvas.ForceUpdateCanvases();
                view.Hud.TickStrategicMap(false);
                var atlasCamera = GameObject.Find("Strategic atlas camera").GetComponent<Camera>();
                if (atlasCamera.targetTexture != null) atlasCamera.Render();
                camera.cullingMask = 1 << canvas.gameObject.layer;
                capture.Save(Path.Combine(reports, "AlphaStrike_Atlas_UI_" + name + ".png"));
                camera.targetTexture = layout;
            }
        }
#endif

        private static IEnumerator WaitUntil(Func<bool> success)
        {
            var deadline = Time.realtimeSinceStartup + 15;
            while (!success() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(success(), Is.True, "Strategic view did not reach the expected state.");
        }

        private static void Click(string name)
        {
            var obj = GameObject.Find(name);
            Assert.That(obj, Is.Not.Null, name);
            var button = obj.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.IsInteractable(), Is.True, name);
            button.onClick.Invoke();
        }

        private static void ClickCaption(string caption)
        {
            var button = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(b => b.GetComponentInChildren<HudText>()?.text == caption);
            Assert.That(button, Is.Not.Null, caption);
            button.onClick.Invoke();
        }

        private static void Edit(string name, string text, bool finish = false)
        {
            var field = UnityEngine.Object.FindObjectsByType<TMP_InputField>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(f => f.name == name);
            Assert.That(field, Is.Not.Null, name);
            field.text = text;
            if (finish) field.onEndEdit.Invoke(text);
        }

        private static StrategicCatalog Fixture() => new()
        {
            Systems = new[]
            {
                new StrategicSystem { Id = "terra-test", Name = "Home", Primary = 0,
                    Facts = new[] { Fact("name", 30250101, "Former Home"), Fact("name", 30600101, "Home"), Fact("faction", 30610201, "F") } },
                new StrategicSystem { Id = "colony-test", Name = "Colony", Q = 2, R = -1, X = StrategicHex.Pitch * StrategicHex.RootThree, Y = 0, Primary = 0,
                    Facts = new[] { Fact("faction", 30600101, "F") } }
            },
            Factions = new[] { new StrategicFaction { Id = "F", Name = "Faction", Capital = "Home", Rgb = 0x438997 } }
        };

        private static StrategicFact Fact(string key, int date, params string[] values) =>
            new() { Key = key, Date = date, Body = 0, Values = values };
    }
}
