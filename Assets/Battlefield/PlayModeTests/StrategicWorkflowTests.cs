using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
        public IEnumerator MapPickerScrollbarDoesNotDismissThePicker()
        {
            var root = new GameObject("Map picker", typeof(RectTransform));
            bool closed = false;
            try
            {
                var popup = HudChoicePopup.Open((RectTransform)root.transform, 1200, 900, 34, "Map mode",
                    Enumerable.Range(1, 11).Select(i => (i.ToString(), i.ToString())), null, (_, _) => { }, () => closed = true);
                yield return null;
                var scrollbar = popup.GetComponentInChildren<Scrollbar>();
                Assert.That(scrollbar, Is.Not.Null);
                var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.ExecuteHierarchy(scrollbar.gameObject, click, ExecuteEvents.pointerClickHandler);
                Assert.That(closed, Is.False);
                ExecuteEvents.ExecuteHierarchy(popup.Find("Dismiss choice").gameObject, click, ExecuteEvents.pointerClickHandler);
                Assert.That(closed, Is.True);
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator DismissingASelectedPopupDoesNotBlockMapInput()
        {
            var existing = EventSystem.current;
            var events = existing == null ? new GameObject("Popup input", typeof(EventSystem)).GetComponent<EventSystem>() : existing;
            var selected = new GameObject("Map option", typeof(RectTransform), typeof(Button));
            try
            {
                events.SetSelectedGameObject(selected);
                Assert.That(events.currentSelectedGameObject, Is.SameAs(selected));
                selected.SetActive(false);
                UnityEngine.Object.Destroy(selected);
                yield return null;
                Assert.That(EditorHistoryInput.Typing, Is.False);
                Assert.DoesNotThrow(() => EditorHistoryInput.TryRead(out _));
            }
            finally
            {
                if (selected != null) UnityEngine.Object.Destroy(selected);
                if (existing == null) UnityEngine.Object.Destroy(events.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator AtlasCanDisposeAfterUnityDestroysItsNativeCameraAndLayers()
        {
            var viewport = new GameObject("Atlas disposal fixture", typeof(RectTransform));
            using var renderer = new StrategicMapRenderer((RectTransform)viewport.transform);
            try
            {
                renderer.Systems(new[] { (Vector2.zero, Color.white, StrategicMarker.Inhabited) });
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
        public void DatedFactReaderPreservesFieldsAndRejectsInvalidCalendarDays()
        {
            var catalog = Fixture();
            catalog.Systems[0].Facts = new[]
            {
                new StrategicFact { Date = 30040229, Key = "name", Citation = "Archive", Values = new[] { "First", "Second" },
                    Evidence = StrategicEvidence.Inferred },
                new StrategicFact { Date = 30040301, Key = "faction", Body = 2, Evidence = StrategicEvidence.Override }
            };
            var path = Path.Combine(folder, StrategicCatalog.FileName);
            StrategicCatalogFile.Write(path, catalog);
            var facts = StrategicCatalogFile.Read(path).Systems[0].Facts;
            Assert.That(facts[0].Values, Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(facts[0].Body, Is.EqualTo(-1));
            Assert.That(facts[0].Citation, Is.EqualTo("Archive"));
            Assert.That(facts[0].Evidence, Is.EqualTo(StrategicEvidence.Inferred));
            Assert.That(facts[1].Body, Is.EqualTo(2));
            Assert.That(facts[1].Values, Is.Empty);
            Assert.That(facts[1].Evidence, Is.EqualTo(StrategicEvidence.Override));
            foreach (int value in new[] { 0, 10000, 30000229, 30040229, 30010229, 30001301, 30001232, 20240431, 99991231, 100000101 })
                Assert.That(StrategicDate.Valid(value), Is.EqualTo(StrategicDate.Parse(StrategicDate.Label(value)) == value && value > 0));
        }

        [UnityTest]
        public IEnumerator FailedAtlasLoadDisplaysAnErrorAndAllowsReturn()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            yield return null;
            var view = UnityEngine.Object.FindAnyObjectByType<BattlefieldView>();
            var map = view.OpenBenchmarkAtlas(atlas: System.Threading.Tasks.Task.FromException<StrategicAtlas>(
                new InvalidDataException("Bad catalog header")));
            yield return WaitUntil(() => GameObject.Find("System information").GetComponent<HudText>().text.Contains("Bad catalog header"));
            Assert.That(GameObject.Find("Atlas loading"), Is.Null);
            Click("Strategic menu");
            Click("Return from Strategic Map");
            Assert.That(GameObject.Find("Main Menu"), Is.Not.Null);
            Assert.That(map.BenchmarkReady, Is.False);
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
            Assert.That(cache.Services(snapshot), Is.SameAs(cache.Services(snapshot)));
            Assert.That(cache.Services(snapshot).Halls, Is.EquivalentTo(new[] { "colony-test" }));
            Assert.That(cache.Services(snapshot).Facilities, Is.EquivalentTo(new[] { "colony-test" }));
            Assert.That(StrategicAtlasCache.For(await StrategicAtlasCache.Load()).Graph, Is.SameAs(cache.Graph));
            Assert.That(StrategicMapView.PoliticalGeometry(atlas, snapshot, 3),
                Is.SameAs(StrategicMapView.PoliticalGeometry(atlas, snapshot, 3)));
            await cache.Graph;
            Write(PathName, new Document { Systems = new[] { new SystemEdit { Id = "terra-test", Name = "Updated" } } }, false);
            var changed = await StrategicAtlasCache.Load();
            Assert.That(changed, Is.Not.SameAs(atlas));
            Assert.That(StrategicAtlasCache.For(changed).Baseline.Systems.First().Name, Is.EqualTo("Home"));
            Assert.That(changed.Systems["terra-test"].Name, Is.EqualTo("Updated"));
            Assert.That(StrategicMapRenderer.MarkerRadius(.02f), Is.EqualTo(2.6f));
            Assert.That(StrategicMapRenderer.MarkerRadius(64), Is.EqualTo(7.2f));
        }

        [Test]
        [Explicit("Measures hub coverage using the external atlas without advancing a campaign.")]
        public void DatedHubCoverageMatchesCampaignOpening()
        {
            var path = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_ATLAS");
            if (!File.Exists(path)) Assert.Ignore("Requires a local strategic catalog.");
            var catalog = StrategicCatalogFile.Read(path);
            var atlas = new StrategicAtlas(catalog);
            var graph = new StrategicJumpGraph(catalog.Systems);
            var report = new System.Collections.Generic.List<string>
            {
                "Date | Faction | Inhabited | Existing | Added | Within 60 LY before/after | Supplied before/after | Within 3 jumps before/after"
            };
            foreach (int date in new[] { 30250101, 30500101, 30610101 })
            {
                var snapshot = atlas.Snapshot(date);
                var historical = StrategicCalibration.HistoricalSites(catalog, snapshot, graph);
                var state = StrategicSimulation.Open(catalog, graph, date / 100, 101);
                var sim = new StrategicSimulation(state, graph);
                foreach (var world in state.Worlds)
                    Assert.That((world.Hub, world.HubOrigin), Is.EqualTo((historical[world.Id].Hub, historical[world.Id].Origin)), world.Id);
                var owned = state.Worlds.Where(w => w.Inhabited && w.Owner != null && w.Owner != "IND").ToArray();
                var rows = owned.GroupBy(w => w.Owner).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
                var after = owned.ToDictionary(w => w.Id, w => sim.SupplyRoute(w.Owner, w.Id)?.Jumps);
                var original = owned.Where(w => w.HubOrigin == StrategicHubOrigin.Coverage).ToArray();
                foreach (var w in original) w.Hub = StrategicHub.None;
                state.TerritorialRevision++;
                var before = owned.ToDictionary(w => w.Id, w => sim.SupplyRoute(w.Owner, w.Id)?.Jumps);
                foreach (var group in rows)
                {
                    var existing = group.Where(w => w.Hub != StrategicHub.None).ToArray();
                    var added = group.Where(w => w.HubOrigin == StrategicHubOrigin.Coverage).ToArray();
                    int Covered(StrategicWorldState[] hubs) => group.Count(w => hubs.Any(h =>
                    {
                        var a = atlas.Systems[w.Id];
                        var b = atlas.Systems[h.Id];
                        return StrategicHex.Squared(a.X, a.Y, b.X, b.Y) <= 3600;
                    }));
                    report.Add(string.Join("|", date, group.Key, group.Count(), existing.Length, added.Length,
                        Covered(existing), Covered(existing.Concat(added).ToArray()),
                        group.Count(w => before[w.Id].HasValue), group.Count(w => after[w.Id].HasValue),
                        group.Count(w => before[w.Id] <= 3), group.Count(w => after[w.Id] <= 3)));
                }
                Assert.That(owned.All(w => before[w.Id] == null || after[w.Id] <= before[w.Id]), Is.True);
                sim.CheckConservation();
            }
            File.WriteAllLines(Path.GetFullPath(Path.Combine(Application.dataPath, "../../Reports/HubCoverage_ByFaction.txt")), report);
        }

        [Test]
        public void PoliticalFillUsesNearbyFactionOnlyForUninhabitedSystemsInsideCoverage()
        {
            var catalog = Fixture();
            StrategicSystem Empty(string id, int q, int r)
            {
                var point = StrategicHex.Center(q, r);
                return new StrategicSystem { Id = id, Name = id, Q = q, R = r, X = point.X, Y = point.Y,
                    Primary = 0, Facts = new[] { Fact("faction", 0, "ABN") } };
            }
            var inside = Empty("inside", 1, 0);
            var outside = Empty("outside", 12, 0);
            var unknown = Empty("unknown", 0, 1);
            unknown.Facts = Array.Empty<StrategicFact>();
            catalog.Systems = catalog.Systems.Concat(new[] { inside, outside, unknown }).ToArray();
            var atlas = new StrategicAtlas(catalog);
            var snapshot = atlas.Snapshot(30611231);
            var geometry = StrategicMapView.PoliticalGeometry(atlas, snapshot, 3);
            Color32 Fill(StrategicMapRenderer.TerrainGeometry terrain, int q, int r)
            {
                var batch = terrain.Faces[StrategicAtlas.Chunk(q, r)];
                var center = StrategicMapRenderer.Center(q, r);
                return batch.Colors[batch.Vertices.FindIndex(p => p == (Vector3)center)];
            }
            Assert.That(Fill(geometry, 1, 0), Is.EqualTo(Fill(geometry, 0, 0)));
            Assert.That(Fill(geometry, 12, 0), Is.EqualTo(new Color32(45, 44, 47, 255)));
            Assert.That(Fill(geometry, 0, 1), Is.EqualTo(new Color32(31, 35, 42, 255)));
            Assert.That(snapshot.Territory[(1, 0)], Is.SameAs(snapshot.Ownership[inside.Id]));
            Assert.That(snapshot.Ownership[inside.Id].State, Is.EqualTo(StrategicOwnership.Abandoned));
            Assert.That(snapshot.Ownership[inside.Id].Owners, Is.Empty);
            Assert.That(StrategicCalibration.HistoricalSites(catalog, snapshot)[inside.Id].KnownEmpty, Is.True);
            Assert.That(Fill(StrategicMapView.PoliticalGeometry(atlas, atlas.Snapshot(30610101), 3), 1, 0),
                Is.EqualTo(Fill(geometry, 12, 0)));

            var worlds = new System.Collections.Generic.Dictionary<string, StrategicWorldState>
            {
                [unknown.Id] = new StrategicWorldState { Id = unknown.Id, Claimants = Array.Empty<string>() }
            };
            var campaign = atlas.Snapshot(30611231, worlds, snapshot);
            var campaignGeometry = StrategicMapView.PoliticalGeometry(atlas, campaign, 3);
            Assert.That(Fill(campaignGeometry, 0, 1), Is.EqualTo(Fill(geometry, 0, 0)));
            Assert.That(campaign.Territory, Is.SameAs(snapshot.Territory));
            Assert.That(campaignGeometry.Borders.Values.Sum(b => b.Indices.Count),
                Is.EqualTo(geometry.Borders.Values.Sum(b => b.Indices.Count)));
        }

        [UnityTest]
        public IEnumerator MainMenuAtlasSearchRouteModesAndDatabaseOverridesUseTheSameLocalFiles()
        {
            StrategicCatalogFile.Write(Path.Combine(folder, StrategicCatalog.FileName), Fixture());
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Strategic Map");
            yield return WaitUntil(() => GameObject.Find("Frame atlas") != null &&
                UnityEngine.Object.FindObjectsByType<HudText>()
                    .Any(t => t.text.Contains("2 systems", StringComparison.Ordinal)));
            var view = UnityEngine.Object.FindAnyObjectByType<BattlefieldView>();
            var map = view.OpenBenchmarkAtlas();
            Assert.That(GameObject.Find("System marker legend"), Is.Not.Null);
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.Hub), Is.EqualTo(2));
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.HiringHall), Is.EqualTo(1));
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.MilitaryFacility), Is.EqualTo(1));
            Click("Strategic filters");
            Click("Logistics Hubs");
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.Hub), Is.False);
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.HiringHall), Is.True);
            Click("Hiring halls");
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.HiringHall), Is.False);
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.MilitaryFacility), Is.True);
            Click("Hiring halls");
            Click("Logistics Hubs");
            Click("Close filters");
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.Hub), Is.EqualTo(2));
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.HiringHall), Is.EqualTo(1));
            Assert.That(map.MarkerPoints().Count(point => point.Type == StrategicMarker.MilitaryFacility), Is.EqualTo(1));
            Edit("Find system", "Former Home");
            Click("Strategic search result 1");
            StringAssert.Contains("Primary logistics hub", GameObject.Find("System information").GetComponent<HudText>().text);
            var viewport = (RectTransform)GameObject.Find("Strategic map viewport").transform;
            map.BenchmarkFrame(Vector2.zero, new Vector2(140, 100), 0);
            map.Hover(RectTransformUtility.WorldToScreenPoint(null, viewport.TransformPoint(viewport.rect.center)), null);
            Assert.That(GameObject.Find("Strategic system tooltip").GetComponentsInChildren<HudText>()
                .Any(label => label.text == "Primary logistics hub · capital"), Is.True);
            yield return WaitUntil(() => GameObject.Find("Set route origin").GetComponent<Button>().interactable);
            Click("Set route origin");
            Edit("Find system", "Colony");
            Click("Strategic search result 1");
            StringAssert.Contains("1 jumps", GameObject.Find("System information").GetComponent<HudText>().text);
            StringAssert.Contains("Industrial logistics hub", GameObject.Find("System information").GetComponent<HudText>().text);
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

        [UnityTest]
        public IEnumerator CampaignUsesSavedHubClassAndRefreshesItAfterPoliticalChange()
        {
            var catalog = Fixture();
            catalog.Factions = catalog.Factions.Append(new StrategicFaction { Id = "G", Name = "New owner" }).ToArray();
            var atlas = new StrategicAtlas(catalog);
            var military = StrategicSimulation.Open(catalog, new StrategicJumpGraph(catalog.Systems), 306103, 118);
            var home = military.Worlds.Single(world => world.Id == "terra-test");
            Assert.That(home.Hub, Is.EqualTo(StrategicHub.Primary));
            var campaign = new CampaignState
            {
                Id = Guid.NewGuid(), Month = 306103, RandomState = 118, CompanyName = "Hub verification",
                AllegianceFactionId = LocalUnitDatabase.MercenaryFactionKey, LocationSystemId = home.Id,
                Extensions = new[] { Extension() }
            };
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = UnityEngine.Object.FindAnyObjectByType<BattlefieldView>();
            var map = view.OpenBenchmarkAtlas(campaign, System.Threading.Tasks.Task.FromResult(atlas));
            yield return WaitUntil(() => map.BenchmarkReady);
            Edit("Find system", "Former Home");
            Click("Strategic search result 1");
            StringAssert.Contains("Primary logistics hub", GameObject.Find("System information").GetComponent<HudText>().text);
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.Hub && point.Point == Vector2.zero), Is.True);

            // A new owner does not inherit a capital designation.
            home.Owner = "G";
            home.Claimants = new[] { "G" };
            home.Hub = StrategicHub.None;
            military.PoliticalRevision++;
            var updated = campaign.Copy();
            updated.Extensions = new[] { Extension() };
            typeof(StrategicMapView).GetMethod("ApplyEconomyState", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).Invoke(map, new object[] { updated });
            yield return WaitUntil(() => GameObject.Find("System information").GetComponent<HudText>().text.Contains("New owner"));
            StringAssert.Contains("no logistics hub", GameObject.Find("System information").GetComponent<HudText>().text);
            Assert.That(map.MarkerPoints().Any(point => point.Type == StrategicMarker.Hub && point.Point == Vector2.zero), Is.False);

            CampaignExtension Extension() => new()
            {
                Id = CampaignStrategic.Extension, Version = military.Version, Payload = CampaignStrategic.Encode(military)
            };
        }

