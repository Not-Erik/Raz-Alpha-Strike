using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    internal static class MiniatureRegionSheets
    {
        private const int Size = 160;
        private const int Layer = 31;
        private static readonly Vector3[] Views = { Vector3.forward, Vector3.back, Vector3.right };
        private static readonly string[][] Palettes =
        {
            new[] { "#AF4632", "#FFAD51", "#F2DB98", "#72D9FB", "#4E5363", "#262733", "#DBC1A0" },
            new[] { "#326FA7", "#3FCFB3", "#D3F3FF", "#FA9C56", "#7B598C", "#333542", "#E2A9D8" },
            new[] { "#657C46", "#C4BF78", "#F5EFE0", "#70CDED", "#583A2E", "#242B28", "#C46843" }
        };

        internal static bool[] Render(GameObject prefab, MechPaintCatalog.Entry entry, Texture2D mask, string output, int index)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var shader = Shader.Find("AlphaStrike/BattleMech Cel");
            var material = new Material(shader);
            var palette = new Texture2D(MechRegionDocument.Definitions.Length, 2, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            var read = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            var sheet = new Texture2D(Size * 3, Size * Palettes.Length, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var instance = (GameObject)Object.Instantiate(prefab, scene);
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, entry.VisualYaw, 0));
                var lodGroup = instance.GetComponent<LODGroup>();
                var levels = lodGroup.GetLODs();
                if (levels.SelectMany(level => level.renderers).Any(renderer =>
                    renderer.GetComponent<MeshFilter>()?.sharedMesh == null))
                    throw new InvalidDataException("A render LOD is missing its mesh.");
                foreach (var renderer in levels.SelectMany(level => level.renderers))
                {
                    renderer.gameObject.layer = Layer;
                    renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                }
                var bounds = levels[0].renderers[0].bounds;
                foreach (var renderer in levels.SelectMany(level => level.renderers)) bounds.Encapsulate(renderer.bounds);
                var cameraObject = NewObject("Region contact sheet camera");
                var camera = cameraObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.cullingMask = 1 << Layer;
                camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.08f, .08f, .09f);
                camera.orthographic = true;
                float radius = bounds.extents.magnitude;
                camera.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x, bounds.extents.z) * 1.24f;
                camera.nearClipPlane = radius * .1f;
                camera.farClipPlane = radius * 10;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                var light = NewObject("Region contact sheet light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.cullingMask = camera.cullingMask;
                light.intensity = 1.45f;
                light.shadows = LightShadows.None;
                material.SetShaderPassEnabled("SRPDefaultUnlit", false);
                material.SetTexture("_AOMap", Resources.Load<Texture2D>(entry.AssetFolder + "/AO"));
                material.SetTexture("_RegionIdMap", mask);
                material.SetTexture("_RegionPalette", palette);
                material.SetFloat("_RegionsEnabled", 1);

                var valid = new bool[3];
                for (int lod = 0; lod < levels.Length; lod++)
                {
                    lodGroup.ForceLOD(lod);
                    Color32[] first = null;
                    int palettes = lod == 0 ? Palettes.Length : 2;
                    for (int row = 0; row < palettes; row++)
                    {
                        for (int id = 1; id < MechRegionDocument.Definitions.Length; id++)
                        {
                            ColorUtility.TryParseHtmlString(Palettes[row][id - 1], out var color);
                            palette.SetPixel(id, 0, color);
                        }
                        palette.Apply(false);
                        int angles = lod == 0 ? Views.Length : 1;
                        for (int view = 0; view < angles; view++)
                        {
                            var direction = Views[view] + Vector3.up * .18f;
                            camera.transform.position = bounds.center + direction * (radius * 3);
                            camera.transform.LookAt(bounds.center);
                            light.transform.rotation = camera.transform.rotation * Quaternion.Euler(23, -32, 0);
                            var pixels = Capture(camera);
                            if (lod == 0) sheet.SetPixels32(view * Size, (palettes - row - 1) * Size, Size, Size, pixels);
                            if (view != 0) continue;
                            if (row == 0) first = pixels;
                            else if (row == 1) valid[lod] = DifferentPixels(first, pixels) > Size * Size / 100;
                        }
                    }
                }
                string folder = Path.Combine(output, "Views");
                Directory.CreateDirectory(folder);
                sheet.Apply(false);
                File.WriteAllBytes(Path.Combine(folder, $"View-{index:D3}.png"), sheet.EncodeToPNG());
                return valid;

                GameObject NewObject(string name)
                {
                    var obj = new GameObject(name);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj, scene);
                    return obj;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                EditorSceneManager.ClosePreviewScene(scene);
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(read);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(palette);
                Object.DestroyImmediate(material);
            }

            Color32[] Capture(Camera camera)
            {
                camera.Render();
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                return read.GetPixels32();
            }
        }

        private static int DifferentPixels(Color32[] first, Color32[] next)
        {
            int changed = 0;
            for (int i = 0; i < first.Length; i++)
                if (Math.Abs(first[i].r - next[i].r) + Math.Abs(first[i].g - next[i].g) +
                    Math.Abs(first[i].b - next[i].b) > 24) changed++;
            return changed;
        }
    }
}
