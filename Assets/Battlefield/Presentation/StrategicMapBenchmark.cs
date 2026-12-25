using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace AlphaStrike.Battlefield
{
    internal sealed class StrategicMapBenchmark : MonoBehaviour
    {
        private const string Flag = "--benchmark-strategic-map";
        internal static int FrameMeshes, FrameMapVertices;
        private static readonly ProfilerMarker RenderUi = new("Strategic.Viewport");
        internal static ProfilerMarker ViewportMarker => RenderUi;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, Flag);
            if (index < 0 || index + 1 >= args.Length || Application.isEditor) return;
            var runner = new GameObject("Strategic map benchmark").AddComponent<StrategicMapBenchmark>();
            runner.StartCoroutine(runner.Run(args[index + 1], args.Contains("--benchmark-strategic-campaign")));
        }

        private IEnumerator Run(string prefix, bool campaignMode)
        {
            yield return null;
            var view = FindAnyObjectByType<BattlefieldView>();
            if (view == null) { Application.Quit(2); yield break; }
            Screen.SetResolution(1920, 1080, FullScreenMode.FullScreenWindow);
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var output = new List<string>();
            var timer = Stopwatch.StartNew();
            CampaignState campaign = null;
            System.Threading.Tasks.Task<StrategicAtlas> atlas = null;
            if (campaignMode)
            {
                atlas = StrategicMapView.StartAtlasLoad();
                while (!atlas.IsCompleted && timer.Elapsed.TotalSeconds < 45) yield return null;
                if (!atlas.IsCompletedSuccessfully)
                {
                    Debug.LogError("Strategic campaign benchmark requires the local atlas.");
                    Application.Quit(3);
                    yield break;
                }
                var events = CampaignStrategic.LoadTimeline();
                var setup = System.Threading.Tasks.Task.Run(() => BenchmarkCampaign(atlas.Result.Catalog, events));
                while (!setup.IsCompleted && timer.Elapsed.TotalSeconds < 45) yield return null;
                if (!setup.IsCompletedSuccessfully)
                {
                    Debug.LogError("Strategic campaign benchmark fixture failed: " + setup.Exception?.GetBaseException().Message);
                    Application.Quit(4);
                    yield break;
                }
                campaign = setup.Result;
            }
            var map = view.OpenBenchmarkAtlas(campaign, atlas);
            float coldWorstFrame = 0;
            while (!map.BenchmarkReady && timer.Elapsed.TotalSeconds < 45)
            {
                yield return null;
                coldWorstFrame = Mathf.Max(coldWorstFrame, Time.unscaledDeltaTime * 1000);
            }
            if (!map.BenchmarkReady) { Debug.LogError("Strategic atlas did not load."); Application.Quit(3); yield break; }
            var retained = GC.GetTotalMemory(false);
            output.Add(FormattableString.Invariant($"Resolution {Screen.width}x{Screen.height}, VSync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}."));
            output.Add(FormattableString.Invariant($"Menu to atlas + graph {timer.Elapsed.TotalMilliseconds:F1} ms; process managed heap sample {retained / 1048576d:F1} MiB."));
            output.Add(FormattableString.Invariant($"Window focused: {Application.isFocused}; atlas parse, validation and indexing {map.BenchmarkCatalogMilliseconds:F1} ms; slowest opening frame {coldWorstFrame:F1} ms."));
            var timing = new FrameTiming[1];
            var end = new WaitForEndOfFrame();
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
            using var vertices = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count", 1);
            using var canvas = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Canvas.BuildBatch", 1);
            using var mapTime = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Strategic.Viewport", 1);
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            foreach (var (name, center, extent) in new[]
            {
                ("Galaxy", new Vector2(30, -45), new Vector2(3840, 3940)),
                ("Regional", Vector2.zero, new Vector2(1000, 820)),
                ("Local", Vector2.zero, new Vector2(140, 100))
            })
            {
                map.BenchmarkFrame(center, extent, 0);
                yield return new WaitForSecondsRealtime(.5f);
                ScreenCapture.CaptureScreenshot(prefix + "_" + name + ".png");
                yield return end;
                var samples = new List<Sample>(7000);
                var started = Time.realtimeSinceStartupAsDouble;
                var current = started;
                while (current - started < 3)
                {
                    FrameMeshes = FrameMapVertices = 0;
                    map.BenchmarkFrame(center, extent, (float)(current - started));
                    FrameTimingManager.CaptureFrameTimings();
                    yield return end;
                    bool got = FrameTimingManager.GetLatestTimings(1, timing) != 0;
                    samples.Add(new Sample(Time.unscaledDeltaTime * 1000, got ? timing[0] : default, FrameMeshes, FrameMapVertices,
                        draws.Valid ? draws.LastValue : -1, triangles.Valid ? triangles.LastValue : -1, vertices.Valid ? vertices.LastValue : -1,
                        canvas.Valid ? canvas.LastValue : -1, mapTime.Valid ? mapTime.LastValue : -1, gc.Valid ? gc.LastValue : -1));
                    current = Time.realtimeSinceStartupAsDouble;
                    yield return null;
                }
                for (int warm = 0; warm < 8; warm++) yield return end;
                int frames = 0;
                int idleMeshes = 0;
                long idleRecordedBytes = 0;
                var idleStart = Time.realtimeSinceStartupAsDouble;
                var idleBytes = GC.GetAllocatedBytesForCurrentThread();
                while (Time.realtimeSinceStartupAsDouble - idleStart < .65)
                {
                    FrameMeshes = 0;
                    yield return end;
                    idleMeshes += FrameMeshes;
                    if (gc.Valid) idleRecordedBytes += gc.LastValue;
                    frames++;
                    yield return null;
                }
                var idleAllocation = gc.Valid ? FormattableString.Invariant($"{idleRecordedBytes / (double)frames:F1} profiler B/frame") : "profiler counter unavailable";
                output.Add(name + " " + map.BenchmarkObjects() + " | " + Summarize(samples));
                output.Add(FormattableString.Invariant($"{name} idle: {frames} frames, {idleMeshes} map mesh rebuilds, {idleAllocation}, main-thread runtime counter delta {GC.GetAllocatedBytesForCurrentThread() - idleBytes} bytes."));
            }
            if (campaignMode)
            {
                map.BenchmarkShowInvasion();
                yield return new WaitForSecondsRealtime(.8f);
                ScreenCapture.CaptureScreenshot(prefix + "_Invasion.png");
                yield return end;
                map.BenchmarkNews();
                yield return new WaitForSecondsRealtime(.25f);
                ScreenCapture.CaptureScreenshot(prefix + "_News.png");
                yield return end;
                map.CloseCompany();
            }
            foreach (int date in campaignMode ? Array.Empty<int>() : new[] { 30251231, 30520501, 31521231, 30611231, 30251231, 30611231 })
            {
                timer.Restart();
                map.BenchmarkDate(date);
                while (map.BenchmarkSelectedDate != date && timer.Elapsed.TotalSeconds < 20) yield return null;
                yield return end;
                output.Add(FormattableString.Invariant($"Date {date} {timer.Elapsed.TotalMilliseconds:F2} ms, {map.BenchmarkDateDetails()}"));
            }
            timer.Restart();
            map.BenchmarkFilter();
            yield return end;
            output.Add(FormattableString.Invariant($"Filter and present {timer.Elapsed.TotalMilliseconds:F2} ms."));
            output.Add(map.BenchmarkQuery());
            if (!campaignMode)
            {
                map.Close();
                yield return end;
                timer.Restart();
                map = view.OpenBenchmarkAtlas();
                float warmWorstFrame = 0;
                while (!map.BenchmarkReady && timer.Elapsed.TotalSeconds < 20)
                {
                    yield return null;
                    warmWorstFrame = Mathf.Max(warmWorstFrame, Time.unscaledDeltaTime * 1000);
                }
                output.Add(FormattableString.Invariant($"Reopened atlas ready={map.BenchmarkReady} in {timer.Elapsed.TotalMilliseconds:F1} ms; slowest opening frame {warmWorstFrame:F1} ms; managed heap sample {GC.GetTotalMemory(false) / 1048576d:F1} MiB."));
            }
            File.WriteAllLines(prefix + ".txt", output);
            Application.Quit();
        }

        private static CampaignState BenchmarkCampaign(StrategicCatalog catalog, StrategicHistoricalEvent[] events)
        {
            var graph = new StrategicJumpGraph(catalog.Systems);
            var opening = StrategicSimulation.Open(catalog, graph, 302501, 13);
            var sim = new StrategicSimulation(opening, graph);
            sim.InitializeHistory(catalog, events);
            while (opening.Month < 302901) sim.Advance(CampaignCalendar.Add(opening.Month, 1));
            return new CampaignState
            {
                Id = new Guid("06681915-04dd-4ae3-bdc4-bc2a7d94a791"), Month = opening.Month, RandomState = 13,
                LocationSystemId = "mekhq:system:Terra", Treasury = 30_000_000, CompanyName = "Strategic campaign benchmark",
                AllegianceFactionId = LocalUnitDatabase.MercenaryFactionKey,
                Extensions = new[] { new CampaignExtension { Id = CampaignStrategic.Extension, Version = opening.Version,
                    Payload = JsonConvert.SerializeObject(opening) } }
            };
        }

        private static string Summarize(List<Sample> values)
        {
            string Stat(Func<Sample, double> get, bool zero = false)
            {
                var data = values.Select(get).Where(v => zero ? v >= 0 : v > 0).OrderBy(v => v).ToArray();
                return data.Length == 0 ? "n/a" : FormattableString.Invariant($"{data.Average():F2}/{data[(int)Math.Ceiling(data.Length * .95)-1]:F2}");
            }
            // The DX12 timing recorder can return an invalid timestamp delta much larger than the sampling window.
            int invalidGpu = values.Count(s => double.IsNaN(s.Timing.gpuFrameTime) || s.Timing.gpuFrameTime > 3000);
            return FormattableString.Invariant($"{values.Count} frames, FPS {1000 / values.Average(s => s.Frame):F1}; mean/p95 frame {Stat(s => s.Frame)}, CPU main {Stat(s => s.Timing.cpuMainThreadFrameTime)}, render {Stat(s => s.Timing.cpuRenderThreadFrameTime)}, GPU {Stat(s => s.Timing.gpuFrameTime <= 3000 ? s.Timing.gpuFrameTime : -1)} ms ({invalidGpu} invalid GPU samples); draws {Stat(s => s.Draws)}, triangles {Stat(s => s.Triangles)}, vertices {Stat(s => s.Vertices)}; map mesh rebuilds {Stat(s => s.Meshes, true)}, regenerated vertices {Stat(s => s.MapVertices, true)}; canvas {Stat(s => s.Canvas / 1e6)} ms, viewport {Stat(s => s.Viewport / 1e6)} ms, GC {Stat(s => s.Gc, true)} B/frame.");
        }

        private readonly struct Sample
        {
            internal readonly float Frame;
            internal readonly FrameTiming Timing;
            internal readonly int Meshes, MapVertices;
            internal readonly long Draws, Triangles, Vertices, Canvas, Viewport, Gc;
            internal Sample(float frame, FrameTiming timing, int meshes, int mapVertices, long draws, long triangles,
                long vertices, long canvas, long viewport, long gc) =>
                (Frame,Timing,Meshes,MapVertices,Draws,Triangles,Vertices,Canvas,Viewport,Gc) =
                (frame,timing,meshes,mapVertices,draws,triangles,vertices,canvas,viewport,gc);
        }
    }

    public sealed partial class BattlefieldView
    {
        internal StrategicMapView OpenBenchmarkAtlas(CampaignState campaign = null, System.Threading.Tasks.Task<StrategicAtlas> atlas = null)
            => hud.OpenBenchmarkAtlas(campaign, atlas);
    }

    internal sealed partial class PrototypeHud
    {
        internal StrategicMapView OpenBenchmarkAtlas(CampaignState campaign, System.Threading.Tasks.Task<StrategicAtlas> atlas)
        {
            OpenStrategicMap(campaign, atlas);
            return strategicMap;
        }
    }

    internal sealed partial class StrategicMapView
    {
        internal bool BenchmarkReady => snapshot != null && graph != null && (campaign == null || military != null && snapshotMilitaryRevision >= 0);
        internal void BenchmarkShowInvasion()
        {
            var invasion = military?.Invasions.OrderByDescending(row => row.Force).FirstOrDefault();
            if (invasion == null) return;
            mode = StrategicMapMode.Military;
            modeCaption.text = "Military";
            CloseCompany();
            detailedNews = true;
            RefreshHeadquarters();
            RefreshTerritory();
            RefreshWarOverlay();
            var target = atlas.Systems[invasion.Target];
            Select(target);
            focus = goal = WorldPoint(target);
            zoom = desiredZoom = 9;
        }
        internal void BenchmarkNews() => ShowCompany(CompanyPage.News);
        internal int BenchmarkSelectedDate => snapshot?.Date ?? 0;
        internal double BenchmarkCatalogMilliseconds => atlas == null ? 0 : StrategicAtlasCache.For(atlas).CatalogLoadMilliseconds;
        internal void BenchmarkDate(int value) => ApplyDate(value);
        internal void BenchmarkFrame(Vector2 center, Vector2 extent, float time)
        {
            var rect = viewport.rect.size - Vector2.one * 32;
            var scale = Mathf.Min(rect.x / extent.x, rect.y / extent.y);
            focus = goal = center + new Vector2(Mathf.Sin(time * 1.4f) * extent.x * .11f, Mathf.Sin(time * .83f) * extent.y * .11f);
            zoom = desiredZoom = scale * (1 + Mathf.Sin(time * 1.9f) * .16f);
        }

        internal string BenchmarkObjects() =>
            $"atlas UI objects={root.GetComponentsInChildren<Transform>(true).Length}, TMP UI visible={root.GetComponentsInChildren<TMPro.TMP_Text>().Length}, {renderer.Counts}";
        internal string BenchmarkDateDetails() => FormattableString.Invariant(
            $"ownership={snapshot.Ownership.Count} in {snapshot.OwnershipMilliseconds:F2} ms, display cells={snapshot.Territory.Count} in {snapshot.TerritoryMilliseconds:F2} ms");
        internal void BenchmarkFilter() => Constraint("faction", "DC");

        internal string BenchmarkQuery()
        {
            var start = Stopwatch.StartNew();
            for (var i = 0; i < 2000; i++) geometry.Occupied.TryGetValue(geometry.Cell(i % 301 - 150, i % 191 - 95), out _);
            var pick = start.Elapsed.TotalMilliseconds / 2000;
            start.Restart();
            var from = atlas.Search("Terra", 1).First();
            var to = atlas.Search("Canopus IV", 1).First();
            var searchMs = start.Elapsed.TotalMilliseconds;
            start.Restart();
            var result = graph.Find(from.Id, to.Id, Navigable);
            return FormattableString.Invariant($"Hex+lookup {pick:F5} ms, two searches {searchMs:F3} ms, route {start.Elapsed.TotalMilliseconds:F3} ms ({result?.Jumps} jumps, {result?.Distance:F3} LY).");
        }
    }
}
