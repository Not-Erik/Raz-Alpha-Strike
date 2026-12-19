using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    internal sealed class MapEditorThumbs : MonoBehaviour
    {
        private const int Layer = 29, Size = 96;
        private readonly Dictionary<string, Texture2D> images = new();
        private readonly HashSet<string> queued = new();
        private readonly Queue<MapEditorAsset> pending = new();
        private Camera camera;
        private Light lightSource;
        private RenderTexture target;
        private Transform stage;
        internal System.Action Changed;

        internal Texture Get(MapEditorAsset asset)
        {
            if (asset == null) return Texture2D.blackTexture;
            if (images.TryGetValue(asset.Id, out var image)) return image;
            if (asset.Prefab == null)
            {
                image = Surface(asset.Color, asset.Kind);
                images.Add(asset.Id, image);
                return image;
            }
            if (queued.Add(asset.Id)) pending.Enqueue(asset);
            return Texture2D.blackTexture;
        }

        private void LateUpdate()
        {
            if (pending.Count == 0) return;
            var asset = pending.Dequeue();
            images[asset.Id] = Render(asset.Prefab) ?? Surface(asset.Color, asset.Kind);
            Changed?.Invoke();
        }

        internal static void PrepareVisual(GameObject model, int layer, Material overrideMaterial = null)
        {
            foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
            foreach (var group in model.GetComponentsInChildren<LODGroup>(true)) group.ForceLOD(0);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var source in model.GetComponentsInChildren<Light>(true)) source.enabled = false;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (overrideMaterial == null) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++) slots[i] = overrideMaterial;
                renderer.sharedMaterials = slots;
            }
        }

        private Texture2D Render(RazgrizTerrainCatalog.Entry entry)
        {
            EnsureStage();
            var model = Instantiate(entry.prefab, stage);
            PrepareVisual(model, Layer);
            bool found = false;
            Bounds box = default;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!found) { box = renderer.bounds; found = true; }
                else box.Encapsulate(renderer.bounds);
            }
            try
            {
                if (!found || box.size.sqrMagnitude < .00001f) return null;
                float radius = box.extents.magnitude;
                camera.transform.position = box.center + new Vector3(1.4f, 1.7f, -2.1f) * radius;
                camera.transform.LookAt(box.center);
                camera.orthographicSize = radius * .94f;
                camera.nearClipPlane = Mathf.Max(.001f, radius * .1f);
                camera.farClipPlane = radius * 8;
                var previous = RenderTexture.active;
                try
                {
                    lightSource.enabled = true;
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    if (!RenderPipeline.SupportsRenderRequest(camera, request)) return null;
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    RenderTexture.active = target;
                    var image = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    image.Apply(false, true);
                    return image;
                }
                finally { lightSource.enabled = false; RenderTexture.active = previous; }
            }
            finally { model.SetActive(false); Destroy(model); }
        }

        private void EnsureStage()
        {
            if (stage != null) return;
            stage = new GameObject("Map thumbnail stage").transform;
            stage.position = new Vector3(-5000, -5000, -5000);
            camera = new GameObject("Map thumbnail camera").AddComponent<Camera>();
            camera.transform.SetParent(stage, false);
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = HudWidgets.Background;
            camera.orthographic = true;
            camera.allowHDR = false;
            camera.cullingMask = 1 << Layer;
            target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            lightSource = new GameObject("Map thumbnail light").AddComponent<Light>();
            lightSource.transform.SetParent(stage, false);
            lightSource.transform.rotation = Quaternion.Euler(51, -29, 0);
            lightSource.type = LightType.Directional;
            lightSource.intensity = 1.5f;
            lightSource.cullingMask = 1 << Layer;
            lightSource.shadows = LightShadows.None;
            lightSource.enabled = false;
        }

        private static Texture2D Surface(Color hue, EditorAssetKind kind)
        {
            const int side = 56;
            var result = new Texture2D(side, side, TextureFormat.RGBA32, false);
            var colors = new Color32[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float dx = Mathf.Abs(x - 27.5f), dy = Mathf.Abs(y - 27.5f);
                bool inside = dy < 20 && dx * .866f + dy * .5f < 21;
                Color color = HudWidgets.Background;
                if (inside)
                {
                    float shade = x > 28 ? 1.12f : .88f;
                    bool center = dx < 12 && dy < (kind == EditorAssetKind.Road ? 4 : 10);
                    color = hue * (center ? shade + .2f : shade);
                    color.a = 1;
                }
                colors[y * side + x] = color;
            }
            result.SetPixels32(colors);
            result.Apply(false, true);
            return result;
        }

        private void OnDestroy()
        {
            foreach (var image in images.Values) Destroy(image);
            if (target != null) { target.Release(); Destroy(target); }
            if (stage != null) Destroy(stage.gameObject);
        }
    }
}
