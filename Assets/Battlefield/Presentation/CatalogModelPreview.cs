using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CatalogModelPreview : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IDragHandler, IScrollHandler
    {
        private const int PreviewLayer = 29;
        private static int nextStage;
        private Action select;
        private bool dragged, interactive;
        private Camera preview;
        private RenderTexture texture;
        private Transform stage;
        private Transform orbitPivot;
        private Transform model;
        private MeshRenderer pedestal;
        private Team? team;
        private Material material;
        private RawImage image;
        private MechGameplayVisuals.VisualSet prepared;

        internal void Initialize(RawImage target, Action selectOnClick = null, bool orbit = false)
        {
            image = target;
            select = selectOnClick;
            interactive = orbit || select != null;
        }

        internal bool Show(CatalogUnit unit, string assetKey)
        {
            string label = string.IsNullOrEmpty(unit.Variant) ? unit.Chassis : $"{unit.Chassis} {unit.Variant}";
            string assigned = MechGameplayVisuals.CatalogAsset(unit);
            int size = unit.Size ?? 2;
            string paint = DatabaseOverrides.PaintFor(unit.Id, assigned);
            return Show(unit.UnitClass, AssetKey(assetKey, unit.GroupName == "Atlas"), unit.Id, label, size, assigned, paint);
        }

        internal static string AssetKey(string assetKey, bool atlas) =>
            string.IsNullOrWhiteSpace(assetKey) && atlas ? "Units/atlas/LOD0" : assetKey;

        internal bool Show(string unitClass, string key, string variantId = null, string chassis = null, int size = 0,
            string assigned = null, string paint = null)
        {
            if (stage == null) BuildStage();
            for (int index = model.childCount - 1; index >= 0; index--)
            {
                var old = model.GetChild(index);
                old.gameObject.SetActive(false);
                Destroy(old.gameObject);
            }
            MechGameplayVisuals.Release(prepared);
            prepared = null;
            orbitPivot.localRotation = Quaternion.Euler(0, -20, 0);
            bool classHeight = unitClass is "BattleMech" or "IndustrialMech";
            float heightMm = MechGameplayVisuals.HeightMm(variantId, size, assigned);
            const float legacyThickness = .125f;
            void SetThickness(float thickness)
            {
                var scale = pedestal.transform.localScale;
                pedestal.transform.localScale = new Vector3(scale.x, thickness, scale.z);
                pedestal.transform.localPosition = Vector3.down * thickness;
            }
            if ((assigned != null || variantId != null) &&
                MechGameplayVisuals.TryAttach(variantId, chassis, size, model, null, out var mini,
                    assigned, paint, classHeight))
            {
                prepared = mini.Source;
                var child = model.GetChild(model.childCount - 1);
                classHeight &= size > 0 || !MechGameplayVisuals.IsVehicleAsset(assigned);
                SetThickness(classHeight ? UnitPiece.BaseHeight : legacyThickness);
                float fit = classHeight ? 1f : 1.45f / Mathf.Max(mini.Bounds.size.x, mini.Bounds.size.y, mini.Bounds.size.z);
                child.localScale *= fit;
                child.localPosition = (child.localPosition -
                    new Vector3(mini.Bounds.center.x, mini.Bounds.min.y, mini.Bounds.center.z)) * fit;
                child.GetComponent<LODGroup>().ForceLOD(0);
                foreach (var renderer in child.GetComponentsInChildren<Renderer>()) renderer.gameObject.layer = PreviewLayer;
                Reveal();
                return true;
            }
            SetThickness(classHeight ? UnitPiece.BaseHeight : legacyThickness);
            Mesh mesh = string.IsNullOrWhiteSpace(key) ? null : Resources.Load<Mesh>(key) ?? Resources.Load<Mesh>(key + "/LOD0");
            if (mesh != null && mesh.bounds.size.sqrMagnitude > 0.0001f)
            {
                var bounds = mesh.bounds;
                float scale = classHeight ? MechGameplayVisuals.ClassScale(bounds.size.y, heightMm,
                    MechGameplayVisuals.UnityPerMm, UnitPiece.BaseHeight) : 1.45f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                Part(mesh, -(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)) * scale, Vector3.one * scale);
            }
            else mesh = null;
            Reveal();
            return mesh != null;
        }

        internal bool IsShowing => stage != null && stage.gameObject.activeSelf;

        internal void SetTeam(Team? value)
        {
            if (team == value) return;
            team = value;
            if (pedestal != null) MiniatureBase.SetTeam(pedestal, team);
        }

        internal void Reveal()
        {
            if (stage == null) return;
            stage.gameObject.SetActive(true);
            preview.enabled = true;
            image.enabled = true;
        }

        internal void Hide()
        {
            StopStage();
            if (image != null) image.enabled = false;
        }

        private void OnDisable() => StopStage();

        private void StopStage()
        {
            if (stage == null) return;
            preview.enabled = false;
            stage.gameObject.SetActive(false);
        }

        public void OnPointerDown(PointerEventData eventData) => dragged = false;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!dragged && eventData.button == PointerEventData.InputButton.Left) select?.Invoke();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!interactive || !isActiveAndEnabled || model == null || eventData.button != PointerEventData.InputButton.Left) return;
            dragged = true;
            orbitPivot.Rotate(0, -eventData.delta.x * 0.6f, 0, Space.Self);
            preview.enabled = true;
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (!interactive || select != null || preview == null)
            {
                ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, eventData, ExecuteEvents.scrollHandler);
                return;
            }
            preview.orthographicSize = Mathf.Clamp(preview.orthographicSize * Mathf.Pow(.88f, eventData.scrollDelta.y), .55f, 2.5f);
            preview.enabled = true;
            eventData.Use();
        }

        private void BuildStage()
        {
            stage = new GameObject("Catalog model stage").transform;
            // Preview cameras and lights share one layer but have disjoint frusta and light ranges.
            int slot = nextStage++;
            stage.position = new Vector3(300 + 18 * (slot % 32), -30, 300 + 18 * (slot / 32));
            orbitPivot = new GameObject("Catalog display orientation") { layer = PreviewLayer }.transform;
            orbitPivot.SetParent(stage, false);
            model = new GameObject("Catalog model").transform;
            model.SetParent(orbitPivot, false);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { color = HudWidgets.Secondary };
            const float thickness = .125f;
            pedestal = MiniatureBase.Attach(orbitPivot, "Preview hex base", 1, thickness, team);
            pedestal.transform.localPosition = Vector3.down * thickness;
            int resolution = interactive && select == null ? 640 : 320;
            texture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32)
                { name = "Catalog model render", filterMode = FilterMode.Bilinear };
            image.texture = texture;
            preview = new GameObject("Catalog model camera").AddComponent<Camera>();
            preview.enabled = false;
            preview.transform.SetParent(stage, false);
            preview.transform.localPosition = new Vector3(2.7f, 2.2f, 3.5f);
            preview.transform.LookAt(stage.position + Vector3.up * .65f);
            preview.orthographic = true;
            preview.orthographicSize = 1.15f;
            preview.nearClipPlane = .1f;
            preview.farClipPlane = 12;
            preview.clearFlags = CameraClearFlags.SolidColor;
            preview.backgroundColor = HudWidgets.Background;
            preview.cullingMask = 1 << PreviewLayer;
            preview.targetTexture = texture;
            var light = new GameObject("Catalog model light").AddComponent<Light>();
            light.transform.SetParent(stage, false);
            light.cullingMask = 1 << PreviewLayer;
            light.shadows = LightShadows.None;
            if (select == null)
            {
                light.type = LightType.Directional;
                light.transform.localRotation = Quaternion.Euler(35, -40, 0);
                light.intensity = 1.65f;
            }
            else
            {
                light.type = LightType.Point;
                light.transform.localPosition = new Vector3(1.7f, 2.8f, 1.9f);
                light.range = 8;
                light.intensity = 4.5f;
            }
            RenderPipelineManager.endCameraRendering += Rendered;
        }

        private void Part(Mesh mesh, Vector3 position, Vector3 scale)
        {
            var piece = new GameObject("Preview part", typeof(MeshFilter), typeof(MeshRenderer)) { layer = PreviewLayer };
            piece.transform.SetParent(model, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = scale;
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void Rendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera == preview) preview.enabled = false;
        }

        private void OnDestroy()
        {
            MechGameplayVisuals.Release(prepared);
            RenderPipelineManager.endCameraRendering -= Rendered;
            if (texture != null) texture.Release();
            Destroy(texture);
            Destroy(material);
            if (stage != null) Destroy(stage.gameObject);
        }
    }
}
