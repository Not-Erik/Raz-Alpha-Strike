using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum StrategicMarker { Inhabited, Player, Connector, Hub, Empty, Contested, HiringHall, MilitaryFacility }

    internal sealed class StrategicMapRenderer : IDisposable
    {
        internal static readonly Vector2[] Corners = MakeCorners();
        private static readonly int WorldPerUi = Shader.PropertyToID("_WorldPerUi");
        private static readonly int Grid = Shader.PropertyToID("_Grid");
        private static readonly int Opacity = Shader.PropertyToID("_Opacity");
        private readonly GameObject root;
        private readonly Camera camera, tacticalCamera;
        private readonly int tacticalMask, layer;
        private readonly RawImage surface;
        private readonly Material fill, edge, detail, routes, lattice, invasionMaterial, ordinaryMarkers, markerAccent;
        private readonly GameObject grid;
        private readonly List<TextMeshPro> labels = new();
        private readonly Dictionary<(string Name, int Font), float> labelWidths = new();
        private TextMeshPro labelMeasure;
        private Material labelMaterial;
        private readonly Batch connections, route, selection, invasions;
        private Layer territory, markers;
        private readonly List<Layer> cached = new();
        private RenderTexture target;
        private float lastZoom;
        private bool repaint = true, disposed;
        private float nextPulse;

        internal StrategicMapRenderer(RectTransform viewport)
        {
            layer = LayerMask.NameToLayer("Strategic Atlas");
            if (layer < 0) throw new InvalidOperationException("Missing Strategic Atlas rendering layer.");
            tacticalCamera = Camera.main;
            if (tacticalCamera != null)
            {
                tacticalMask = tacticalCamera.cullingMask;
                tacticalCamera.cullingMask = 0;
            }
            root = new GameObject("Strategic atlas native rendering");
            var cameraObject = new GameObject("Strategic atlas camera");
            cameraObject.transform.SetParent(root.transform, false);
            camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.nearClipPlane = 1;
            camera.farClipPlane = 90;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(17, 20, 25, 255);
            camera.cullingMask = 1 << layer;
            camera.allowHDR = camera.allowMSAA = false;
            camera.depth = -5;
            var urp = camera.GetUniversalAdditionalCameraData();
            urp.renderShadows = false;
            urp.renderPostProcessing = false;
            var display = HudWidgets.Rect(viewport, "Strategic map output");
            HudWidgets.Fill(display);
            surface = display.gameObject.AddComponent<RawImage>();
            surface.raycastTarget = false;
            surface.enabled = false;
            var shader = Resources.Load<Shader>("StrategicAtlas");
            fill = Material(shader, 3000);
            edge = Material(shader, 3001);
            lattice = Material(shader, 3002);
            lattice.SetFloat(Grid, 1);
            routes = Material(shader, 3003);
            ordinaryMarkers = Material(shader, 3004);
            markerAccent = Material(shader, 3005);
            detail = Material(shader, 3006);
            invasionMaterial = Material(shader, 3007);
            invasionMaterial.SetFloat("_Pulse", 1);

            var gridMesh = new Geometry();
            gridMesh.Quad(new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f),
                new Color32(145, 161, 181, 82));
            var gridBatch = new Batch(this, root.transform, lattice);
            gridBatch.Set(gridMesh);
            grid = gridBatch.Object;
            grid.SetActive(false);
            connections = new Batch(this, root.transform, routes);
            route = new Batch(this, root.transform, routes);
            selection = new Batch(this, root.transform, detail);
            invasions = new Batch(this, root.transform, invasionMaterial);
            invasions.Object.SetActive(false);
            RenderPipelineManager.endCameraRendering += AfterRender;
        }

        private static Material Material(Shader shader, int queue) => new(shader) { renderQueue = queue };

        private void AfterRender(ScriptableRenderContext context, Camera current)
        {
            if (current != camera) return;
            camera.enabled = false;
            surface.enabled = true;
        }

        internal string Counts => $"native batches={root.GetComponentsInChildren<MeshRenderer>().Length}, native labels={LabelCount}";
        internal int LabelCount { get; private set; }

        internal void Present(Vector2 center, Vector2 size, float zoom, bool hexGrid, float canvasScale)
        {
            if (size.x <= 0 || size.y <= 0) return;
            int width = Mathf.Max(1, Mathf.RoundToInt(size.x * canvasScale));
            int height = Mathf.Max(1, Mathf.RoundToInt(size.y * canvasScale));
            if (target == null || target.width != width || target.height != height)
            {
                if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                    { name = "Strategic atlas viewport", filterMode = FilterMode.Point };
                camera.targetTexture = target;
                surface.texture = target;
                camera.aspect = size.x / size.y;
                repaint = true;
            }
            var position = new Vector3(center.x, center.y, -35);
            if (camera.transform.position != position)
            {
                camera.transform.position = position;
                repaint = true;
            }
            var orthographic = size.y / (2 * zoom);
            if (camera.orthographicSize != orthographic)
            {
                camera.orthographicSize = orthographic;
                repaint = true;
            }
            bool showGrid = hexGrid && zoom >= 2.4f;
            if (grid.activeSelf != showGrid) { grid.SetActive(showGrid); repaint = true; }
            if (showGrid && repaint)
            {
                grid.transform.position = new Vector3(center.x, center.y, 0);
                grid.transform.localScale = new Vector3(size.x / zoom, size.y / zoom, 1);
            }
            if (lastZoom != zoom)
            {
                lastZoom = zoom;
                foreach (var item in labels)
                    if (item.enabled) SetLabelScale(item, zoom);
                var inverse = 1f / zoom;
                edge.SetFloat(WorldPerUi, inverse);
                detail.SetFloat(WorldPerUi, inverse);
                ordinaryMarkers.SetFloat(WorldPerUi, inverse * MarkerRadius(zoom));
                markerAccent.SetFloat(WorldPerUi, inverse * MarkerRadius(zoom));
                float contrast = Mathf.Lerp(.2f, 1f, Mathf.InverseLerp(.35f, 1.35f, zoom));
                ordinaryMarkers.SetFloat(Opacity, contrast);
                markerAccent.SetFloat(Opacity, Mathf.Lerp(.55f, 1f, contrast));
                routes.SetFloat(WorldPerUi, inverse);
                invasionMaterial.SetFloat(WorldPerUi, inverse);
                lattice.SetFloat(WorldPerUi, inverse);
                repaint = true;
            }
            if (invasions.Object.activeSelf && Time.unscaledTime >= nextPulse)
            {
                nextPulse = Time.unscaledTime + .08f;
                repaint = true;
            }
            if (!repaint) return;
            camera.enabled = true;
            repaint = false;
        }

        internal static float MarkerRadius(float zoom) => Mathf.Clamp(2.2f + zoom * 1.4f, 2.6f, 7.2f);

        internal sealed class TerrainGeometry
        {
            internal readonly Dictionary<(int, int), Geometry> Faces = new();
            internal readonly Dictionary<(int, int), Geometry> Borders = new();
        }

        internal static TerrainGeometry PrepareTerrain(IReadOnlyDictionary<(int Q, int R), (Color32 Color, string Group)> colors)
        {
            var result = new TerrainGeometry();
            foreach (var (cell, style) in colors)
            {
                var key = StrategicAtlas.Chunk(cell.Q, cell.R);
                var center = Center(cell.Q, cell.R);
                Get(result.Faces, key).Hex(center, style.Color);
                if (string.IsNullOrEmpty(style.Group)) continue;
                for (int direction = 0; direction < 6; direction++)
                {
                    var delta = StrategicHex.Directions[direction];
                    var neighbour = (cell.Q + delta.Q, cell.R + delta.R);
                    if (colors.TryGetValue(neighbour, out var adjacent) && (adjacent.Group == style.Group ||
                        !string.IsNullOrEmpty(adjacent.Group) && cell.CompareTo(neighbour) > 0)) continue;
                    var color = Color.Lerp(style.Color, HudWidgets.Ink, .39f);
                    Get(result.Borders, key).Line(center + Corners[direction], center + Corners[(direction + 1) % 6], color, .95f);
                }
            }
            return result;
        }

        internal void Terrain(StrategicSnapshot snapshot, StrategicMapMode mode, int appearance, bool showBorders,
            TerrainGeometry geometry)
        {
            territory?.Root.SetActive(false);
            var existing = cached.Find(item => SameTerrain(item, snapshot, mode, appearance));
            if (existing == null)
            {
                existing = new Layer(root.transform, "Dated terrain", snapshot, mode, appearance);
                foreach (var item in geometry.Faces.Values) new Batch(this, existing.Root.transform, fill).Set(item);
                foreach (var item in geometry.Borders.Values) new Batch(this, existing.Borders.transform, edge).Set(item);
            }
            else cached.Remove(existing);
            cached.Add(existing);
            if (cached.Count > 3)
            {
                cached[0].Dispose();
                cached.RemoveAt(0);
            }
            territory = existing;
            territory.Root.SetActive(true);
            Borders(showBorders);
        }

        internal bool UseTerrain(StrategicSnapshot snapshot, StrategicMapMode mode, int appearance, bool showBorders)
        {
            var index = cached.FindIndex(item => SameTerrain(item, snapshot, mode, appearance));
            if (index < 0) return false;
            var frame = cached[index];
            cached.RemoveAt(index);
            cached.Add(frame);
            if (territory != frame)
            {
                territory?.Root.SetActive(false);
                territory = frame;
                frame.Root.SetActive(true);
            }
            Borders(showBorders);
            return true;
        }

        private static bool SameTerrain(Layer layer, StrategicSnapshot snapshot, StrategicMapMode mode, int appearance) =>
            layer.Mode == mode && layer.Appearance == appearance && (layer.Snapshot == snapshot ||
                mode == StrategicMapMode.Political && layer.Snapshot.PoliticalKey == snapshot.PoliticalKey);

        internal void Borders(bool enabled)
        {
            if (territory != null) territory.Borders.SetActive(enabled);
            repaint = true;
        }

        internal void Systems(IEnumerable<(Vector2 Point, Color Tint, StrategicMarker Type)> systems)
        {
            markers?.Dispose();
            markers = new Layer(root.transform, "System marker chunks");
            var chunks = new Dictionary<(int, int), Geometry>();
            var priority = new Dictionary<(int, int), Geometry>();
            foreach (var item in systems)
            {
                var cell = StrategicHex.Cell(item.Point.x, item.Point.y);
                var bucket = Get(item.Type is StrategicMarker.Player or StrategicMarker.Contested or StrategicMarker.HiringHall or StrategicMarker.MilitaryFacility ? priority : chunks,
                    StrategicAtlas.Chunk(cell.Q, cell.R));
                if (item.Type == StrategicMarker.Player) bucket.Star(item.Point, item.Tint, .95f);
                else if (item.Type == StrategicMarker.Contested) bucket.Marker(item.Point, item.Tint, true);
                else if (item.Type is StrategicMarker.Connector or StrategicMarker.HiringHall)
                    bucket.Diamond(item.Point, item.Tint, item.Type == StrategicMarker.Connector ? 1f : .68f);
                else if (item.Type == StrategicMarker.MilitaryFacility)
                    bucket.Quad(item.Point, item.Point, item.Point, item.Point, item.Tint,
                        new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f));
                else bucket.Marker(item.Point, item.Tint, item.Type == StrategicMarker.Inhabited);
            }
            foreach (var item in chunks.Values) new Batch(this, markers.Root.transform, ordinaryMarkers).Set(item);
            foreach (var item in priority.Values) new Batch(this, markers.Root.transform, markerAccent).Set(item);
            repaint = true;
        }

        internal void Connections(Geometry geometry) { connections.Set(geometry); repaint = true; }
        internal void Route(Geometry geometry) { route.Set(geometry); repaint = true; }
        internal void Invasions(Geometry geometry) { invasions.Set(geometry); repaint = true; }
        internal void Select(Vector2? point)
        {
            var shape = new Geometry();
            if (point.HasValue)
            {
                var p = point.Value;
                for (int i = 0; i < 6; i++) shape.Line(p + Corners[i], p + Corners[(i + 1) % 6], HudWidgets.Amber, 1.7f);
                shape.Star(p, HudWidgets.Amber, 5);
            }
            selection.Set(shape);
            repaint = true;
        }

        internal void BeginLabels() => LabelCount = 0;

        internal float MeasureLabel(string value, int font)
        {
            if (labelWidths.TryGetValue((value, font), out var width)) return width;
            if (labelMeasure == null)
            {
                var scratch = new GameObject("Atlas label measurement") { layer = layer };
                scratch.transform.SetParent(root.transform, false);
                labelMeasure = scratch.AddComponent<TextMeshPro>();
                labelMeasure.font = TMP_Settings.defaultFontAsset;
                labelMeasure.richText = false;
                labelMeasure.textWrappingMode = TextWrappingModes.NoWrap;
                labelMeasure.enabled = false;
            }
            labelMeasure.fontSize = font;
            width = labelMeasure.GetPreferredValues(value).x * 10;
            if (labelWidths.Count >= 4096) labelWidths.Clear();
            return labelWidths[(value, font)] = width;
        }

        internal void Label(Vector2 point, string value, Color tint, int font, float zoom)
        {
            if (LabelCount == labels.Count)
            {
                var item = new GameObject("Atlas label") { layer = layer };
                item.transform.SetParent(root.transform, false);
                var text = item.AddComponent<TextMeshPro>();
                text.font = TMP_Settings.defaultFontAsset;
                labelMaterial ??= new Material(text.font.material) { renderQueue = 3100 };
                text.fontSharedMaterial = labelMaterial;
                text.richText = false;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.alignment = TextAlignmentOptions.MidlineLeft;
                text.rectTransform.pivot = new Vector2(0, .5f);
                text.rectTransform.sizeDelta = new Vector2(400, 22);
                labels.Add(text);
            }
            var label = labels[LabelCount++];
            if (!label.enabled) label.enabled = true;
            if (label.text != value) label.text = value;
            if (label.color != tint) label.color = tint;
            if (label.fontSize != font) label.fontSize = font;
            label.transform.position = new Vector3(point.x, point.y, -2);
            SetLabelScale(label, zoom);
        }

        internal void EndLabels()
        {
            for (var i = LabelCount; i < labels.Count; i++) labels[i].enabled = false;
            repaint = true;
        }

        private static void SetLabelScale(TextMeshPro label, float zoom)
        {
            // World TMP font geometry uses one tenth of the UGUI font unit.
            float scale = 10 / zoom;
            label.transform.localScale = new Vector3(scale, scale, 1);
        }

        internal static Vector2 Center(int q, int r)
        {
            var (x, y) = StrategicHex.Center(q, r);
            return new Vector2((float)x, (float)y);
        }

        private static Vector2[] MakeCorners()
        {
            var result = new Vector2[6];
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Mathf.PI / 3;
                result[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (float)(StrategicHex.Pitch / StrategicHex.RootThree);
            }
            return result;
        }

        private static Geometry Get(Dictionary<(int, int), Geometry> values, (int, int) id)
        {
            if (!values.TryGetValue(id, out var mesh)) values[id] = mesh = new Geometry();
            return mesh;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            RenderPipelineManager.endCameraRendering -= AfterRender;
            if (camera != null) camera.enabled = false;
            if (tacticalCamera != null) tacticalCamera.cullingMask = tacticalMask;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            foreach (var frame in cached) frame.Dispose();
            markers?.Dispose();
            UnityEngine.Object.Destroy(root);
            if (labelMaterial != null) UnityEngine.Object.Destroy(labelMaterial);
            foreach (var item in new[] { fill, edge, detail, lattice, routes, invasionMaterial, ordinaryMarkers, markerAccent })
                UnityEngine.Object.Destroy(item);
        }

        private sealed class Layer : IDisposable
        {
            internal readonly GameObject Root, Borders;
            internal readonly StrategicSnapshot Snapshot;
            internal readonly StrategicMapMode Mode;
            internal readonly int Appearance;
            internal Layer(Transform parent, string title, StrategicSnapshot snapshot = null, StrategicMapMode mode = default, int appearance = 0)
            {
                Snapshot = snapshot;
                Mode = mode;
                Appearance = appearance;
                Root = new GameObject(title);
                Root.transform.SetParent(parent, false);
                Borders = new GameObject("Border chunks");
                Borders.transform.SetParent(Root.transform, false);
            }
            public void Dispose()
            {
                if (Root == null) return;
                Root.SetActive(false);
                UnityEngine.Object.Destroy(Root);
            }
        }

        private sealed class Batch
        {
            internal readonly GameObject Object;
            private readonly Mesh mesh;
            internal Batch(StrategicMapRenderer owner, Transform parent, Material material)
            {
                Object = new GameObject("Atlas mesh") { layer = owner.layer };
                Object.transform.SetParent(parent, false);
                mesh = new Mesh { name = "Strategic atlas geometry" };
                Object.AddComponent<StrategicMeshLifetime>().Mesh = mesh;
                Object.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = Object.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            internal void Set(Geometry data)
            {
                mesh.Clear();
                Object.SetActive(data.Vertices.Count > 0);
                if (data.Vertices.Count == 0) return;
                StrategicMapBenchmark.FrameMeshes++;
                StrategicMapBenchmark.FrameMapVertices += data.Vertices.Count;
                mesh.indexFormat = data.Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(data.Vertices);
                mesh.SetColors(data.Colors);
                mesh.SetUVs(0, data.Offsets);
                mesh.SetTriangles(data.Indices, 0);
                var bounds = mesh.bounds;
                bounds.Expand(76);
                mesh.bounds = bounds;
            }
        }

        internal sealed class Geometry
        {
            private static readonly Vector2[] MarkerOutline = MakeMarkerOutline();
            internal readonly List<Vector3> Vertices = new();
            internal readonly List<Color32> Colors = new();
            internal readonly List<Vector2> Offsets = new();
            internal readonly List<int> Indices = new();

            private void Vertex(Vector2 at, Color32 color, Vector2 offset = default)
            {
                Vertices.Add(at);
                Colors.Add(color);
                Offsets.Add(offset);
            }

            internal void Hex(Vector2 point, Color32 color)
            {
                var start = Vertices.Count;
                Vertex(point, color);
                foreach (var corner in Corners) Vertex(point + corner, color);
                for (var i = 0; i < 6; i++)
                {
                    Indices.Add(start);
                    Indices.Add(start + 1 + i);
                    Indices.Add(start + 1 + (i + 1) % 6);
                }
            }

            internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color,
                Vector2 oa = default, Vector2 ob = default, Vector2 oc = default, Vector2 od = default)
            {
                var i = Vertices.Count;
                Vertex(a, color, oa); Vertex(b, color, ob); Vertex(c, color, oc); Vertex(d, color, od);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
                Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
            }

            internal void Line(Vector2 a, Vector2 b, Color32 color, float width)
            {
                var delta = b - a;
                if (delta.sqrMagnitude < 1e-8f) return;
                var offset = new Vector2(-delta.y, delta.x).normalized * (width / 2);
                Quad(a, b, b, a, color, -offset, -offset, offset, offset);
            }

            internal void Diamond(Vector2 point, Color32 color, float size)
            {
                Quad(point, point, point, point, color, Vector2.down * size, Vector2.right * size,
                    Vector2.up * size, Vector2.left * size);
            }

            internal void Star(Vector2 point, Color32 color, float size)
            {
                var a = size * .18f;
                Quad(point, point, point, point, color, new(-size, -a), new(size, -a), new(size, a), new(-size, a));
                Quad(point, point, point, point, color, new(-a, -size), new(a, -size), new(a, size), new(-a, size));
            }

            internal void Circle(Vector2 point, Color32 color, float radius, bool hollow)
            {
                const int sides = 10;
                float inner = hollow ? radius - 1 : 0;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * Mathf.PI / sides;
                    float next = (i + 1) * 2 * Mathf.PI / sides;
                    var a = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var b = new Vector2(Mathf.Cos(next), Mathf.Sin(next));
                    Quad(point, point, point, point, color, a * radius, b * radius, b * inner, a * inner);
                }
            }

            internal void Marker(Vector2 point, Color32 color, bool hollow)
            {
                int first = Vertices.Count;
                int count = MarkerOutline.Length;
                foreach (var direction in MarkerOutline) Vertex(point, color, direction);
                if (!hollow)
                {
                    for (int i = 1; i < count - 1; i++)
                    {
                        Indices.Add(first);
                        Indices.Add(first + i);
                        Indices.Add(first + i + 1);
                    }
                    return;
                }
                foreach (var direction in MarkerOutline) Vertex(point, color, direction * .66f);
                for (int i = 0; i < count; i++)
                {
                    int a = first + i, b = first + (i + 1) % count;
                    Indices.Add(a); Indices.Add(b); Indices.Add(b + count);
                    Indices.Add(a); Indices.Add(b + count); Indices.Add(a + count);
                }
            }

            private static Vector2[] MakeMarkerOutline()
            {
                const int sides = 12;
                var vertices = new Vector2[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * Mathf.PI / sides;
                    vertices[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
                return vertices;
            }
        }
    }

    internal sealed class StrategicMeshLifetime : MonoBehaviour
    {
        internal Mesh Mesh;
        private void OnDestroy() { if (Mesh != null) Destroy(Mesh); }
    }

    internal sealed class StrategicAtlasLifetime : MonoBehaviour
    {
        internal StrategicMapRenderer Renderer;
        private void OnDestroy() => Renderer?.Dispose();
    }
}