#if UNITY_EDITOR
        [UnityTest, Explicit("Captures the local atlas at 1920×1080 without requiring desktop focus.")]
        public IEnumerator CaptureStrategicAtlasAt1080p()
        {
            string sourceFile = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_ATLAS");
            if (!File.Exists(sourceFile))
                Assert.Ignore("Set ALPHASTRIKE_TEST_ATLAS to a local strategic catalog file for this capture.");
            Directory.CreateDirectory(folder);
            File.Copy(sourceFile, Path.Combine(folder, StrategicCatalog.FileName));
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
                Edit("Find system", "New Avalon");
                Click("Strategic search result 1");
                yield return new WaitForSecondsRealtime(.25f);
                Save("Hub");
                Click("Strategic menu");
                Save("Context");
                Click("Return from Strategic Map");
                Assert.That(GameObject.Find("Main Menu"), Is.Not.Null);
                yield return null;
                var localAtlas = task.Result;
                var jumpGraph = StrategicAtlasCache.For(localAtlas).Graph.Result;
                var audit = new System.Collections.Generic.List<string> { "Phase 8 logistics hub classification audit" };
                foreach (var day in new[] { 30250101, 30520501, 30610101 })
                {
                    var historical = StrategicCalibration.HistoricalSites(localAtlas.Catalog, localAtlas.Snapshot(day));
                    var initialized = new StrategicCalibration(localAtlas.Catalog, day, new StrategicParameters(), jumpGraph);
                    foreach (var world in initialized.Systems)
                        Assert.That(historical[world.Id].Hub, Is.EqualTo(world.Hub), world.Id);
                    audit.Add($"{day}: {historical.Values.Count(site => site.Inhabited && site.Hub == StrategicHub.Primary)} primary, " +
                        $"{historical.Values.Count(site => site.Inhabited && site.Hub == StrategicHub.Regional)} regional, " +
                        $"{historical.Values.Count(site => site.Inhabited && site.Hub == StrategicHub.Industrial)} industrial. " +
                        $"{initialized.Systems.Length:N0} named systems checked against campaign initialization.");
                    if (day == 30610101)
                        foreach (var world in initialized.Systems.Where(world => world.Inhabited && world.Hub != StrategicHub.None)
                                     .GroupBy(world => world.Hub).SelectMany(group => group.Take(4)))
                            audit.Add($"  {localAtlas.Systems[world.Id].NameAt(day)} · {world.Hub}");
                }
                var state = StrategicSimulation.Open(localAtlas.Catalog, jumpGraph, 306101, 118);
                const string newAvalon = "mekhq:system:New Avalon";
                var campaign = new CampaignState
                {
                    Id = Guid.NewGuid(), Month = 306101, RandomState = 118, CompanyName = "Hub audit",
                    AllegianceFactionId = LocalUnitDatabase.MercenaryFactionKey, LocationSystemId = newAvalon,
                    Extensions = new[]
                    {
                        new CampaignExtension { Id = CampaignStrategic.Extension, Version = state.Version,
                            Payload = CampaignStrategic.Encode(state) }
                    }
                };
                map = view.OpenBenchmarkAtlas(campaign, task);
                yield return WaitUntil(() => map.BenchmarkReady);
                var (x, y) = localAtlas.Geometry.Point(localAtlas.Systems[newAvalon]);
                map.BenchmarkFrame(new Vector2((float)x, (float)y), new Vector2(140, 100), 0);
                yield return new WaitForSecondsRealtime(.25f);
                Save("CampaignHub");
                File.WriteAllLines(Path.Combine(reports, "AlphaStrike_Logistics_Hubs_Audit.txt"), audit);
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
            var button = UnityEngine.Object.FindObjectsByType<Button>()
                .FirstOrDefault(b => b.GetComponentInChildren<HudText>()?.text == caption);
            Assert.That(button, Is.Not.Null, caption);
            button.onClick.Invoke();
        }

        private static void Edit(string name, string text, bool finish = false)
        {
            var field = UnityEngine.Object.FindObjectsByType<TMP_InputField>()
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
                    Facts = new[] { Fact("socioIndustrial", 0, "B-A-C-A-A"), Fact("hiringHall", 0, "STANDARD"), Fact("militaryFacility", 0, "Training base"), Fact("faction", 30600101, "F") } }
            },
            Factions = new[] { new StrategicFaction { Id = "F", Name = "Faction", Capital = "Home", Rgb = 0x438997 } }
        };

        private static StrategicFact Fact(string key, int date, params string[] values) =>
            new() { Key = key, Date = date, Body = 0, Values = values };
    }
}
