using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    internal sealed class MapEditorPreviewRender : MonoBehaviour
    {
        private const int IgnoreRaycasts = 2;
        private static readonly Color Amber = new Color32(0xD4, 0xA3, 0x4F, 255);
        private static readonly Color Red = new Color32(0xEF, 0x62, 0x62, 255);
        private readonly List<Vector3> vertices = new();
        private readonly List<int> indices = new();
        private readonly List<Color32> colors = new();
        private GameObject root, ghost;
        private GameObject priorPrefab, priorExtension;
        private bool priorProxy;
        private Material border, transparent;
        private Mesh mesh;

        internal void Hide()
        {
            if (root != null) root.SetActive(false);
        }

        internal void Draw(Transform host, BattlefieldMap board, IReadOnlyCollection<Hex> cells, Hex? anchor, bool legal,
            GameObject prefab, Vector3 position, Quaternion rotation, Vector3 scale, bool proxy,
            GameObject extension, float extensionHeight, Shader ghostShader, Color? overrideColor = null)
        {
            Ensure(host, ghostShader);
            root.SetActive(true);
            var color = overrideColor ?? (legal ? Amber : Red);
            transparent.SetColor("_BaseColor", new Color(color.r, color.g, color.b, .38f));
            vertices.Clear();
            indices.Clear();
            foreach (var cell in cells)
                if (board.Contains(cell))
                    HexBorder(cell, anchor is { } a && cell.Equals(a) ? .045f : .026f, 0);
            if (anchor is { } point && board.Contains(point))
                HexBorder(point, .025f, .08f);
            mesh.Clear(false);
            mesh.SetVertices(vertices);
            colors.Clear();
            for (int i = 0; i < vertices.Count; i++) colors.Add(color);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            if (prefab != priorPrefab || extension != priorExtension || ghost == null || priorProxy != proxy)
            {
                if (ghost != null) { ghost.SetActive(false); Destroy(ghost); }
                priorPrefab = prefab;
                priorExtension = extension;
                priorProxy = proxy;
                if (prefab != null) ghost = Instantiate(prefab, root.transform, false);
                else if (proxy)
                {
                    ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    ghost.transform.SetParent(root.transform, false);
                }
                else ghost = null;
                if (ghost != null)
                {
                    ghost.name = "Map placement ghost";
                    if (extension != null)
                    {
                        var upper = Instantiate(extension, ghost.transform, false);
                        upper.transform.localPosition = Vector3.up * extensionHeight;
                        upper.transform.localRotation = Quaternion.identity;
                    }
                    MapEditorThumbs.PrepareVisual(ghost, IgnoreRaycasts, transparent);
                }
            }
            if (ghost != null)
            {
                ghost.transform.SetLocalPositionAndRotation(position, rotation);
                ghost.transform.localScale = scale;
            }

            void HexBorder(Hex hex, float line, float inset)
            {
                var (x, z) = hex.ToPlane();
                var tile = board[hex];
                int height = Mathf.Max(tile.SurfaceElevation + tile.BuildingHeight, board.LiveBridgeAt(hex)?.DeckLevel ?? int.MinValue);
                var center = new Vector3((float)x, height * BattlefieldView.ElevationStep + .035f, (float)z);
                for (int side = 0; side < 6; side++)
                {
                    var a = Corner(side);
                    var b = Corner(side + 1);
                    int at = vertices.Count;
                    vertices.Add(center + a * (1 - inset));
                    vertices.Add(center + b * (1 - inset));
                    vertices.Add(center + b * (1 - inset - line));
                    vertices.Add(center + a * (1 - inset - line));
                    indices.Add(at); indices.Add(at + 2); indices.Add(at + 1);
                    indices.Add(at); indices.Add(at + 3); indices.Add(at + 2);
                }
            }

            static Vector3 Corner(int n) => new Vector3(Mathf.Cos(n * Mathf.PI / 3), 0, Mathf.Sin(n * Mathf.PI / 3));
        }

        private void Ensure(Transform host, Shader ghostShader)
        {
            if (root != null && root.transform.parent == host) return;
            if (root != null) { root.SetActive(false); Destroy(root); }
            ghost = null;
            if (mesh == null)
            {
                border = new Material(Resources.Load<Shader>("MovementInk")) { name = "Map preview borders" };
                transparent = new Material(ghostShader) { name = "Map placement preview", renderQueue = (int)RenderQueue.Transparent + 2 };
                transparent.SetOverrideTag("RenderType", "Transparent");
                transparent.SetShaderPassEnabled("ShadowCaster", false);
                transparent.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                transparent.SetFloat("_Surface", 1);
                transparent.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                transparent.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                transparent.SetFloat("_ZWrite", 0);
                transparent.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mesh = new Mesh { name = "Map preview outline mesh" };
                mesh.MarkDynamic();
            }
            root = new GameObject("Map edit preview", typeof(MeshFilter), typeof(MeshRenderer));
            root.layer = IgnoreRaycasts;
            root.transform.SetParent(host, false);
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = border;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root);
            Destroy(mesh); Destroy(border); Destroy(transparent);
        }
    }
}
