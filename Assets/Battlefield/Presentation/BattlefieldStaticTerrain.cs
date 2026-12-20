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
        private ParallaxTerrainLibrary parallaxLibrary;
        private readonly Dictionary<string, Material> parallaxSources = new();
        private readonly Dictionary<string, Material> parallaxMaterials = new();
        private readonly Dictionary<string, Material[]> parallaxPairs = new();
        internal bool StaticTerrainInstalled => parallaxLibrary != null;
        internal const string StaticTerrainShowcaseFlag = "--static-terrain-showcase";
        private const string StaticTerrainBenchmarkFlag = "--benchmark-static-terrain";

        private void ConfigureStaticTerrain()
        {
            if (!StaticTerrainInstalled) return;
            foreach (var source in parallaxLibrary.materials) parallaxSources.Add(source.id, source.material);
            hud.ConfigureStaticTerrain(ShowStaticTerrain);
        }

        internal static string SurfaceId(string terrain, int depth, bool desert = false, bool rapids = false) => terrain switch
        {
            "clear" when desert => "Sand",
            "clear" => "Grass",
            "woods" or "light-woods" => "WoodsLight",
            "heavy-woods" => "WoodsHeavy",
            "ultra-woods" => "WoodsUltra",
            "light-jungle" => "JungleLight",
            "heavy-jungle" => "JungleHeavy",
            "ultra-jungle" => "JungleUltra",
            "rough" => "Rough",
            "ultra-rough" or "crater" => "UltraRough",
            "paved" => "Paved",
            "rubble" => "Rubble",
            "ultra-rubble" => "UltraRubble",
            "planted-fields" => "PlantedFields",
            "ice" => "FrozenSolid",
            "thin-ice" => "Ice",
            "snow" => "DeepSnow",
            "mud" => "Mud",
            "swamp" => "Swamp",
            "quicksand" => "Quicksand",
            "tundra" => "Tundra",
            "sand" => "Sand",
            "magma-crust" => "MagmaCrust",
            "magma-liquid" => "MagmaLiquid",
            "gravel" => "GravelPiles",
            "rails" => "RailGround",
            "water" when rapids => "Rapids",
            "water" when depth == 0 => "Water",
            "water" when depth <= 2 => "WaterShallow",
            "water" when depth < 6 => "Water",
            "water" when depth < 11 => "WaterDeep",
            "water" => "WaterExtreme",
            _ => null
        };

        private static string WallId(string surface) => surface switch
        {
            "Sand" or "Quicksand" => "SandWall",
            "DeepSnow" or "Ice" or "FrozenSolid" => "SnowWall",
            "Rough" or "UltraRough" or "Rubble" or "UltraRubble" or "GravelPiles" or "Paved" or
                "RailGround" or "MagmaCrust" or "MagmaLiquid" => "RockWall",
            _ => "EarthWall"
        };

        private Material ParallaxMaterial(string id)
        {
            if (parallaxMaterials.TryGetValue(id, out var material)) return material;
            material = new Material(Resources.Load<Shader>("StaticTerrainSurface")) { name = "Terrain " + id, enableInstancing = true };
            SetParallaxMaps(material, id);
            material.SetFloat("_Wall", parallaxSources[id].GetFloat("_Wall"));
            material.SetTexture("_Border", border);
            parallaxMaterials.Add(id, material);
            return material;
        }

        private void SetTerrainMaterials(MeshRenderer renderer, Hex hex, Tile tile)
        {
            string id = SurfaceId(tile.TerrainId, tile.WaterDepth, fixture == BattlefieldFixture.StaticTerrainShowcase &&
                hex.ToOffset().Column >= 37, tile.RapidsFlow.HasValue);
            if (!StaticTerrainInstalled || id == null)
            {
                renderer.sharedMaterial = materials[tile.TerrainId];
                return;
            }
            if (!parallaxPairs.TryGetValue(id, out var pair))
                parallaxPairs.Add(id, pair = new[] { ParallaxMaterial(id), ParallaxMaterial(WallId(id)) });
            renderer.sharedMaterials = pair;
            if (renderer == selectedRenderer)
            {
                selectedTerrainOriginal = pair[0];
                renderer.sharedMaterial = highlight;
            }
        }

        private void SetParallaxMaps(Material target, string id)
        {
            if (!parallaxSources.TryGetValue(id, out var source)) return;
            target.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
            target.SetTexture("_NormalMap", source.GetTexture("_NormalMap"));
            target.SetTexture("_HeightMap", source.GetTexture("_HeightMap"));
            target.SetFloat("_Tiling", source.GetFloat("_Tiling") / Mathf.Sqrt(3f));
            target.SetFloat("_NormalStrength", source.GetFloat("_NormalStrength"));
            target.SetFloat("_ParallaxDepth", settings?.parallax == false ? 0 : source.GetFloat("_ParallaxDepth"));
        }

        private void DisposeStaticTerrain()
        {
            foreach (var material in parallaxMaterials.Values) Destroy(material);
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
            Debug.Log($"PARALLAX_CONFIG {Screen.width}x{Screen.height}; {SystemInfo.graphicsDeviceName}; {SystemInfo.graphicsDeviceType}; " +
                $"hexes={map.Width * map.Height}, scatter=disabled");
            var end = new WaitForEndOfFrame();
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
                "PARALLAX_RESULT fps={0:F1} ms={1:F2} draws={2:F0} triangles={3:F0} frames={4}",
                frames / elapsed, 1000 * elapsed / frames, drawTotal / frames, triangleTotal / frames, frames));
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
