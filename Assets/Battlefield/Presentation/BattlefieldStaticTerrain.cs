using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private StaticTerrainAssets staticTerrain;
        private Material meadowSurface, roughSurface, sandSurface;
        private StaticMeadowView meadowView;
        internal bool StaticTerrainInstalled => staticTerrain != null;
        internal const string StaticTerrainShowcaseFlag = "--static-terrain-showcase";
        private const string StaticTerrainBenchmarkFlag = "--benchmark-static-terrain";
        private static readonly float StaticTiling = 1f / (4.5f * Mathf.Sqrt(3));

        private void ConfigureStaticTerrain()
        {
            staticTerrain = Resources.Load<StaticTerrainAssets>(StaticTerrainAssets.ResourceKey);
            if (staticTerrain == null) return;
            meadowSurface = CreateStaticSurface(staticTerrain.Grass);
            roughSurface = CreateStaticSurface(staticTerrain.Rough);
            sandSurface = CreateStaticSurface(staticTerrain.Desert);
            hud.ConfigureStaticTerrain(ShowStaticTerrain);
        }

        private Material CreateStaticSurface(Texture2D texture)
        {
            var material = new Material(Resources.Load<Shader>("StaticTerrainSurface")) { enableInstancing = true };
            material.SetTexture("_BaseMap", texture);
            material.SetTexture("_Border", border);
            material.SetFloat("_Tiling", StaticTiling);
            return material;
        }

        private Material TerrainSurface(Hex hex, Tile tile)
        {
            if (staticTerrain != null)
            {
                if (tile.TerrainId == "rough") return roughSurface;
                if (tile.TerrainId == "clear")
                    return StaticMeadowView.Desert(fixture == BattlefieldFixture.StaticTerrainShowcase, hex) ? sandSurface : meadowSurface;
            }
            return materials[tile.TerrainId];
        }

        private void ApplyWaterPattern(Material material)
        {
            if (staticTerrain == null) return;
            material.SetTexture("_SurfacePattern", staticTerrain.Water);
            material.SetFloat("_PatternTiling", StaticTiling);
            material.SetFloat("_PatternStrength", .26f);
        }

        private void CreateMeadow()
        {
            meadowView = null;
            if (staticTerrain?.MeadowPrefab == null) return;
            var objectView = Instantiate(staticTerrain.MeadowPrefab, terrainRoot.transform);
            var renderer = objectView.GetComponent("StaticMeadowRenderer") as Behaviour;
            if (renderer == null) { Destroy(objectView); return; }
            meadowView = objectView.AddComponent<StaticMeadowView>();
            var roads = new HashSet<Hex>(streetLayout.Keys);
            foreach (var approach in approachRenderers.Keys) roads.Add(approach.Access.Approach);
            meadowView.Bind(renderer, map, transform, fixture == BattlefieldFixture.StaticTerrainShowcase, roads);
        }

        private void DisposeStaticTerrain()
        {
            if (meadowSurface != null) Destroy(meadowSurface);
            if (roughSurface != null) Destroy(roughSurface);
            if (sandSurface != null) Destroy(sandSurface);
        }

        internal void ShowStaticTerrain() => ShowMap(MapSize.Large, 0, scenario: BattlefieldFixture.StaticTerrainShowcase);

        private static BattlefieldMap StaticTerrainFixture(BattlefieldEnvironment normal) =>
            BattlefieldMap.Create(MapSize.Large, hex =>
            {
                var (column, row) = hex.ToOffset();
                int bank = 20 + (row - 8) / 4;
                if (column >= bank && column < bank + 5) return new Tile("water", -1 - (column - bank) / 2);
                if (column >= 29 && column <= 35 || column is >= 8 and <= 12 && row is >= 8 and <= 11)
                    return new Tile("rough", column is >= 32 and <= 34 && row is >= 6 and <= 11 ? 1 : 0);
                return new Tile("clear", column is >= 4 and <= 8 && row is >= 4 and <= 6 ? 1 : 0);
            }, normal);

        private void StartStaticTerrainCommand()
        {
            if (Application.isEditor || !StaticTerrainInstalled) return;
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, StaticTerrainBenchmarkFlag) >= 0) StartCoroutine(MeasureStaticTerrain());
            else if (Array.IndexOf(args, StaticTerrainShowcaseFlag) >= 0) ShowStaticTerrain();
        }

        private IEnumerator MeasureStaticTerrain()
        {
            int previousVSync = QualitySettings.vSyncCount, previousLimit = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            ShowStaticTerrain();
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            Debug.Log($"STATIC_CONFIG {Screen.width}x{Screen.height}; {SystemInfo.graphicsDeviceName}; {SystemInfo.graphicsDeviceType}; " +
                $"hexes={map.Width * map.Height}, clumps={meadowView?.Instances}, batches={meadowView?.Batches}");
            var end = new WaitForEndOfFrame();
            foreach (bool grass in new[] { false, true })
            {
                meadowView?.ShowGrass(grass);
                yield return new WaitForSecondsRealtime(1.5f);
                double elapsed = 0, drawTotal = 0, triangleTotal = 0;
                int frames = 0;
                while (elapsed < 4)
                {
                    yield return end;
                    elapsed += Time.unscaledDeltaTime;
                    drawTotal += draws.Valid ? draws.LastValue : 0;
                    triangleTotal += triangles.Valid ? triangles.LastValue : 0;
                    frames++;
                }
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "STATIC_RESULT grass={0} fps={1:F1} ms={2:F2} draws={3:F0} triangles={4:F0} frames={5}",
                    grass, frames / elapsed, 1000 * elapsed / frames, drawTotal / frames, triangleTotal / frames, frames));
            }
            QualitySettings.vSyncCount = previousVSync;
            Application.targetFrameRate = previousLimit;
            Application.Quit();
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Action showStaticTerrain;
        internal void ConfigureStaticTerrain(Action show) => showStaticTerrain = show;
    }
}
