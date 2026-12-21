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
            Click("Strategic map mode");
            yield return null;
            ClickCaption("Environment");
            Click("Historical presets");
            yield return null;
            Click("Battle for Terra");
            yield return WaitUntil(() => GameObject.Find("Strategic date").GetComponent<TMP_InputField>().text == "3151-01-01");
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
