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
        private readonly List<(LODGroup Group, Material Material, Vector3 Center, string AssetFolder)> models = new();
        private readonly List<MeshRenderer> silhouettes = new();
        private readonly List<(Slider Slider, float Default)> sliders = new();
        private Material outlineMaterial;
        private Canvas canvas;
        private Image swatch;
        private HudText outlineCaption;
        private HudText lodCaption;
        private Button lodButton;
        private HudText paintCaption;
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
        private int focus;
        private int lod;
        private int previousLod;

        public int ModelCount => models.Count;
        public int SelectedLod => lod;
        public Camera PreviewCamera => previewCamera;
        internal MechPaintingPanel Painting => painting;

        public void Initialize(Camera camera) => previewCamera = camera;

        private void Start()
        {
            var shader = Resources.Load<Shader>(ShaderResource);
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
            for (int index = 0; index < Pilot.Count; index++)
            {
                var (chassis, model) = Pilot[index];
                string path = $"{ResourceRoot}/{chassis}";
                var prefab = Resources.Load<GameObject>($"{path}/{model}");
                if (prefab == null || !prefab.TryGetComponent<LODGroup>(out _)) continue;

                var instance = Instantiate(prefab, transform);
                instance.name = chassis;
                instance.transform.localPosition = new Vector3((index - 2) * .056f, 0, 0);
                var group = instance.GetComponent<LODGroup>();
                var material = new Material(shader) { name = $"{chassis} cel preview" };
                material.SetTexture("_AOMap", Resources.Load<Texture2D>($"{path}/AO"));
                material.SetTexture("_PaintMap", Resources.Load<Texture2D>($"{path}/Paint"));
                material.SetFloat("_PaintStrength", 1);
                material.SetTexture("_RegionIdMap", Resources.Load<Texture2D>($"{path}/Region_ID"));
                material.SetShaderPassEnabled("SRPDefaultUnlit", false);
                var levels = group.GetLODs();
                for (int i = 0; i < levels.Length; i++)
                {
                    var source = levels[i].renderers[0];
                    source.sharedMaterial = material;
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
                group.SetLODs(levels);

                models.Add((group, material, instance.transform.TransformPoint(group.localReferencePoint), path));
            }

            BuildControls();
            ResetPreview();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-miniature-painting") >= 0)
            {
                SetPainting(true);
                if (painting.Active) Debug.Log($"Miniature painting opened for {models[focus].Group.name} at LOD {lod}.");
            }
        }

        public void SelectLod(int level)
        {
            bool paintMode = painting?.Active == true;
            lod = paintMode ? 0 : Mathf.Clamp(level, -1, 2);
            foreach (var model in models) model.Group.ForceLOD(lod);
            if (lodCaption != null)
            {
                lodCaption.text = paintMode ? "LOD 0  ·  Painting" : lod < 0 ? "Automatic LOD" : $"LOD {lod}";
                lodButton.interactable = !paintMode;
            }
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
            SelectFocus(-1);
            SelectLod(-1);
            SetOutline(false);
        }

        internal void SelectFocus(int index)
        {
            bool paintMode = painting?.Active == true;
            if (paintMode && index < 0) SetPainting(false);
            focus = index;
            zoom = 1;
            for (int i = 0; i < models.Count; i++)
                models[i].Group.gameObject.SetActive(index < 0 || i == index);
            if (paintMode && index >= 0) SetPainting(true);
            ApplyCamera();
        }

        internal void SetPainting(bool enable)
        {
            bool wasPainting = painting.Active;
            paintError.text = "";
            if (enable && models.Count > 0)
            {
                if (focus < 0) SelectFocus(0);
                if (!wasPainting) previousLod = lod;
                var model = models[focus];
                try
                {
                    painting.Show(model.Group, model.AssetFolder);
                }
                catch (InvalidOperationException error)
                {
                    painting.Hide();
                    paintError.text = error.Message;
                }
            }
            else painting.Hide();
            visualControls.gameObject.SetActive(!painting.Active);
            paintCaption.text = painting.Active ? "Finish painting" : "Paint miniature";
            SelectLod(painting.Active ? 0 : wasPainting ? previousLod : lod);
        }

        private void ApplySurface()
        {
            Color color = new(red, green, blue);
            if (swatch != null) swatch.color = color;
            foreach (var (_, material, _, _) in models)
            {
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
            float aspect = previewCamera.pixelWidth / (float)Mathf.Max(1, previewCamera.pixelHeight);
            float fit = focus >= 0 ? .035f : Mathf.Max(.046f, .142f / aspect);
            previewCamera.orthographicSize = fit * zoom;
            Vector3 target = focus >= 0 ? models[focus].Center : new Vector3(0, .024f, 0);
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            previewCamera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * .65f, rotation);
        }

        private void Update()
        {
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
                var focused = EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>();
                if (focused?.isFocused != true && Keyboard.current?.rKey.wasPressedThisFrame == true) ResetPreview();
            }
            ApplyCamera();
            if (painting.Active && mouse != null)
            {
                Vector2 pointer = mouse.position.ReadValue();
                bool inViewport = !orbiting && previewCamera.pixelRect.Contains(pointer);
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
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1;

            var panel = HudWidgets.Rect(root.transform, "Controls panel");
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = new Vector2(0, 1);
            panel.sizeDelta = new Vector2(PanelWidth, 0);
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            Label("Clean Cel Shading", 15, 22);
            Label("Right-drag to orbit  /  Scroll to zoom", 47, 14);

            var all = HudWidgets.Button(panel, "All chassis", "All chassis", () => SelectFocus(-1));
            HudWidgets.Place((RectTransform)all.transform, 14, 83, 250, 29);
            for (int i = 0; i < models.Count; i++)
            {
                int index = i;
                string name = models[i].Group.name;
                var button = HudWidgets.Button(panel, name, name, () => SelectFocus(index));
                HudWidgets.Place((RectTransform)button.transform, 14 + (i % 2) * 126, 118 + i / 2 * 31, 122, 27);
            }
            if (models.Count != Pilot.Count) Label("Import the local painting pilot via Tools.", 180, 13);

            lodButton = HudWidgets.Button(panel, "Cycle LOD", "", () => SelectLod(lod == 2 ? -1 : lod + 1));
            HudWidgets.Place((RectTransform)lodButton.transform, 14, 218, 250, 31);
            lodCaption = lodButton.GetComponentInChildren<HudText>();
            var paintButton = HudWidgets.Button(panel, "Paint mode", "", () => SetPainting(!painting.Active), HudWidgets.Amber);
            HudWidgets.Place((RectTransform)paintButton.transform, 14, 255, 250, 31);
            paintButton.interactable = models.Count > 0;
            paintCaption = paintButton.GetComponentInChildren<HudText>();
            paintCaption.text = "Paint miniature";
            paintError = HudWidgets.Label(panel, "Paint error", "", 12, HudWidgets.Damage);
            HudWidgets.Place(paintError.rectTransform, 14, 283, 250, 23);

            painting = new MechPaintingPanel(panel);
            visualControls = HudWidgets.Rect(panel, "Appearance controls");
            HudWidgets.Place(visualControls, 0, 39, 278, 681);
            var baseLabel = HudWidgets.Label(visualControls, "Base color", "Base color", 16);
            HudWidgets.Place(baseLabel.rectTransform, 14, 263, 250, 27);
            var colorRect = HudWidgets.Rect(visualControls, "Base color swatch");
            HudWidgets.Place(colorRect, 217, 267, 47, 19);
            swatch = HudWidgets.Surface(colorRect, Color.white);
            AddSlider("Red", 293, 1, .49f, v => red = v);
            AddSlider("Green", 325, 1, .56f, v => green = v);
            AddSlider("Blue", 357, 1, .57f, v => blue = v);
            AddSlider("Baked AO", 398, 1, CleanAoStrength, v => ao = v);
            AddSlider("Shadow threshold", 430, 1, .26f, v => low = v);
            AddSlider("Light threshold", 462, 1, .68f, v => high = v);
            AddSlider("Outline width", 506, 3, 1, v => width = v);
            var outlineButton = HudWidgets.Button(visualControls, "Toggle outline", "", () => SetOutline(!outline));
            HudWidgets.Place((RectTransform)outlineButton.transform, 14, 550, 250, 32);
            outlineCaption = outlineButton.GetComponentInChildren<HudText>();
            var reset = HudWidgets.Button(visualControls, "Reset preview", "Reset defaults (R)", ResetPreview, HudWidgets.Amber);
            HudWidgets.Place((RectTransform)reset.transform, 14, 598, 250, 32);

            void Label(string value, float y, int size)
            {
                var label = HudWidgets.Label(panel, value, value, size);
                HudWidgets.Place(label.rectTransform, 14, y, 250, 27);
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
            foreach (var model in models) Destroy(model.Material);
            if (outlineMaterial != null) Destroy(outlineMaterial);
        }
    }
}
