using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class MechCelPreview : MonoBehaviour
    {
        internal const string ScenePath = "Assets/Scenes/MechCelPreview.unity";
        public const string ResourceRoot = "MechPaintingPilot";
        public const string ShaderResource = "BattleMechCel";
        public static IReadOnlyList<(string Chassis, string Model)> Pilot { get; } = Array.AsReadOnly(new[]
        {
            ("Locust", "lct-1E"), ("Hunchback", "hbk-4g-10"), ("Timber Wolf", "twf-prime-5"),
            ("Atlas", "as7-d4"), ("King Crab", "kgc-010-4")
        });

        [SerializeField] private Camera previewCamera;
        private const float PanelWidth = 278;
        private const float CleanAoStrength = .30f;
        private sealed class Model
        {
            internal MechPaintCatalog.Entry Entry;
            internal LODGroup Group;
            internal Material Material;
        }
        private readonly List<Model> models = new();
        private readonly List<MeshRenderer> silhouettes = new();
        private readonly List<(Slider Slider, float Default)> sliders = new();
        private Material outlineMaterial;
        private Canvas canvas;
        private Image swatch;
        private HudText outlineCaption;
        private HudText chassisCaption;
        private MechChassisPicker picker;
        private HudText paintCaption;
        private HudText orbitHint;
        private HudText paintError;
        private RectTransform visualControls;
        private MechPaintingPanel painting;
        private float yaw;
        private float pitch;
        private float zoom;
        private float red;
        private float green;
        private float blue;
        private float ao;
        private float low;
        private float high;
        private float width;
        private bool outline;
        private bool orbiting;
        private int focus = -1;
        private int lod;
        private AsyncOperation assetCleanup;
        private bool cleanupPending;
        private Action returnToGame;
        private RectTransform returnButton;
        private RectTransform leavePrompt;
        private bool leaving;

        public int ModelCount => models.Count;
        public int SelectedLod => lod;
        public Camera PreviewCamera => previewCamera;
        internal MechPaintingPanel Painting => painting;
        internal LODGroup SelectedModel => focus >= 0 ? models[focus].Group : null;

        public void Initialize(Camera camera) => previewCamera = camera;

        internal void EnterFromGame(Action returnToMenu)
        {
            returnToGame = returnToMenu;
            if (canvas != null) OpenGameEditor();
        }

        private void OpenGameEditor()
        {
            SetPainting(true);
            var button = HudWidgets.Button(canvas.transform, "Return to Main Menu", "Return to Main Menu", RequestReturn);
            returnButton = (RectTransform)button.transform;
            HudWidgets.Anchor(returnButton, 1, 1);
            HudWidgets.Place(returnButton, -12, 12, 170, 34);

            leavePrompt = HudWidgets.Rect(canvas.transform, "Unsaved painter changes");
            HudWidgets.Fill(leavePrompt);
            HudWidgets.Surface(leavePrompt, new Color(0, 0, 0, .58f));
            var window = HudWidgets.Rect(leavePrompt, "Leave painter window");
            HudWidgets.Anchor(window, .5f, .5f);
            window.sizeDelta = new Vector2(380, 125);
            HudWidgets.Surface(window, HudWidgets.Graphite);
            var title = HudWidgets.Label(window, "Leave painter title", "Unsaved painter changes", 20);
            HudWidgets.Place(title.rectTransform, 14, 8, 350, 28);
            var message = HudWidgets.Label(window, "Leave painter message", "Leaving discards unsaved paint and region edits.", 15);
            HudWidgets.Place(message.rectTransform, 14, 40, 350, 28);
            var keep = HudWidgets.Button(window, "Keep painting", "Keep painting", () => leavePrompt.gameObject.SetActive(false));
            HudWidgets.Place((RectTransform)keep.transform, 14, 77, 145, 34);
            var discard = HudWidgets.Button(window, "Discard and return", "Discard and return", ReturnToGame, HudWidgets.Amber);
            HudWidgets.Place((RectTransform)discard.transform, 168, 77, 198, 34);
            leavePrompt.gameObject.SetActive(false);
        }

        private void RequestReturn()
        {
            orbiting = false;
            painting.EndBrushStroke();
            painting.UpdateBrush(previewCamera, Vector2.zero, false, false, false);
            if (!painting.HasUnsavedChanges) ReturnToGame();
            else
            {
                leavePrompt.SetAsLastSibling();
                leavePrompt.gameObject.SetActive(true);
            }
        }

        private void ReturnToGame()
        {
            if (leaving) return;
            leaving = true;
            returnToGame();
        }

        private void Start()
        {
            var shader = Resources.Load<Shader>(ShaderResource);
            foreach (var entry in MechPaintCatalog.Load()) models.Add(new Model { Entry = entry });
            // The transparent queue lets the expanded silhouette use the completed opaque depth
            // buffer without being forced through URP's depth-primed opaque pass.
            outlineMaterial = new Material(shader)
            {
                name = "Shared cel outline",
                renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent
            };
            outlineMaterial.SetShaderPassEnabled("UniversalForwardOnly", false);
            outlineMaterial.SetShaderPassEnabled("ShadowCaster", false);
            outlineMaterial.SetShaderPassEnabled("DepthOnly", false);
            outlineMaterial.SetShaderPassEnabled("DepthNormalsOnly", false);
            BuildControls();
            ResetPreview();
            if (returnToGame != null) OpenGameEditor();
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-miniature-painting") >= 0)
            {
                SetPainting(true);
                if (painting.Active) Debug.Log($"Miniature painting opened for {models[focus].Group.name} at LOD {lod}.");
            }
        }

        private bool LoadModel(Model model)
        {
            var prefab = Resources.Load<GameObject>(model.Entry.modelPath);
            if (prefab == null || !prefab.TryGetComponent<LODGroup>(out _)) return false;
            var instance = Instantiate(prefab, transform);
            instance.name = model.Entry.DisplayName;
            model.Group = instance.GetComponent<LODGroup>();
            string path = model.Entry.AssetFolder;
            model.Material = new Material(outlineMaterial.shader) { name = $"{model.Entry.chassis} cel preview" };
            model.Material.SetTexture("_AOMap", Resources.Load<Texture2D>($"{path}/AO"));
            model.Material.SetTexture("_PaintMap", Resources.Load<Texture2D>($"{path}/Paint"));
            model.Material.SetFloat("_PaintStrength", 1);
            model.Material.SetTexture("_RegionIdMap", Resources.Load<Texture2D>($"{path}/Region_ID"));
            model.Material.SetShaderPassEnabled("SRPDefaultUnlit", false);
            var levels = model.Group.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                var source = levels[i].renderers[0];
                source.sharedMaterial = model.Material;
                var child = new GameObject("Outline", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(source.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var silhouette = child.GetComponent<MeshRenderer>();
                silhouette.sharedMaterial = outlineMaterial;
                silhouette.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                silhouette.receiveShadows = false;
                silhouettes.Add(silhouette);
                levels[i].renderers = new[] { source, silhouette };
            }
            model.Group.SetLODs(levels);
            return true;
        }

        public void SelectLod(int level)
        {
            bool paintMode = painting?.Active == true;
            lod = paintMode ? 0 : Mathf.Clamp(level, -1, 2);
            SelectedModel?.ForceLOD(lod);
        }

        public void SetOutline(bool enabled)
        {
            outline = enabled;
            if (outlineCaption != null) outlineCaption.text = enabled ? "Outline on" : "Outline off";
            ApplySurface();
        }

        public void ResetPreview()
        {
            if (painting.Active) SetPainting(false);
            (yaw, pitch, zoom) = (-17, 19, 1);
            (red, green, blue) = (.49f, .56f, .57f);
            (ao, low, high, width) = (CleanAoStrength, .26f, .68f, 1);
            foreach (var (slider, value) in sliders) slider.SetValueWithoutNotify(value);
            if (focus < 0 && models.Count > 0)
                SelectFocus(Mathf.Max(0, models.FindIndex(model => model.Entry.chassisId == "locust")));
            SelectLod(0);
            SetOutline(false);
        }

        internal void SelectChassis(string chassis) => SelectFocus(models.FindIndex(model => model.Entry.chassis == chassis));

        internal void SelectAsset(string assetId) => SelectFocus(models.FindIndex(model => model.Entry.assetId == assetId));

        private void SelectFocus(int index)
        {
            if (index < 0 || index >= models.Count || index == focus) return;
            var next = models[index];
            if (next.Group == null && !LoadModel(next))
            {
                paintError.text = "This BattleMech is unavailable.";
                return;
            }
            bool paintMode = painting?.Active == true;
            if (focus >= 0)
            {
                var previous = models[focus];
                painting.ReleaseChassis();
                previous.Group.gameObject.SetActive(false);
                var old = previous.Group;
                silhouettes.RemoveAll(renderer => renderer.transform.IsChildOf(old.transform));
                Destroy(old.gameObject);
                Destroy(previous.Material);
                previous.Group = null;
                previous.Material = null;
                cleanupPending = true;
            }
            focus = index;
            zoom = 1;
            next.Group.gameObject.SetActive(true);
            chassisCaption.text = next.Entry.DisplayName;
            SelectLod(0);
            ApplySurface();
            if (paintMode) SetPainting(true);
            ApplyCamera();
        }

        internal void SetPainting(bool enable)
        {
            paintError.text = "";
            if (enable && focus >= 0)
            {
                var model = models[focus];
                try
                {
                    painting.Show(model.Group, model.Entry.chassisId, model.Entry.assetId, model.Entry.Resolution);
                }
                catch (InvalidOperationException error)
                {
                    painting.Hide();
                    paintError.text = error.Message;
                }
            }
            else painting.Hide();
            visualControls.gameObject.SetActive(!painting.Active);
            orbitHint.gameObject.SetActive(!painting.Active);
            paintCaption.text = painting.Active ? "Finish painting" : "Paint miniature";
            SelectLod(0);
        }

        private void ApplySurface()
        {
            Color color = new(red, green, blue);
            if (swatch != null) swatch.color = color;
            foreach (var model in models)
            {
                var material = model.Material;
                if (material == null) continue;
                material.SetColor("_BaseColor", color);
                material.SetFloat("_AOStrength", ao);
                material.SetFloat("_ShadowThreshold", low);
                material.SetFloat("_LightThreshold", high);
            }
            bool drawOutline = outline && width > 0;
            outlineMaterial.SetFloat("_OutlineWidth", width);
            outlineMaterial.SetFloat("_OutlineEnabled", drawOutline ? 1 : 0);
            foreach (var silhouette in silhouettes) silhouette.forceRenderingOff = !drawOutline;
        }

        private void ApplyCamera()
        {
            float offset = Mathf.Min(.38f, PanelWidth * canvas.scaleFactor / Mathf.Max(1, Screen.width));
            previewCamera.rect = new Rect(offset, 0, 1 - offset, 1);
            previewCamera.orthographicSize = .035f * zoom;
            Vector3 target = focus >= 0
                ? SelectedModel.transform.TransformPoint(SelectedModel.localReferencePoint) : new Vector3(0, .024f, 0);
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            previewCamera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * .65f, rotation);
        }

        private void Update()
        {
            if (leaving) return;
            if (leavePrompt != null && leavePrompt.gameObject.activeSelf)
            {
                if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) leavePrompt.gameObject.SetActive(false);
                return;
            }
            if (cleanupPending && (assetCleanup == null || assetCleanup.isDone))
            {
                cleanupPending = false;
                assetCleanup = Resources.UnloadUnusedAssets();
            }
            if (painting.PaletteOpen)
            {
                orbiting = false;
                if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) painting.ClosePalette();
                return;
            }
            if (picker.IsOpen)
            {
                if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) picker.Close();
                ApplyCamera();
                return;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                    orbiting = mouse.position.ReadValue().x >= previewCamera.pixelRect.xMin;
                if (!mouse.rightButton.isPressed) orbiting = false;
                if (orbiting)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    yaw = Mathf.Repeat(yaw + delta.x * .28f, 360);
                    pitch = Mathf.Clamp(pitch - delta.y * .22f, -12, 75);
                }

                if (mouse.position.ReadValue().x >= previewCamera.pixelRect.xMin)
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(-mouse.scroll.ReadValue().y * .0012f), .35f, 2.2f);
            }
            var keyboard = Keyboard.current;
            var focused = EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>();
            if (keyboard != null && focused?.isFocused != true)
            {
                bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
                if (painting.Active && control)
                {
                    if (keyboard.zKey.wasPressedThisFrame) painting.History(false);
                    else if (keyboard.yKey.wasPressedThisFrame) painting.History(true);
                }
                if (!control && keyboard.rKey.wasPressedThisFrame) ResetPreview();
                if (returnButton != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    RequestReturn();
                    return;
                }
            }
            ApplyCamera();
            if (painting.Active && painting.CanPick && mouse != null)
            {
                Vector2 pointer = mouse.position.ReadValue();
                bool overReturn = returnButton != null && RectTransformUtility.RectangleContainsScreenPoint(returnButton, pointer);
                bool inViewport = !orbiting && !overReturn && previewCamera.pixelRect.Contains(pointer);
                if (painting.SurfaceMode)
                    painting.UpdateBrush(previewCamera, pointer, inViewport, mouse.leftButton.wasPressedThisFrame,
                        mouse.leftButton.isPressed);
                else if (inViewport && mouse.leftButton.wasPressedThisFrame)
                    painting.Pick(previewCamera.ScreenPointToRay(pointer));
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) painting?.EndBrushStroke();
        }

        private void BuildControls()
        {
            var inputs = new GameObject("Preview input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            inputs.transform.SetParent(transform, false);
            var root = new GameObject("Preview controls", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.vertexColorAlwaysGammaSpace = true;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1;

            var panel = HudWidgets.Rect(root.transform, "Controls panel");
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = new Vector2(0, 1);
            panel.sizeDelta = new Vector2(PanelWidth, 0);
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            chassisCaption = Label(models.Count > 0 ? "" : "Import local painting assets via Tools.", 8, 20);
            orbitHint = Label("Right-drag to orbit  /  Scroll to zoom", 34, 13);
            var change = HudWidgets.Button(panel, "Change BattleMech", "Change BattleMech", () =>
            {
                painting.EndBrushStroke();
                if (painting.Active && painting.SurfaceMode)
                    painting.UpdateBrush(previewCamera, Vector2.zero, false, false, false);
                orbiting = false;
                picker.Open();
            });
            HudWidgets.Place((RectTransform)change.transform, 14, 60, 250, 27);
            change.interactable = models.Count > 0;
            var paintButton = HudWidgets.Button(panel, "Paint mode", "", () => SetPainting(!painting.Active), HudWidgets.Amber);
            HudWidgets.Place((RectTransform)paintButton.transform, 14, 90, 250, 28);
            paintButton.interactable = models.Count > 0;
            paintCaption = paintButton.GetComponentInChildren<HudText>();
            paintCaption.text = "Paint miniature";
            paintError = HudWidgets.Label(panel, "Paint error", "", 12, HudWidgets.Damage);
            HudWidgets.Place(paintError.rectTransform, 14, 118, 250, 23);

            painting = new MechPaintingPanel(panel);
            visualControls = HudWidgets.Rect(panel, "Appearance controls");
            HudWidgets.Place(visualControls, 0, 146, 278, 574);
            var baseLabel = HudWidgets.Label(visualControls, "Base color", "Base color", 16);
            HudWidgets.Place(baseLabel.rectTransform, 14, 0, 250, 27);
            var colorRect = HudWidgets.Rect(visualControls, "Base color swatch");
            HudWidgets.Place(colorRect, 217, 4, 47, 19);
            swatch = HudWidgets.Surface(colorRect, Color.white);
            AddSlider("Red", 30, 1, .49f, v => red = v);
            AddSlider("Green", 62, 1, .56f, v => green = v);
            AddSlider("Blue", 94, 1, .57f, v => blue = v);
            AddSlider("Baked AO", 135, 1, CleanAoStrength, v => ao = v);
            AddSlider("Shadow threshold", 167, 1, .26f, v => low = v);
            AddSlider("Light threshold", 199, 1, .68f, v => high = v);
            AddSlider("Outline width", 243, 3, 1, v => width = v);
            var outlineButton = HudWidgets.Button(visualControls, "Toggle outline", "", () => SetOutline(!outline));
            HudWidgets.Place((RectTransform)outlineButton.transform, 14, 287, 250, 32);
            outlineCaption = outlineButton.GetComponentInChildren<HudText>();
            var reset = HudWidgets.Button(visualControls, "Reset preview", "Reset defaults (R)", ResetPreview, HudWidgets.Amber);
            HudWidgets.Place((RectTransform)reset.transform, 14, 335, 250, 32);
            picker = new MechChassisPicker(root.transform, models.ConvertAll(model => model.Entry).ToArray(), SelectFocus);

            HudText Label(string value, float y, int size)
            {
                var label = HudWidgets.Label(panel, value, value, size);
                HudWidgets.Place(label.rectTransform, 14, y, 250, 27);
                return label;
            }

            void AddSlider(string title, float y, float max, float value, Action<float> changed)
            {
                var label = HudWidgets.Label(visualControls, title, title, 13);
                HudWidgets.Place(label.rectTransform, 14, y, 250, 27);
                var rect = HudWidgets.Rect(visualControls, title + " slider");
                HudWidgets.Place(rect, 128, y + 5, 135, 17);
                HudWidgets.Surface(rect, HudWidgets.Background);
                var handleArea = HudWidgets.Rect(rect, "Handle area");
                HudWidgets.Fill(handleArea, 7);
                var handle = HudWidgets.Rect(handleArea, "Handle");
                handle.sizeDelta = new Vector2(13, 13);
                var handleImage = HudWidgets.Surface(handle, HudWidgets.Amber);
                var slider = rect.gameObject.AddComponent<Slider>();
                slider.maxValue = max;
                slider.handleRect = handle;
                slider.targetGraphic = handleImage;
                slider.value = value;
                slider.onValueChanged.AddListener(v => { changed(v); ApplySurface(); });
                sliders.Add((slider, value));
            }
        }

        private void OnDestroy()
        {
            painting?.Dispose();
            foreach (var model in models)
                if (model.Material != null) Destroy(model.Material);
            if (outlineMaterial != null) Destroy(outlineMaterial);
        }
    }
}
