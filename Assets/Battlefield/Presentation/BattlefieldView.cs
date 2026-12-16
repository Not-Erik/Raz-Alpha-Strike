using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlphaStrike.Battlefield
{
    public sealed class BattlefieldView : MonoBehaviour
    {
        [SerializeField] private TextAsset terrainCatalog;
        [SerializeField] private Shader terrainShader;
        [SerializeField] private Camera viewCamera;

        [Serializable] private sealed class Catalog { public Terrain[] terrains; }
        [Serializable] private sealed class Terrain
        {
            public string id;
            public string label;
            public float[] color;
        }

        private readonly Dictionary<string, Terrain> terrains = new();
        private readonly Dictionary<string, Material> materials = new();
        private Mesh mesh;
        private Texture2D border;
        private Material highlight;
        private BattlefieldMap map;
        private GameObject terrainRoot;
        private PrototypeHud hud;
        private Bounds bounds;
        private Vector3 focus;
        private float yaw, tilt = 55f, zoom;
        private Hex? selected;
        private MeshRenderer selectedRenderer;
        private const float ElevationStep = 0.36f;
        private const int TerrainLayer = 0;

        private void Awake()
        {
            mesh = HexGeometry.CreateMesh();
            border = HexGeometry.BakeBorder();
            foreach (var entry in JsonUtility.FromJson<Catalog>(terrainCatalog.text).terrains)
            {
                terrains.Add(entry.id, entry);
                materials.Add(entry.id, CreateMaterial(new Color(entry.color[0], entry.color[1], entry.color[2])));
            }
            highlight = CreateMaterial(PrototypeHud.Amber);
            hud = PrototypeHud.Create(transform, ShowMap);
            ShowMap(MapSize.Small);
        }

        private Material CreateMaterial(Color color)
        {
            var material = new Material(terrainShader) { enableInstancing = true };
            material.SetTexture("_BaseMap", border);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.08f);
            return material;
        }

        private void ShowMap(MapSize size)
        {
            if (terrainRoot != null)
            {
                terrainRoot.SetActive(false);
                Destroy(terrainRoot);
            }
            map = BattlefieldMap.CreateFixture(size);
            selected = null;
            selectedRenderer = null;
            hud.ShowSize(size, map.Count);
            hud.Inspect(null, null);
            terrainRoot = new GameObject("Terrain");
            terrainRoot.transform.SetParent(transform, false);
            const float baseHeight = -1.1f;
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                var tile = map[hex];
                var (x, z) = hex.ToPlane();
                var cell = new GameObject($"Hex {column},{row}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                cell.layer = TerrainLayer;
                cell.transform.SetParent(terrainRoot.transform, false);
                var top = new Vector3((float)x, tile.Elevation * ElevationStep, (float)z);
                cell.transform.localPosition = top;
                cell.transform.localScale = new Vector3(1, top.y - baseHeight, 1);
                cell.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = cell.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[tile.TerrainId];
                cell.GetComponent<MeshCollider>().sharedMesh = mesh;
                if (row == 0 && column == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
            }
            FocusMap();
            UpdateCamera();
        }

        private void FocusMap()
        {
            focus = bounds.center;
            zoom = FitSize();
        }

        private float FitSize() => bounds.extents.magnitude * 1.08f / Mathf.Min(viewCamera.aspect, 1f);

        private void Update()
        {
            Vector2 pan = Vector2.zero;
            float orbit = 0, pitch = 0, scroll = 0;
            var keys = Keyboard.current;
            if (keys != null)
            {
                pan.x = Axis(keys.dKey.isPressed || keys.rightArrowKey.isPressed, keys.aKey.isPressed || keys.leftArrowKey.isPressed);
                pan.y = Axis(keys.wKey.isPressed || keys.upArrowKey.isPressed, keys.sKey.isPressed || keys.downArrowKey.isPressed);
                orbit = Axis(keys.eKey.isPressed, keys.qKey.isPressed) * 90 * Time.unscaledDeltaTime;
                if (keys.fKey.wasPressedThisFrame) FocusMap();
            }
            var mouse = Mouse.current;
            if (mouse != null && !hud.Contains(mouse.position.ReadValue()))
            {
                var delta = mouse.delta.ReadValue();
                if (mouse.rightButton.isPressed) { orbit += delta.x * 0.25f; pitch -= delta.y * 0.2f; }
                if (mouse.middleButton.isPressed)
                    pan -= delta * (2 * zoom / Mathf.Max(1, Screen.height)) / Mathf.Max(0.001f, zoom * Time.unscaledDeltaTime);
                scroll = Mathf.Clamp(mouse.scroll.y.ReadValue(), -3f, 3f);
            }
            MoveCamera(pan, orbit, pitch, scroll);
            var pointer = Pointer.current;
            if (pointer == null) return;
            Vector2 position = pointer.position.ReadValue();
            bool overUi = hud.Contains(position);
            var hovered = overUi ? null : Pick(position, out _);
            if (!overUi && pointer.press.wasPressedThisFrame)
            {
                selected = Pick(position, out var renderer);
                if (selectedRenderer != null)
                {
                    var oldPosition = selectedRenderer.transform.localPosition;
                    selectedRenderer.sharedMaterial = materials[map[Hex.FromPlane(oldPosition.x, oldPosition.z)].TerrainId];
                }
                selectedRenderer = renderer;
                if (renderer != null) renderer.sharedMaterial = highlight;
            }
            hud.Inspect(Describe(hovered), Describe(selected));
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void MoveCamera(Vector2 pan, float orbit, float pitch, float scroll)
        {
            yaw = Mathf.Repeat(yaw + orbit, 360);
            tilt = Mathf.Clamp(tilt + pitch, 25, 85);
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-scroll * 0.08f), 3f, FitSize() * 1.3f);
            focus += Quaternion.Euler(0, yaw, 0) * new Vector3(pan.x, 0, pan.y) * (zoom * Time.unscaledDeltaTime);
            focus.x = Mathf.Clamp(focus.x, bounds.min.x, bounds.max.x);
            focus.z = Mathf.Clamp(focus.z, bounds.min.z, bounds.max.z);
            UpdateCamera();
        }

        private void UpdateCamera()
        {
            var rotation = Quaternion.Euler(tilt, yaw, 0);
            float distance = bounds.size.magnitude + 8;
            viewCamera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
            viewCamera.orthographicSize = zoom;
            viewCamera.farClipPlane = distance * 3;
        }

        private Hex? Pick(Vector2 position, out MeshRenderer renderer)
        {
            renderer = null;
            // Only columns have colliders in the battlefield scene.
            if (!Physics.Raycast(viewCamera.ScreenPointToRay(position), out var hit,
                viewCamera.farClipPlane, 1 << TerrainLayer)) return null;
            if (hit.transform.parent != terrainRoot.transform) return null;
            renderer = hit.transform.GetComponent<MeshRenderer>();
            var center = hit.transform.localPosition;
            return Hex.FromPlane(center.x, center.z);
        }

        private string Describe(Hex? hex)
        {
            if (!hex.HasValue) return null;
            var tile = map[hex.Value];
            var (column, row) = hex.Value.ToOffset();
            return $"{terrains[tile.TerrainId].label}  ({column}, {row})  Elev. {tile.Elevation}";
        }

        private void OnDestroy()
        {
            foreach (var material in materials.Values) Destroy(material);
            Destroy(highlight);
            Destroy(mesh);
            Destroy(border);
        }
    }
}
