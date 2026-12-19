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
        private enum Tool { Triangle, Connected, Entire }
        private static readonly IReadOnlyList<int> NoFaces = Array.Empty<int>();
        private readonly RectTransform panel;
        private readonly Dictionary<LODGroup, (Renderer Renderer, MechPaintDocument Document, MechPaintSchemes Schemes)> sessions = new();
        private readonly List<Color32> recent = new();
        private readonly Slider[] rgb = new Slider[3];
        private readonly Image[] chips = new Image[6];
        private readonly HudText status;
        private readonly HudText toleranceLabel;
        private readonly HudText selected;
        private readonly TMP_InputField hex;
        private readonly TMP_InputField scheme;
        private readonly Button apply;
        private readonly Button undo;
        private readonly Button redo;
        private readonly Button[] tools = new Button[3];
        private readonly Slider angle;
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
        private IReadOnlyList<int> faces = NoFaces;

        internal bool Active => panel.gameObject.activeSelf;
        internal MechPaintDocument Document => document;
        internal int SelectionCount => entire ? document.Surface.TriangleCount : faces.Count;
        internal bool HighlightVisible => highlight.activeSelf;

        internal MechPaintingPanel(Transform parent)
        {
            panel = HudWidgets.Rect(parent, "Painting controls");
            HudWidgets.Place(panel, 0, 301, 278, 410);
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
                if (seed >= 0) SelectTriangle(seed, true, tolerance);
            });
            angle.SetValueWithoutNotify(tolerance);
            for (int i = 0; i < rgb.Length; i++)
            {
                int channel = i;
                Label(new[] { "R", "G", "B" }[i], 14, 49 + i * 20, 20);
                rgb[i] = Slider("Paint " + "RGB"[i], 35, 53 + i * 20, 229, 255, true, _ =>
                    SetColor(new Color32((byte)rgb[0].value, (byte)rgb[1].value, (byte)rgb[2].value, 255)));
            }
            hex = HudWidgets.Input(panel, "Paint hex", "#RRGGBB");
            hex.characterLimit = 7;
            HudWidgets.Place(hex.GetComponent<RectTransform>(), 14, 113, 98, 23);
            hex.onEndEdit.AddListener(value =>
            {
                string text = value.StartsWith("#", StringComparison.Ordinal) ? value : "#" + value;
                if (text.Length == 7 && ColorUtility.TryParseHtmlString(text, out var parsed)) SetColor(parsed);
                else
                {
                    SetColor(color);
                    status.text = "Use a six-digit RGB hex color.";
                }
            });
            for (int i = 0; i < chips.Length; i++)
            {
                int index = i;
                var chip = Button("Recent " + (i + 1), 120 + i * 24, 113, 21, () => SetColor(recent[index]), false);
                chips[i] = (Image)chip.targetGraphic;
            }
            selected = Label("", 14, 141, 250);
            apply = Button("Apply paint", 14, 164, 122, Apply);
            Button("Reset paint", 142, 164, 122, () => Edit(() => document.Replace(null), "Paint reset."));
            undo = Button("Undo", 14, 191, 122, () => Edit(document.Undo, "Undone."));
            redo = Button("Redo", 142, 191, 122, () => Edit(document.Redo, "Redone."));

            scheme = HudWidgets.Input(panel, "Scheme name", "Scheme name");
            scheme.characterLimit = 40;
            scheme.SetTextWithoutNotify("Scheme 1");
            HudWidgets.Place(scheme.GetComponent<RectTransform>(), 14, 225, 174, 26);
            Button("Saved ›", 194, 225, 70, Browse);
            Button("Save / export", 14, 255, 122, () => FileAction(() =>
            {
                schemes.Save(scheme.text, document);
                status.text = "Saved PNG + JSON.";
            }));
            Button("Load", 142, 255, 122, () => FileAction(() => Edit(() =>
                document.Replace(schemes.Load(scheme.text)), "Scheme loaded.")));
            Button("Open saved files", 14, 282, 250, () => FileAction(() =>
            {
                Directory.CreateDirectory(schemes.Folder);
                Application.OpenURL(new Uri(schemes.Folder).AbsoluteUri);
            }));
            status = Label("", 14, 311, 250, 50);
            status.textWrappingMode = TextWrappingModes.Normal;
            SetColor(color);
            RefreshRecent();
            Hide();
        }

        internal void Show(LODGroup group, string assetFolder)
        {
            ClearSelection();
            if (!sessions.TryGetValue(group, out var session))
            {
                var source = group.GetLODs()[0].renderers[0];
                var mesh = source.GetComponent<MeshFilter>().sharedMesh;
                var asset = Resources.Load<TextAsset>(assetFolder + "/PaintAssetId");
                if (!mesh.isReadable || asset == null)
                    throw new InvalidOperationException("Reimport the five painting pilot chassis through Tools.");
                var paint = new MechPaintDocument(new MechPaintSurface(mesh));
                var store = new MechPaintSchemes(Path.Combine(Application.persistentDataPath, "MiniaturePaint"),
                    group.name.ToLowerInvariant().Replace(' ', '-'), asset.text.Trim());
                source.sharedMaterial.SetTexture("_PaintMap", paint.Texture);
                session = (source, paint, store);
                sessions.Add(group, session);
            }
            (target, document, schemes) = session;
            highlight.transform.SetParent(target.transform, false);
            panel.gameObject.SetActive(true);
            status.text = "";
            ChangeTool(Tool.Triangle);
        }

        internal void Hide()
        {
            ClearSelection();
            panel.gameObject.SetActive(false);
        }

        internal void Pick(Ray ray)
        {
            var local = target.transform.worldToLocalMatrix;
            int hit = document.Surface.Pick(local.MultiplyPoint3x4(ray.origin), local.MultiplyVector(ray.direction));
            if (hit < 0) ClearSelection();
            else SelectTriangle(hit, tool == Tool.Connected, tolerance);
        }

        internal void SelectTriangle(int face, bool connected, float degrees)
        {
            seed = face;
            entire = false;
            faces = connected ? document.Surface.Connected(face, degrees) : new[] { face };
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

        internal void SelectEntire()
        {
            seed = -1;
            entire = true;
            faces = NoFaces;
            highlight.GetComponent<MeshFilter>().sharedMesh = target.GetComponent<MeshFilter>().sharedMesh;
            highlight.SetActive(true);
            Refresh();
        }

        internal void SetColor(Color32 value)
        {
            color = value;
            color.a = 255;
            rgb[0].SetValueWithoutNotify(color.r);
            rgb[1].SetValueWithoutNotify(color.g);
            rgb[2].SetValueWithoutNotify(color.b);
            hex.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(color));
        }

        internal void Apply()
        {
            if (!document.Apply(faces, entire, color))
            {
                status.text = "No new texels to paint here.";
                return;
            }
            recent.Remove(color);
            recent.Insert(0, color);
            if (recent.Count > chips.Length) recent.RemoveAt(chips.Length);
            RefreshRecent();
            ClearSelection();
            status.text = "Paint applied.";
        }

        private void ChangeTool(Tool next)
        {
            tool = next;
            for (int i = 0; i < tools.Length; i++)
                tools[i].GetComponentInChildren<HudText>().color = i == (int)tool ? HudWidgets.Amber : HudWidgets.Ink;
            angle.interactable = tool == Tool.Connected;
            if (tool == Tool.Entire) SelectEntire();
            else ClearSelection();
        }

        private void ClearSelection()
        {
            highlight.SetActive(false);
            entire = false;
            seed = -1;
            faces = NoFaces;
            Refresh();
        }

        private void Edit(Func<bool> edit, string message)
        {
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
                ? $"{faces.Count:N0} triangles selected" : "Click a surface to select it";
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
}
