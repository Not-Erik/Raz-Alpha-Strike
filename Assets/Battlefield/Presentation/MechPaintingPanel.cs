using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPaintingPanel : IDisposable
    {
        internal const int PaletteColumns = 17;
        internal const int PaletteRows = 15;
        private const int PalettePitch = 14;
        internal static readonly Color32[] Palette = MakePalette();
        private enum Tool { Triangle, Connected, Entire }
        private static readonly IReadOnlyList<int> NoFaces = Array.Empty<int>();
        private readonly RectTransform panel;
        private readonly Dictionary<LODGroup, (Renderer Renderer, MechPaintDocument Document, MechPaintSchemes Schemes)> sessions = new();
        private readonly List<Color32> recent = new();
        private readonly Slider[] rgb = new Slider[3];
        private readonly Image[] chips = new Image[6];
        private readonly Image colorPreview;
        private readonly RectTransform paletteMarker;
        private readonly HudText status;
        private readonly HudText toleranceLabel;
        private readonly HudText brushLabel;
        private readonly HudText selected;
        private readonly TMP_InputField hex;
        private readonly TMP_InputField scheme;
        private readonly Button apply;
        private readonly Button undo;
        private readonly Button redo;
        private readonly Button[] tools = new Button[3];
        private readonly Slider angle;
        private readonly Slider brushSize;
        private readonly MechBrushCursor brushCursor;
        private readonly Canvas canvas;
        private readonly Material highlightMaterial;
        private readonly Mesh highlightMesh = new() { name = "Paint selection", indexFormat = IndexFormat.UInt32 };
        private readonly GameObject highlight;
        private Renderer target;
        private MechPaintDocument document;
        private MechPaintSchemes schemes;
        private Tool tool;
        private Color32 color = new(113, 162, 184, 255);
        private float tolerance = 25;
        private int seed = -1;
        private bool entire;
        private MechSurfaceBrush brush;
        private readonly List<int> brushSeeds = new();
        private float radius;
        private bool stroking;
        private Vector2? hoverPoint;
        private Vector2? previousSample;
        private IReadOnlyList<int> faces = NoFaces;

        internal bool Active => panel.gameObject.activeSelf;
        internal bool SurfaceMode => tool == Tool.Connected;
        internal MechPaintDocument Document => document;
        internal int SelectionCount => entire ? document.Surface.TriangleCount : faces.Count;
        internal bool HighlightVisible => highlight.activeSelf;

        internal MechPaintingPanel(Transform parent)
        {
            panel = HudWidgets.Rect(parent, "Painting controls");
            HudWidgets.Place(panel, 0, 123, 278, 580);
            canvas = parent.GetComponentInParent<Canvas>();
            var cursor = HudWidgets.Rect(canvas.transform, "Surface brush cursor");
            HudWidgets.Anchor(cursor, .5f, .5f);
            cursor.SetAsFirstSibling();
            brushCursor = cursor.gameObject.AddComponent<MechBrushCursor>();
            brushCursor.raycastTarget = false;
            highlightMaterial = new Material(Resources.Load<Shader>("MechPaintSelection"));
            highlight = new GameObject("Paint highlight", typeof(MeshFilter), typeof(MeshRenderer));
            highlight.GetComponent<MeshFilter>().sharedMesh = highlightMesh;
            var renderer = highlight.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = highlightMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            highlight.SetActive(false);

            tools[0] = Button("Triangle", 14, 0, 80, () => ChangeTool(Tool.Triangle));
            tools[1] = Button("Surface", 99, 0, 80, () => ChangeTool(Tool.Connected));
            tools[2] = Button("Whole", 184, 0, 80, () => ChangeTool(Tool.Entire));
            toleranceLabel = Label("Angle  25°", 14, 26, 89);
            angle = Slider("Normal angle", 104, 29, 160, 90, true, value =>
            {
                tolerance = value;
                toleranceLabel.text = $"Angle  {value:0}°";
                hoverPoint = null;
                if (seed >= 0) SelectTriangle(seed, true, tolerance);
            });
            angle.SetValueWithoutNotify(tolerance);
            brushLabel = Label("Brush Size", 14, 48, 89);
            brushSize = Slider("Brush Size", 104, 51, 160, 64, true, value =>
            {
                radius = value;
                brushLabel.text = value > 0 ? $"Brush  {value:0}px" : "Brush Size";
                hoverPoint = null;
            });
            for (int i = 0; i < rgb.Length; i++)
            {
                int channel = i;
                Label("RGB"[i].ToString(), 14, 71 + i * 22, 20);
                rgb[i] = Slider("Paint " + "RGB"[i], 35, 75 + i * 22, 140, 255, true, _ =>
                    SetColor(new Color32((byte)rgb[0].value, (byte)rgb[1].value, (byte)rgb[2].value, 255)));
            }
            var swatch = HudWidgets.Rect(panel, "Selected color");
            HudWidgets.Place(swatch, 188, 73, 76, 92);
            HudWidgets.Surface(swatch, HudWidgets.Background).raycastTarget = false;
            var chipRect = HudWidgets.Rect(swatch, "Color preview");
            HudWidgets.Fill(chipRect, 2);
            colorPreview = HudWidgets.Surface(chipRect, Color.white);
            colorPreview.raycastTarget = false;
            hex = HudWidgets.Input(panel, "Paint hex", "#RRGGBB");
            hex.characterLimit = 7;
            HudWidgets.Place(hex.GetComponent<RectTransform>(), 14, 137, 161, 33);
            hex.textViewport.offsetMin = new Vector2(8, 3);
            hex.textViewport.offsetMax = new Vector2(-8, -3);
            hex.textComponent.fontSize = 18;
            hex.textComponent.alignment = TextAlignmentOptions.Midline;
            hex.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
            var hint = (TMP_Text)hex.placeholder;
            hint.alignment = TextAlignmentOptions.Midline;
            hint.fontSize = 16;
            hex.onValueChanged.AddListener(value =>
            {
                if (TryHex(value, out var parsed)) SetColor(parsed, false);
            });
            hex.onEndEdit.AddListener(value =>
            {
                if (TryHex(value, out var parsed)) SetColor(parsed);
                else
                {
                    SetColor(color);
                    status.text = "Use a six-digit RGB hex color.";
                }
            });
            var grid = HudWidgets.Rect(panel, "Paint palette");
            HudWidgets.Place(grid, 20, 181, PaletteColumns * PalettePitch, PaletteRows * PalettePitch);
            for (int i = 0; i < Palette.Length; i++)
            {
                Color32 value = Palette[i];
                var button = HudWidgets.Button(grid, "Palette " + i, "", () => SetColor(value), label: false);
                HudWidgets.Place((RectTransform)button.transform, i % PaletteColumns * PalettePitch,
                    i / PaletteColumns * PalettePitch, PalettePitch - 1, PalettePitch - 1);
                button.targetGraphic.color = value;
                button.transition = Selectable.Transition.None;
            }
            paletteMarker = HudWidgets.Rect(grid, "Selected palette color");
            FrameEdge(0, 0, 13, 1);
            FrameEdge(0, 12, 13, 1);
            FrameEdge(0, 1, 1, 11);
            FrameEdge(12, 1, 1, 11);
            void FrameEdge(float x, float y, float width, float height)
            {
                var edge = HudWidgets.Rect(paletteMarker, "Border");
                HudWidgets.Place(edge, x, y, width, height);
                HudWidgets.Surface(edge, HudWidgets.Amber).raycastTarget = false;
            }

            Label("Recent", 14, 395, 51);
            for (int i = 0; i < chips.Length; i++)
            {
                int index = i;
                var chip = Button("Recent " + (i + 1), 66 + i * 33, 395, 29, () => SetColor(recent[index]), false);
                chips[i] = (Image)chip.targetGraphic;
            }
            selected = Label("", 14, 420, 250);
            apply = Button("Apply paint", 14, 443, 122, Apply);
            Button("Reset paint", 142, 443, 122, () => Edit(() => document.Replace(null), "Paint reset."));
            undo = Button("Undo", 14, 469, 122, () => Edit(document.Undo, "Undone."));
            redo = Button("Redo", 142, 469, 122, () => Edit(document.Redo, "Redone."));

            scheme = HudWidgets.Input(panel, "Scheme name", "Scheme name");
            scheme.characterLimit = 40;
            scheme.SetTextWithoutNotify("Scheme 1");
            HudWidgets.Place(scheme.GetComponent<RectTransform>(), 14, 497, 174, 28);
            Button("Saved ›", 194, 499, 70, Browse);
            Button("Save / export", 14, 529, 99, () => FileAction(() =>
            {
                EndBrushStroke();
                schemes.Save(scheme.text, document);
                status.text = "Saved PNG + JSON.";
            }));
            Button("Load", 117, 529, 58, () => FileAction(() => Edit(() =>
                document.Replace(schemes.Load(scheme.text)), "Scheme loaded.")));
            Button("Open files", 179, 529, 85, () => FileAction(() =>
            {
                Directory.CreateDirectory(schemes.Folder);
                Application.OpenURL(new Uri(schemes.Folder).AbsoluteUri);
            }));
            status = Label("", 14, 554, 250, 38);
            status.textWrappingMode = TextWrappingModes.Normal;
            SetColor(color);
            RefreshRecent();
            Hide();
        }

        internal void Show(LODGroup group, string chassisId, string assetId)
        {
            EndBrushStroke();
            ClearSelection();
            if (!sessions.TryGetValue(group, out var session))
            {
                var source = group.GetLODs()[0].renderers[0];
                var mesh = source.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh.isReadable || string.IsNullOrEmpty(assetId))
                    throw new InvalidOperationException("Import an editable painting model through Tools.");
                var paint = new MechPaintDocument(new MechPaintSurface(mesh));
                var store = new MechPaintSchemes(Path.Combine(Application.persistentDataPath, "MiniaturePaint"),
                    chassisId, assetId);
                var sharedMaterial = source.sharedMaterial;
                sharedMaterial.SetTexture("_PaintMap", paint.Texture);
                foreach (var level in group.GetLODs())
                    level.renderers[0].sharedMaterial = sharedMaterial;
                session = (source, paint, store);
                sessions.Add(group, session);
            }
            (target, document, schemes) = session;
            brush = null;
            highlight.transform.SetParent(target.transform, false);
            panel.gameObject.SetActive(true);
            status.text = "";
            ChangeTool(Tool.Triangle);
        }

        internal void Hide()
        {
            EndBrushStroke();
            ClearSelection();
            panel.gameObject.SetActive(false);
        }

        internal void Pick(Ray ray)
        {
            int hit = PickFace(ray);
            if (hit < 0) ClearSelection();
            else SelectTriangle(hit, tool == Tool.Connected, tolerance);
        }

        private int PickFace(Ray ray)
        {
            var local = target.transform.worldToLocalMatrix;
            return document.Surface.Pick(local.MultiplyPoint3x4(ray.origin), local.MultiplyVector(ray.direction));
        }

        internal void SelectTriangle(int face, bool connected, float degrees)
        {
            seed = face;
            entire = false;
            faces = connected ? document.Surface.Connected(face, degrees) : new[] { face };
            DrawSelection();
        }

        private void DrawSelection()
        {
            if (faces.Count == 0)
            {
                highlight.SetActive(false);
                Refresh();
                return;
            }
            var vertices = new List<Vector3>(faces.Count * 3);
            foreach (int f in faces) document.Surface.OutlineVertices(f, vertices);
            var indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            highlightMesh.Clear();
            highlightMesh.SetVertices(vertices);
            highlightMesh.SetTriangles(indices, 0);
            highlight.GetComponent<MeshFilter>().sharedMesh = highlightMesh;
            highlight.SetActive(true);
            Refresh();
        }

        internal void UpdateBrush(Camera camera, Vector2 pointer, bool inViewport, bool pressed, bool held)
        {
            if (!inViewport)
            {
                brushCursor.gameObject.SetActive(false);
                highlight.SetActive(false);
                hoverPoint = previousSample = null;
                if (!held) EndBrushStroke();
                return;
            }

            brushCursor.Show(canvas, pointer, radius);
            brush ??= document.Surface.CreateBrush();
            bool projected = brush.Update(camera, target.localToWorldMatrix);
            if (projected) previousSample = null;
            if (projected || !hoverPoint.HasValue || !hoverPoint.Value.Equals(pointer))
            {
                hoverPoint = pointer;
                if (radius == 0)
                {
                    int hit = PickFace(camera.ScreenPointToRay(pointer));
                    if (hit >= 0) SelectTriangle(hit, true, tolerance);
                    else
                    {
                        seed = -1;
                        faces = NoFaces;
                        DrawSelection();
                    }
                }
                else
                {
                    seed = -1;
                    entire = false;
                    brush.Intersect(pointer, pointer, radius, brushSeeds);
                    faces = new List<int>(document.Surface.ConnectedUnion(brushSeeds, tolerance));
                    DrawSelection();
                }
            }
            if (pressed)
            {
                document.BeginStroke(color);
                stroking = true;
                previousSample = null;
            }
            if (!stroking) return;
            if (previousSample is Vector2 previous && !previous.Equals(pointer))
            {
                brush.Update(camera, target.localToWorldMatrix);
                brush.Intersect(previous, pointer, radius, brushSeeds);
                document.PaintStroke(document.Surface.ConnectedUnion(brushSeeds, tolerance));
            }
            else document.PaintStroke(faces);
            previousSample = pointer;
            if (!held) EndBrushStroke();
        }

        internal void EndBrushStroke()
        {
            if (!stroking) return;
            stroking = false;
            previousSample = null;
            if (document.EndStroke())
            {
                RememberColor();
                status.text = "Stroke painted.";
            }
            Refresh();
        }

        internal void SelectEntire()
        {
            seed = -1;
            entire = true;
            faces = NoFaces;
            highlight.GetComponent<MeshFilter>().sharedMesh = target.GetComponent<MeshFilter>().sharedMesh;
            highlight.SetActive(true);
            Refresh();
        }

        internal void SetColor(Color32 value) => SetColor(value, true);

        private void SetColor(Color32 value, bool updateHex)
        {
            color = value;
            color.a = 255;
            rgb[0].SetValueWithoutNotify(color.r);
            rgb[1].SetValueWithoutNotify(color.g);
            rgb[2].SetValueWithoutNotify(color.b);
            if (updateHex) hex.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(color));
            colorPreview.color = color;
            int index = Array.IndexOf(Palette, color);
            paletteMarker.gameObject.SetActive(index >= 0);
            if (index >= 0)
                HudWidgets.Place(paletteMarker, index % PaletteColumns * PalettePitch,
                    index / PaletteColumns * PalettePitch, PalettePitch - 1, PalettePitch - 1);
        }

        private static bool TryHex(string value, out Color parsed)
        {
            string text = value.StartsWith("#", StringComparison.Ordinal) ? value : "#" + value;
            parsed = default;
            return text.Length == 7 && ColorUtility.TryParseHtmlString(text, out parsed);
        }

        private static Color32[] MakePalette()
        {
            var palette = new Color32[PaletteColumns * PaletteRows];
            for (int column = 0; column < PaletteColumns; column++)
            {
                byte gray = (byte)Mathf.RoundToInt(255f * column / (PaletteColumns - 1));
                palette[column] = new Color32(gray, gray, gray, 255);
            }
            var tones = new (float Saturation, float Value)[]
            {
                (.18f, 1), (.32f, 1), (.48f, 1), (.65f, 1), (.82f, 1), (1, 1),
                (.55f, .82f), (.78f, .82f), (1, .82f), (.55f, .61f), (.82f, .61f),
                (1, .46f), (.65f, .32f), (1, .23f)
            };
            for (int row = 0; row < tones.Length; row++)
                for (int column = 0; column < PaletteColumns; column++)
                    palette[(row + 1) * PaletteColumns + column] =
                        Color.HSVToRGB(column / (float)PaletteColumns, tones[row].Saturation, tones[row].Value);
            return palette;
        }

        internal void Apply()
        {
            EndBrushStroke();
            if (!document.Apply(faces, entire, color))
            {
                status.text = "No new texels to paint here.";
                return;
            }
            RememberColor();
            ClearSelection();
            status.text = "Paint applied.";
        }

        private void RememberColor()
        {
            recent.Remove(color);
            recent.Insert(0, color);
            if (recent.Count > chips.Length) recent.RemoveAt(chips.Length);
            RefreshRecent();
        }

        private void ChangeTool(Tool next)
        {
            EndBrushStroke();
            tool = next;
            for (int i = 0; i < tools.Length; i++)
                tools[i].GetComponentInChildren<HudText>().color = i == (int)tool ? HudWidgets.Amber : HudWidgets.Ink;
            angle.interactable = tool == Tool.Connected;
            brushSize.interactable = tool == Tool.Connected;
            if (tool == Tool.Entire) SelectEntire();
            else ClearSelection();
        }

        private void ClearSelection()
        {
            brushCursor.gameObject.SetActive(false);
            highlight.SetActive(false);
            hoverPoint = null;
            entire = false;
            seed = -1;
            faces = NoFaces;
            Refresh();
        }

        private void Edit(Func<bool> edit, string message)
        {
            EndBrushStroke();
            if (!edit())
            {
                status.text = "Paint is unchanged.";
                return;
            }
            ClearSelection();
            status.text = message;
        }

        private void Browse() => FileAction(() =>
        {
            string[] names = schemes.Names();
            if (names.Length == 0)
            {
                status.text = "No saved schemes for this chassis.";
                return;
            }
            int index = Array.FindIndex(names, name => name.Equals(scheme.text.Trim(), StringComparison.OrdinalIgnoreCase));
            scheme.SetTextWithoutNotify(names[(index + 1) % names.Length]);
            status.text = "Press Load to open this scheme.";
        });

        private void FileAction(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                status.text = error is FileNotFoundException or DirectoryNotFoundException
                    ? "No saved scheme with that name." : error.Message;
            }
        }

        private void Refresh()
        {
            selected.text = entire ? "Whole miniature selected" : faces.Count > 0
                ? $"{faces.Count:N0} triangles selected" : SurfaceMode ? "Hover to select  /  Drag to paint" : "Click a surface to select it";
            apply.interactable = entire || faces.Count > 0;
            undo.interactable = document?.CanUndo == true;
            redo.interactable = document?.CanRedo == true;
        }

        private void RefreshRecent()
        {
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i].gameObject.SetActive(i < recent.Count);
                if (i < recent.Count) chips[i].color = recent[i];
            }
        }

        private Button Button(string text, float x, float y, float width, Action action, bool label = true)
        {
            var button = HudWidgets.Button(panel, text, text, action, label: label);
            HudWidgets.Place((RectTransform)button.transform, x, y, width, 24);
            if (label) button.GetComponentInChildren<HudText>().fontSize = 13;
            return button;
        }

        private HudText Label(string text, float x, float y, float width, float height = 22)
        {
            var label = HudWidgets.Label(panel, text, text, 13);
            HudWidgets.Place(label.rectTransform, x, y, width, height);
            return label;
        }

        private Slider Slider(string name, float x, float y, float width, int max, bool whole, Action<float> update)
        {
            var rect = HudWidgets.Rect(panel, name);
            HudWidgets.Place(rect, x, y, width, 15);
            HudWidgets.Surface(rect, HudWidgets.Background);
            var handle = HudWidgets.Rect(rect, "Handle");
            handle.sizeDelta = new Vector2(10, 10);
            var swatch = HudWidgets.Surface(handle, HudWidgets.Amber);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.handleRect = handle;
            slider.targetGraphic = swatch;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.onValueChanged.AddListener(value => update(value));
            return slider;
        }

        public void Dispose()
        {
            foreach (var session in sessions.Values) session.Document.Dispose();
            UnityEngine.Object.Destroy(highlight);
            UnityEngine.Object.Destroy(highlightMesh);
            UnityEngine.Object.Destroy(highlightMaterial);
        }
    }

    internal sealed class MechBrushCursor : MaskableGraphic
    {
        private const float BorderWidth = 5;
        private const float LineWidth = 2;
        private const float CrosshairHalfLength = 3.5f;

        internal void Show(Canvas canvas, Vector2 screen, float pixels)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, null, out var local))
                return;
            float size = (2 * Mathf.Max(3, pixels) + BorderWidth) / canvas.scaleFactor;
            rectTransform.anchoredPosition = local;
            if (!rectTransform.sizeDelta.x.Equals(size)) rectTransform.sizeDelta = Vector2.one * size;
            gameObject.SetActive(true);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            float pixel = 1 / canvas.scaleFactor;
            Draw(mesh, (rectTransform.rect.width - BorderWidth * pixel) * .5f, pixel);
        }

        internal static void Draw(VertexHelper mesh, float radius, float pixel)
        {
            mesh.Clear();
            Ring(BorderWidth, Color.black);
            Crosshair(BorderWidth, Color.black);
            Ring(LineWidth, Color.white);
            Crosshair(LineWidth, Color.white);

            void Ring(float width, Color32 ink)
            {
                float half = width * pixel * .5f;
                int first = mesh.currentVertCount;
                const int segments = 64;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * (2 * Mathf.PI / segments);
                    var unit = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    mesh.AddVert(unit * (radius + half), ink, Vector2.zero);
                    mesh.AddVert(unit * (radius - half), ink, Vector2.zero);
                    if (i == segments) continue;
                    int index = first + i * 2;
                    mesh.AddTriangle(index, index + 1, index + 2);
                    mesh.AddTriangle(index + 1, index + 3, index + 2);
                }
            }

            void Crosshair(float width, Color32 ink)
            {
                float halfWidth = width * pixel * .5f;
                float halfLength = (CrosshairHalfLength + (width - LineWidth) * .5f) * pixel;
                Bar(halfLength, halfWidth, ink);
                Bar(halfWidth, halfLength, ink);
            }

            void Bar(float x, float y, Color32 ink)
            {
                int first = mesh.currentVertCount;
                mesh.AddVert(new Vector2(-x, -y), ink, Vector2.zero);
                mesh.AddVert(new Vector2(-x, y), ink, Vector2.zero);
                mesh.AddVert(new Vector2(x, y), ink, Vector2.zero);
                mesh.AddVert(new Vector2(x, -y), ink, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }
    }
}
