using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class MechPaintingPanel : IDisposable
    {
        private enum Tool { Triangle, Connected, Entire }
        internal enum Mode { Paint, Regions, Recolor }
        internal enum Access { Development, Model, Player, Catalog }
        private bool PersonalPaint => access is Access.Player or Access.Catalog;
        private Access access;
        private Action<string> applyToUnit;
        private string unitScheme;
        private readonly List<GameObject> schemeControls = new();
        private readonly Button applyUnitButton;
        private static readonly IReadOnlyList<int> NoFaces = Array.Empty<int>();
        private readonly RectTransform panel;
        private readonly RectTransform controls;
        private readonly Dictionary<(string Chassis, string Asset), (MechPaintDocument Paint, MechPaintSchemes Schemes,
            MechRegionDocument Regions, MechRegionTemplates Templates)> sessions = new();
        private (string Chassis, string Asset) activeSession;
        private readonly RectTransform modeTabs;
        private readonly RectTransform paletteControls;
        private readonly RectTransform toolControls;
        private readonly RectTransform categories;
        private readonly RectTransform regionControls;
        private readonly RectTransform manualControls;
        private RectTransform ToolTitle, ColorTitle, RegionTitle, TemplateTitle, SchemeTitle;
        private readonly Button[] modeButtons = new Button[3];
        private static readonly (int id, string label)[] RegionButtons =
        {
            (0, "Unassigned"), (1, "Primary"), (2, "Secondary"), (MechRegionDocument.TertiaryId, "Tertiary"),
            (3, "Cockpit"), (4, "Weapons"), (5, "Mechanical"), (6, "Exhausts")
        };
        private readonly Button[] categoryButtons = new Button[MechRegionDocument.Definitions.Length];
        private readonly HudText viewLabel;
        private readonly HudText unassignedLabel;
        private readonly HudText applyLabel;
        private readonly Button useBase;
        private readonly Button resetPaint;
        private readonly TMP_InputField templateName;
        private readonly List<Color32> recent = new();
        private readonly Image[] chips = new Image[6];
        private readonly MechPaintPalette palette;
        private readonly MechPatternPicker patternPicker;
        private readonly Button patternButton;
        private readonly HudText status;
        private readonly HudText toleranceLabel;
        private readonly HudText brushLabel;
        private readonly HudText selected;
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
        private MechRegionDocument regions;
        private MechRegionTemplates templates;
        private Mode mode;
        private int regionId = 1;
        private bool visualizeRegions = true;
        private bool confirmTemplateReplace;
        private bool highlightUnassigned;
        private Color32 manualColor;
        private MechPaintDocument Layer => mode == Mode.Regions ? regions.Mask : document;
        private Color32 LayerColor => mode == Mode.Regions ? MechRegionDocument.Encode(regionId) : color;
        private Tool tool;
        private Color32 color => palette.Selected;
        private float tolerance = 25;
        private int seed = -1;
        private bool entire;
        private MechSurfaceBrush brush;
        private readonly List<int> brushSeeds = new();
        private float radius = 15;
        private bool stroking;
        private Vector2? hoverPoint;
        private Vector2? previousSample;
        private IReadOnlyList<int> faces = NoFaces;

        internal bool HasUnsavedChanges
        {
            get
            {
                foreach (var session in sessions.Values)
                    if (access == Access.Model ? session.Regions.Mask.HasUnsavedChanges :
                        session.Paint.HasUnsavedChanges || session.Regions.Mask.HasUnsavedChanges ||
                        session.Regions.HasUnsavedColors) return true;
                return false;
            }
        }

        internal bool Active => panel.gameObject.activeSelf;
        internal bool PaletteOpen => palette.IsOpen || patternPicker.IsOpen;
        internal bool PatternOpen => patternPicker.IsOpen;
        internal void LayoutPatterns() => patternPicker.UpdateLayout();
        internal void ClosePalette()
        {
            patternPicker.Close();
            palette.Close();
        }
        internal bool CanPick => mode != Mode.Recolor;
        internal bool SurfaceMode => CanPick && tool == Tool.Connected;
        internal MechRegionDocument Regions => regions;
        internal MechPaintDocument Document => document;
        internal int SelectionCount => entire ? document.Surface.TriangleCount : faces.Count;
        internal bool HighlightVisible => highlight.activeSelf;

        internal MechPaintingPanel(Transform parent)
        {
            panel = HudWidgets.Rect(parent, "Painting controls");
            HudWidgets.Place(panel, 0, 108, MechCelPreview.SidebarWidth, 612);
            controls = HudWidgets.Rect(panel, "Paint and Recolor panel");
            HudWidgets.Fill(controls);
            canvas = parent.GetComponentInParent<Canvas>();
            var sidebar = parent.gameObject.AddComponent<CanvasGroup>();
            modeTabs = HudWidgets.Rect(parent, "Painting modes");
            HudWidgets.Place(modeTabs, 10, 45, MechCelPreview.SidebarWidth - 20, 32);
            tab(Mode.Paint, "Paint", 0, 64);
            tab(Mode.Regions, "Dev Regions", 68, 90);
            tab(Mode.Recolor, "Recolor", 162, 88);

            void tab(Mode value, string name, int x, int width) =>
                modeButtons[(int)value] = Button(name, x, 0, width, () => SetMode(value), root: modeTabs);

            toolControls = HudWidgets.Rect(controls, "Surface tools");
            HudWidgets.Fill(toolControls);
            paletteControls = HudWidgets.Rect(controls, "Color controls");
            HudWidgets.Fill(paletteControls);
            manualControls = HudWidgets.Rect(controls, "Paint actions");
            HudWidgets.Fill(manualControls);
            regionControls = HudWidgets.Rect(controls, "Region template controls");
            HudWidgets.Fill(regionControls);
            categories = HudWidgets.Rect(controls, "Region categories");
            var cursor = HudWidgets.Rect(canvas.transform, "Surface brush cursor");
            HudWidgets.Anchor(cursor, .5f, .5f);
            cursor.SetAsFirstSibling();
            brushCursor = cursor.gameObject.AddComponent<MechBrushCursor>();
            brushCursor.raycastTarget = false;
            highlightMaterial = new Material(Resources.Load<Shader>("MechPaintSelection"));
            highlight = new GameObject("Paint highlight", typeof(MeshFilter), typeof(MeshRenderer));
            highlight.transform.SetParent(canvas.transform, false);
            highlight.GetComponent<MeshFilter>().sharedMesh = highlightMesh;
            var renderer = highlight.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = highlightMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            highlight.SetActive(false);

            tools[0] = Button("Triangle", 14, 0, 80, () => ChangeTool(Tool.Triangle), root: toolControls);
            tools[1] = Button("Surface", 99, 0, 80, () => ChangeTool(Tool.Connected), root: toolControls);
            tools[2] = Button("Whole", 184, 0, 80, () => ChangeTool(Tool.Entire), root: toolControls);
            toleranceLabel = Label("Angle  25°", 14, 26, 89, root: toolControls);
            angle = MechPaintPalette.Slider(toolControls, "Normal angle", 104, 29, 160, 90, value =>
            {
                tolerance = value;
                toleranceLabel.text = $"Angle  {value:0}°";
                hoverPoint = null;
                if (seed >= 0) SelectTriangle(seed, true, tolerance);
            });
            angle.SetValueWithoutNotify(tolerance);
            brushLabel = Label("Brush  15px", 14, 48, 89, root: toolControls);
            brushSize = MechPaintPalette.Slider(toolControls, "Brush Size", 104, 51, 160, 64, value =>
            {
                radius = value;
                brushLabel.text = value > 0 ? $"Brush  {value:0}px" : "Brush Size";
                hoverPoint = null;
            });
            brushSize.SetValueWithoutNotify(radius);
            palette = new MechPaintPalette(paletteControls, sidebar, canvas.transform, () =>
            {
                EndBrushStroke();
                brushCursor.gameObject.SetActive(false);
                hoverPoint = null;
            }, (previous, next) =>
            {
                if (access != Access.Development) Edits.Record(previous, next);
                RefreshHistoryButtons();
            });

            foreach (var (id, label) in RegionButtons)
            {
                var category = Button(label, 0, 0, 73, () => ChooseRegion(id), root: categories);
                category.gameObject.name = MechRegionDocument.Definitions[id].name;
                var chip = HudWidgets.Rect(category.transform, "Region color");
                HudWidgets.Place(chip, 3, 8, 7, 7);
                HudWidgets.Surface(chip, MechRegionDocument.LegendColor(id)).raycastTarget = false;
                categoryButtons[id] = category;
            }
            viewLabel = Button("Regions on", 14, 169, 122, () =>
            {
                visualizeRegions = !visualizeRegions;
                RefreshRegionView();
            }, root: regionControls).GetComponentInChildren<HudText>();
            unassignedLabel = Button("Unassigned off", 142, 169, 122, () =>
            {
                highlightUnassigned = !highlightUnassigned;
                RefreshRegionView();
            }, root: regionControls).GetComponentInChildren<HudText>();

            templateName = HudWidgets.Input(regionControls, "Template name", "Template name");
            FitInput(templateName);
            templateName.characterLimit = 40;
            templateName.SetTextWithoutNotify("Template 1");
            HudWidgets.Place((RectTransform)templateName.transform, 14, 209, 250, 28);
            Button("Export template", 14, 243, 122, () => SaveTemplate(templateName.text), root: regionControls);
            Button("Import template", 142, 243, 122, () => LoadTemplate(templateName.text), root: regionControls);
            Button("Save default", 14, 269, 122, () => SaveTemplate(MechRegionTemplates.DefaultName), root: regionControls);
            Button("Load default", 142, 269, 122, () => LoadTemplate(MechRegionTemplates.DefaultName), root: regionControls);
            Button("Open template files", 14, 295, 250, () => FileAction(() => OpenFolder(templates.Folder)), root: regionControls);
            Button("Remove region", 14, 329, 250, () =>
            {
                EndBrushStroke();
                if (regions.Mask.Apply(faces, entire, default))
                {
                    Track(regions.Mask);
                    ClearSelection();
                }
            }, root: regionControls);

            Label("Recent", 14, 406, 51, root: paletteControls);
            for (int i = 0; i < chips.Length; i++)
            {
                int index = i;
                var chip = Button("Recent " + (i + 1), 66 + i * 33, 406, 29, () => SetColor(recent[index]), false, paletteControls);
                chips[i] = (Image)chip.targetGraphic;
            }
            selected = Label("", 14, 430, 250);
            apply = Button("Apply paint", 14, 452, 122, Apply);
            applyLabel = apply.GetComponentInChildren<HudText>();
            resetPaint = Button("Reset paint", 142, 452, 122, () => Edit(() => document.Replace(null), "Paint reset."));
            undo = Button("Undo", 14, 478, 122, () => History(false));
            redo = Button("Redo", 142, 478, 122, () => History(true));

            scheme = HudWidgets.Input(manualControls, "Scheme name", "Scheme name");
            FitInput(scheme);
            scheme.characterLimit = 40;
            scheme.SetTextWithoutNotify("Scheme 1");
            HudWidgets.Place(scheme.GetComponent<RectTransform>(), 14, 505, 174, 27);
            schemeControls.Add(scheme.gameObject);
            schemeControls.Add(Button("Saved schemes", 194, 506, 70, Browse, root: manualControls).gameObject);
            schemeControls.Add(Button("Save / export", 14, 535, 99, () => FileAction(() =>
            {
                EndBrushStroke();
                schemes.Save(scheme.text, document, regions.Colors, regions.Patterns);
                MarkSchemeSaved();
                MechGameplayVisuals.InvalidateSavedVisuals();
                status.text = "Saved PNG + JSON.";
            }), root: manualControls).gameObject);
            schemeControls.Add(Button("Load", 117, 535, 58, () => FileAction(() => Edit(() =>
            {
                var pixels = schemes.Load(scheme.text, out var colors, out var patterns);
                bool paintChanged = document.Replace(pixels);
                bool colorChanged = regions.SetAppearance(colors, patterns);
                TrackCompound(paintChanged, colorChanged);
                bool changed = colorChanged || paintChanged;
                MarkSchemeSaved();
                return changed;
            }, "Scheme loaded.", track: false)), root: manualControls).gameObject);
            schemeControls.Add(Button("Open files", 179, 535, 85, () => FileAction(() => OpenFolder(schemes.Folder)), root: manualControls).gameObject);
            applyUnitButton = Button("Apply to unit", 14, -33, 250, ApplyUnitPaint, root: manualControls);
            status = Label("", 14, 559, 250, 38);
            status.textWrappingMode = TextWrappingModes.Normal;
            ToolTitle = Heading(toolControls, "Selection tools");
            ColorTitle = Heading(controls, "Color palette");
            patternPicker = new MechPatternPicker(panel, controls, () => regions, (change, message) => Edit(change, message));
            patternButton = Button("Patterns", 201, 1, 99,
                () => patternPicker.Open(MechPattern.Slot(regionId)), root: ColorTitle);
            HudWidgets.Place((RectTransform)patternButton.transform, 201, 1, 99, 18);
            RegionTitle = Heading(controls, "Region groups");
            useBase = Button("Use base", 228, 0, 73,
                () => Edit(() => regions.SetColor(regionId, default), "Base color restored."), root: RegionTitle);
            TemplateTitle = Heading(regionControls, "Region templates");
            SchemeTitle = Heading(manualControls, "Paint schemes");
            RefreshRecent();
            Hide();
        }

        internal void Configure(Access value, string savedUnitScheme, string storageName, Action<string> applyUnit)
        {
            access = value;
            unitScheme = storageName;
            applyToUnit = applyUnit;
            mode = access == Access.Model ? Mode.Regions : Mode.Paint;
            if (document == null) return;
            if (PersonalPaint && !string.IsNullOrEmpty(savedUnitScheme))
                FileAction(() =>
                {
                    document.Replace(schemes.Load(savedUnitScheme, out var colors, out var patterns));
                    regions.SetAppearance(colors, patterns);
                    MarkSchemeSaved();
                });
            RefreshMode();
        }

        private void ApplyUnitPaint() => FileAction(() =>
        {
            EndBrushStroke();
            schemes.Save(unitScheme, document, regions.Colors, regions.Patterns);
            MarkSchemeSaved();
            applyToUnit?.Invoke(unitScheme);
            unitScheme = "Unit-" + Guid.NewGuid().ToString("N");
            status.text = "Applied to unit.";
        });

        internal void Show(LODGroup group, string chassisId, string assetId, int resolution)
        {
            patternPicker.Close();
            EndBrushStroke();
            ClearSelection();
            regions?.SetView(false, false);
            status.text = "";
            var key = (chassisId, assetId);
            var source = group.GetLODs()[0].renderers[0];
            var sharedMaterial = source.sharedMaterial;
            if (!sessions.TryGetValue(key, out var session))
            {
                var mesh = source.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh.isReadable || string.IsNullOrEmpty(assetId))
                    throw new InvalidOperationException("Import an editable painting model through Tools.");
                var paint = new MechPaintDocument(new MechPaintSurface(mesh, resolution));
                var store = new MechPaintSchemes(Path.Combine(Application.persistentDataPath, "MiniaturePaint"),
                    chassisId, assetId, resolution);
                var regionDocument = new MechRegionDocument(paint.Surface, sharedMaterial);
                var regionStore = new MechRegionTemplates(store.Folder, chassisId, assetId, resolution);
                session = (paint, store, regionDocument, regionStore);
                sessions.Add(key, session);
                FileAction(() =>
                {
                    if (regionStore.HasDefault)
                    {
                        regionDocument.Mask.Replace(regionStore.Load(MechRegionTemplates.DefaultName));
                        regionDocument.Mask.MarkSaved();
                    }
                });
            }
            else if (session.Paint.Surface == null)
            {
                var surface = new MechPaintSurface(source.GetComponent<MeshFilter>().sharedMesh, resolution);
                session.Paint.Attach(surface);
                session.Regions.Attach(surface, sharedMaterial);
            }
            sharedMaterial.SetTexture("_PaintMap", session.Paint.Texture);
            target = source;
            activeSession = key;
            (document, schemes, regions, templates) = session;
            brush = null;
            highlight.transform.SetParent(target.transform, false);
            panel.gameObject.SetActive(true);
            modeTabs.gameObject.SetActive(true);
            ChangeTool(Tool.Connected);
            RefreshMode();
        }

        internal void Hide()
        {
            ClosePalette();
            EndBrushStroke();
            ClearSelection();
            regions?.SetView(false, false);
            applyUnitButton.gameObject.SetActive(false);
            modeTabs.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
        }

        internal void ReleaseChassis()
        {
            if (document == null) return;
            Hide();
            highlight.transform.SetParent(canvas.transform, false);
            highlight.GetComponent<MeshFilter>().sharedMesh = highlightMesh;
            if (!document.CanUndo && !document.CanRedo && !regions.Mask.CanUndo &&
                !regions.Mask.CanRedo && !regions.CanUndoColor && !regions.CanRedoColor)
                sessions.Remove(activeSession);
            document.Detach();
            regions.Detach();
            target = null;
            document = null;
            schemes = null;
            regions = null;
            templates = null;
            brush = null;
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
                Layer.BeginStroke(LayerColor);
                stroking = true;
                previousSample = null;
            }
            if (!stroking) return;
            if (previousSample is Vector2 previous && !previous.Equals(pointer))
            {
                brush.Update(camera, target.localToWorldMatrix);
                brush.Intersect(previous, pointer, radius, brushSeeds);
                Layer.PaintStroke(document.Surface.ConnectedUnion(brushSeeds, tolerance));
            }
            else Layer.PaintStroke(faces);
            previousSample = pointer;
            if (!held) EndBrushStroke();
        }

        internal void EndBrushStroke()
        {
            if (!stroking) return;
            stroking = false;
            previousSample = null;
            if (Layer.EndStroke())
            {
                Track(Layer);
                if (mode == Mode.Paint) RememberColor();
                status.text = mode == Mode.Regions ? "Regions assigned." : "Stroke painted.";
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

        internal void SetColor(Color32 value) => palette.Select(value);

        internal void Apply()
        {
            EndBrushStroke();
            if (mode == Mode.Recolor)
            {
                Edit(() =>
                {
                    if (!regions.SetColor(regionId, color)) return false;
                    RememberColor();
                    return true;
                }, "Region color applied.");
                return;
            }
            if (!Layer.Apply(faces, entire, LayerColor))
            {
                status.text = "No new texels to paint here.";
                return;
            }
            Track(Layer);
            if (mode == Mode.Paint) RememberColor();
            ClearSelection();
            status.text = mode == Mode.Regions ? "Regions assigned." : "Paint applied.";
        }

        internal void SetMode(Mode value)
        {
            if (PersonalPaint && value == Mode.Regions || access == Access.Model && value == Mode.Paint) return;
            EndBrushStroke();
            patternPicker.Close();
            if (mode != Mode.Recolor && value == Mode.Recolor) manualColor = color;
            if (mode == Mode.Recolor && value != Mode.Recolor) SetColor(manualColor);
            mode = value;
            status.text = "";
            if (CanPick && tool == Tool.Entire) SelectEntire();
            else ClearSelection();
            RefreshMode();
        }

        private void RefreshMode()
        {
            paletteControls.gameObject.SetActive(mode != Mode.Regions);
            toolControls.gameObject.SetActive(CanPick);
            manualControls.gameObject.SetActive(mode != Mode.Regions);
            categories.gameObject.SetActive(mode != Mode.Paint);
            regionControls.gameObject.SetActive(mode == Mode.Regions);
            modeButtons[(int)Mode.Regions].gameObject.SetActive(!PersonalPaint);
            modeButtons[(int)Mode.Paint].gameObject.SetActive(access != Access.Model);
            foreach (var control in schemeControls) control.SetActive(access != Access.Model);
            applyUnitButton.gameObject.SetActive(PersonalPaint && Active);
            useBase.gameObject.SetActive(mode == Mode.Recolor);
            resetPaint.gameObject.SetActive(mode == Mode.Paint);
            LayoutMode();
            applyLabel.text = mode == Mode.Regions ? "Assign region" : mode == Mode.Recolor ? "Apply color" : "Paint";
            for (int i = 0; i < modeButtons.Length; i++)
                modeButtons[i].GetComponentInChildren<HudText>().color = i == (int)mode ? HudWidgets.Amber : HudWidgets.Ink;
            ChooseRegion(regionId);
            RefreshRegionView();
        }

        internal void ChooseRegion(int id)
        {
            EndBrushStroke();
            regionId = id;
            patternButton.gameObject.SetActive(mode == Mode.Recolor && MechPattern.Slot(id) >= 0);
            for (int i = 0; i < categoryButtons.Length; i++)
                categoryButtons[i].GetComponentInChildren<HudText>().color = i == id ? HudWidgets.Amber : HudWidgets.Ink;
            if (mode == Mode.Recolor)
                SetColor(regions.Colors[id].a == 0 ? MechRegionDocument.LegendColor(id) : regions.Colors[id]);
            Refresh();
        }

        private void RefreshRegionView()
        {
            regions.SetView(mode == Mode.Regions && visualizeRegions, mode == Mode.Regions && highlightUnassigned);
            viewLabel.text = visualizeRegions ? "Regions on" : "Regions off";
            unassignedLabel.text = highlightUnassigned ? "Unassigned on" : "Unassigned off";
        }

        internal void History(bool forward)
        {
            if (regions == null) return;
            EndBrushStroke();
            if (access == Access.Development)
                Edit(mode == Mode.Recolor ? (forward ? regions.RedoColor : regions.UndoColor) :
                    forward ? Layer.Redo : Layer.Undo, forward ? "Redone." : "Undone.", track: false);
            else
            {
                try
                {
                    if (!Edits.Step(forward)) return;
                    ClearSelection();
                    status.text = forward ? "Redone." : "Undone.";
                }
                catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
            }
            if (mode == Mode.Recolor) ChooseRegion(regionId);
            patternPicker.Refresh();
        }

        private void SaveTemplate(string name) => FileAction(() =>
        {
            EndBrushStroke();
            if (access == Access.Model && name == MechRegionTemplates.DefaultName &&
                (templates.HasDefault || schemes.Names().Length != 0) && !confirmTemplateReplace)
            {
                confirmTemplateReplace = true;
                status.text = "Region changes may alter saved paint. Press Save default again to replace.";
                return;
            }
            confirmTemplateReplace = false;
            templates.Save(name, regions.Mask);
            MechGameplayVisuals.InvalidateSavedVisuals();
            regions.Mask.MarkSaved();
            status.text = "Region template exported.";
        });

        private void LoadTemplate(string name) => FileAction(() =>
            Edit(() =>
            {
                bool changed = regions.Mask.Replace(templates.Load(name));
                regions.Mask.MarkSaved();
                return changed;
            }, "Region template imported."));

        private void MarkSchemeSaved()
        {
            document.MarkSaved();
            regions.MarkColorsSaved();
        }

        private static void OpenFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            Application.OpenURL(new Uri(folder).AbsoluteUri);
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

        private void Edit(Func<bool> edit, string message, bool track = true)
        {
            EndBrushStroke();
            if (!edit())
            {
                status.text = "No changes.";
                return;
            }
            if (track)
            {
                if (mode == Mode.Recolor) TrackCompound(false, true);
                else Track(Layer);
            }
            ClearSelection();
            status.text = message;
        }

        private void Track(MechPaintDocument layer)
        {
            if (access != Access.Development) Edits.Record(() => layer.Undo(), () => layer.Redo());
        }

        private void TrackCompound(bool paint, bool recolor)
        {
            if (access == Access.Development || !paint && !recolor) return;
            var pixels = document;
            var tint = regions;
            Edits.Record(() => { if (recolor) tint.UndoColor(); if (paint) pixels.Undo(); },
                () => { if (paint) pixels.Redo(); if (recolor) tint.RedoColor(); });
        }

        internal void RefreshHistoryButtons()
        {
            bool legacy = access == Access.Development;
            undo.interactable = regions != null && (legacy ? (mode == Mode.Recolor ? regions.CanUndoColor : Layer.CanUndo) : Edits.CanUndo);
            redo.interactable = regions != null && (legacy ? (mode == Mode.Recolor ? regions.CanRedoColor : Layer.CanRedo) : Edits.CanRedo);
        }

        private void Browse() => FileAction(() =>
        {
            string[] names = Array.FindAll(schemes.Names(), name =>
                !name.StartsWith("Unit-", StringComparison.Ordinal) || !Guid.TryParseExact(name.Substring(5), "N", out _));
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
                    ? "No saved files with that name." : error.Message;
            }
        }

        private void Refresh()
        {
            string selection = entire ? "Whole miniature" : faces.Count > 0
                ? $"{faces.Count:N0} triangles" : SurfaceMode ? "Hover or drag" : "Click to select";
            string category = MechRegionDocument.Definitions[regionId].name;
            selected.text = mode == Mode.Paint ? selection : mode == Mode.Regions ? $"{category}  /  {selection}" : category;
            apply.interactable = mode == Mode.Recolor || entire || faces.Count > 0;
            RefreshHistoryButtons();
        }

        private void RefreshRecent()
        {
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i].gameObject.SetActive(i < recent.Count);
                if (i < recent.Count) chips[i].color = recent[i];
            }
        }

        private Button Button(string text, float x, float y, float width, Action action, bool label = true, Transform root = null)
        {
            var button = HudWidgets.Button(root ?? controls, text, text, action, label: label);
            HudWidgets.Place((RectTransform)button.transform, x, y, width, 24);
            if (label) button.GetComponentInChildren<HudText>().fontSize = 13;
            return button;
        }

        private HudText Label(string text, float x, float y, float width, float height = 22, Transform root = null)
        {
            var label = HudWidgets.Label(root ?? controls, text, text, 13);
            HudWidgets.Place(label.rectTransform, x, y, width, height);
            return label;
        }

        public void Dispose()
        {
            patternPicker.Close();
            foreach (var session in sessions.Values)
            {
                session.Paint.Dispose();
                session.Regions.Dispose();
            }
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
