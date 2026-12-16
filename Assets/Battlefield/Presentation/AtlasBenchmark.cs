using System.Collections;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class AtlasBenchmark : MonoBehaviour
    {
        internal const string Flag = "--benchmark-atlas";

        public static void RunInPlayMode()
        {
            var view = FindAnyObjectByType<BattlefieldView>();
            if (!Application.isPlaying || view == null)
                throw new System.InvalidOperationException("Enter Battlefield Play Mode first.");
            if (view.GetComponent<AtlasBenchmark>() != null)
                throw new System.InvalidOperationException("A benchmark is already running.");
            var runner = view.gameObject.AddComponent<AtlasBenchmark>();
            runner.StartCoroutine(runner.Measure(view));
        }

        internal IEnumerator Measure(BattlefieldView view)
        {
            if (!view.HasPrivateModels)
            {
                Debug.LogError("Atlas benchmark requires the four imported private meshes.");
                if (!Application.isEditor) Application.Quit(1);
                Destroy(this);
                yield break;
            }

            int previousVSync = QualitySettings.vSyncCount;
            int previousTarget = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            Debug.Log($"ATLAS_CONFIG {Screen.width}x{Screen.height} | {SystemInfo.processorType} | " +
                $"{SystemInfo.graphicsDeviceName} | {SystemInfo.graphicsDeviceType} | " +
                $"{QualitySettings.names[QualitySettings.GetQualityLevel()]} | lodBias={QualitySettings.lodBias} | " +
                (Application.isEditor ? "Editor Game view, UnityStats" : "Windows player, ProfilerRecorder"));
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var frameEnd = new WaitForEndOfFrame();
            foreach (int count in new[] { 20, 40, 60, 100 })
            {
                view.ShowBenchmark(count);
                yield return new WaitForSecondsRealtime(1.5f);
                int visible = view.CountVisibleUnits();
                double elapsed = 0, drawTotal = 0, triangleTotal = 0;
                int frames = 0;
                while (elapsed < 3)
                {
                    yield return frameEnd;
                    elapsed += Time.unscaledDeltaTime;
                    #if UNITY_EDITOR
                    drawTotal += UnityEditor.UnityStats.drawCalls;
                    triangleTotal += UnityEditor.UnityStats.triangles;
                    #else
                    drawTotal += draws.Valid ? draws.LastValue : 0;
                    triangleTotal += triangles.Valid ? triangles.LastValue : 0;
                    #endif
                    frames++;
                }
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "ATLAS_RESULT units={0} inFrustum={1} fps={2:F1} ms={3:F2} triangles={4} draws={5} frames={6}",
                    count, visible, frames / elapsed, elapsed * 1000 / frames,
                    triangleTotal > 0 ? (triangleTotal / frames).ToString("F0", CultureInfo.InvariantCulture) : "n/a",
                    drawTotal > 0 ? (drawTotal / frames).ToString("F0", CultureInfo.InvariantCulture) : "n/a", frames));
            }
            QualitySettings.vSyncCount = previousVSync;
            Application.targetFrameRate = previousTarget;
            if (!Application.isEditor) Application.Quit();
            Destroy(this);
        }
    }
}
