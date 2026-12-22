using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class UnitPiece : MonoBehaviour
    {
        private MeshRenderer ring;
        private Material selection;
        private Material targetOutline;
        private bool outlinesVisible = true;
        private bool selected;
        private Transform model;
        private Bounds modelBounds;
        private MechGameplayVisuals.VisualSet prepared;
        internal bool HasPreparedModel => prepared != null;
        internal Bounds ModelBounds => modelBounds;
        private float fallFrom, fallTo, fallDuration, fallTime;
        internal Vector3 FocusPoint => State.Definition.Profile?.IsVtol == true ? model.position : transform.position;
        private MeshRenderer[] heatRenderers;
        private Light heatLight;
        private int litHeatStage = -1;
        private float heatLightScale;
        private MaterialPropertyBlock heatProperties;
        private Color glow = Color.clear;
        private bool glowInitialized;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        internal PlaybackSpeed HeatPlayback { get; set; } = PlaybackSpeed.Normal;
        internal float EffectScale => Mathf.Max(0.15f, modelBounds.size.y / (2 * BattlefieldView.ElevationStep));
        private float wobbleStart, wobbleDuration, wobbleSide;
        internal const float PreviousBaseHeight = .12f;
        internal const float BaseHeight = PreviousBaseHeight * 1.25f;
        internal const float SelectionRadius = .89f;

        public UnitState State { get; private set; }
        internal bool IsMovementGhost { get; private set; }

        public void Initialize(UnitState state, Mesh[] models, Mesh hex, Material body,
            Material amber, bool ghost = false, Mesh proxyBox = null)
        {
            State = state;
            IsMovementGhost = ghost;
            selection = amber;
            Face(state.Facing);

            MiniatureBase.Attach(transform, "Team base", .80f, BaseHeight, state.Team, ghost);
            if (!ghost)
            {
                ring = AddMesh("Selection rim", hex, amber, new Vector3(0, 0.035f, 0), new Vector3(SelectionRadius, 0.03f, SelectionRadius));
                ring.enabled = false;
            }

            model = new GameObject("Model pivot").transform;
            model.SetParent(transform, false);
            float legacyHeight = models == null ? 2 * BattlefieldView.ElevationStep : models[0].bounds.size.y;
            float pickHeight = legacyHeight;
            float? classHeight = state.Definition.Profile?.Kind == UnitKind.BattleMech
                ? MechGameplayVisuals.HeightMm(state.Definition.Id, state.Definition.Profile.Size) : null;
            if (MechGameplayVisuals.TryAttach(state.Definition, model, ghost ? body : null, out var miniature))
            {
                prepared = miniature.Source;
                modelBounds = miniature.Bounds;
            }
            else if (proxyBox != null && (state.Definition.Profile?.IsInfantry == true || state.Definition.Profile?.Kind is
                UnitKind.IndustrialMech or UnitKind.CombatVehicle or UnitKind.SupportVehicle or UnitKind.Vtol))
            {
                BuildGroundProxy(proxyBox, body);
                pickHeight = modelBounds.size.y;
            }
            else if (models == null)
            {
                float height = 2 * BattlefieldView.ElevationStep;
                var proxy = AddMesh("Private model unavailable", hex, body, new Vector3(0, BaseHeight + height, 0),
                    new Vector3(.32f, height, .32f)).transform;
                proxy.SetParent(model, false);
                modelBounds = new Bounds(new Vector3(0, BaseHeight + height * .5f, 0), new Vector3(.64f, height, .64f));
                if (classHeight.HasValue)
                {
                    var bounds = MechGameplayVisuals.TransformBounds(proxy, hex.bounds, model);
                    float fit = MechGameplayVisuals.ClassScale(bounds.size.y, classHeight.Value, MechGameplayVisuals.UnityPerMm, BaseHeight);
                    proxy.localScale *= fit;
                    proxy.localPosition = proxy.localPosition * fit + Vector3.up * (BaseHeight - bounds.min.y * fit);
                    modelBounds = new Bounds(new Vector3(bounds.center.x * fit, BaseHeight + bounds.extents.y * fit,
                        bounds.center.z * fit), bounds.size * fit);
                }
            }
            else
            {
                modelBounds = models[0].bounds;
                float scale = classHeight.HasValue ? MechGameplayVisuals.ClassScale(legacyHeight, classHeight.Value,
                    MechGameplayVisuals.UnityPerMm, BaseHeight) : 1f;
                Vector3 offset = Vector3.up * (BaseHeight - (classHeight.HasValue ? modelBounds.min.y * scale : 0));
                modelBounds = new Bounds(modelBounds.center * scale + offset, modelBounds.size * scale);
                var lod = new LOD[models.Length];
                float[] thresholds = { 0.22f, 0.10f, 0.045f, 0.001f };
                for (int i = 0; i < models.Length; i++)
                {
                    var renderer = AddMesh($"Model LOD{i}", models[i], body, offset, Vector3.one * scale);
                    renderer.transform.SetParent(model, false);
                    lod[i] = new LOD(thresholds[i], new Renderer[] { renderer });
                }
                var group = gameObject.AddComponent<LODGroup>();
                group.SetLODs(lod);
                group.RecalculateBounds();
            }

            if (ghost) return;
            if (state.TracksHeat) SetupHeat(body);
            var collider = gameObject.AddComponent<BoxCollider>();
            // Preserve the established selection volume and gameplay dimensions when art changes.
            pickHeight += PreviousBaseHeight;
            collider.center = Vector3.up * (pickHeight * 0.5f);
            collider.size = new Vector3(1.15f, pickHeight, 1.15f);
            if (state.Definition.Profile?.IsVtol == true)
            {
                collider.center = Vector3.up * PreviousBaseHeight;
                collider.size = new Vector3(1.08f, 0.19f, 1.08f);
                model.gameObject.layer = gameObject.layer;
                var modelCollider = model.gameObject.AddComponent<BoxCollider>();
                modelCollider.center = modelBounds.center;
                modelCollider.size = modelBounds.size;
            }
        }

        private void OnDestroy() => MechGameplayVisuals.Release(prepared);

        private void SetupHeat(Material body)
        {
            var lightObject = new GameObject("Heat light");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = modelBounds.center;
            heatLight = lightObject.AddComponent<Light>();
            heatLight.type = LightType.Point;
            heatLight.shadows = LightShadows.None;
            heatLight.range = 2.2f * modelBounds.size.y;
            heatLightScale = EffectScale * EffectScale;
            UpdateHeatLight((int)State.Readout.Heat);
            if (body.HasProperty(EmissionColor))
            {
                heatRenderers = model.GetComponentsInChildren<MeshRenderer>();
                heatProperties = new MaterialPropertyBlock();
            }
        }

        private void BuildGroundProxy(Mesh box, Material body)
        {
            var profile = State.Definition.Profile;
            float height = profile.Height * BattlefieldView.ElevationStep;
            void Part(string label, float x, float y, float z, float width, float tall, float length) =>
                AddMesh(label, box, body, new Vector3(x, BaseHeight + height * y, z),
                    new Vector3(width, height * tall, length)).transform.SetParent(model, false);

            if (profile.IsInfantry)
            {
                bool armor = profile.Kind == UnitKind.BattleArmor;
                for (int i = 0; i < (armor ? 2 : 3); i++)
                {
                    float x = armor ? (i - 0.5f) * 0.45f : (i - 1) * 0.28f;
                    float z = armor ? (i - 0.5f) * 0.20f : i % 2 * 0.23f - 0.12f;
                    Part(armor ? "Suit body" : "Infantry body", x, armor ? 0.48f : 0.36f, z,
                        armor ? 0.30f : 0.15f, armor ? 0.82f : 0.60f, armor ? 0.24f : 0.12f);
                    Part(armor ? "Suit helmet" : "Infantry helmet", x, armor ? 0.91f : 0.74f, z,
                        armor ? 0.20f : 0.11f, 0.18f, armor ? 0.20f : 0.11f);
                }
                modelBounds = new Bounds(new Vector3(0, BaseHeight + height / 2, 0), new Vector3(0.80f, height, 0.56f));
                return;
            }
            if (profile.IsVtol)
            {
                Part("Cab", 0, 0.47f, 0.11f, 0.44f, 0.48f, 0.63f);
                Part("Tail", 0, 0.54f, -0.42f, 0.13f, 0.19f, 0.55f);
                Part("Rotor mast", 0, 0.75f, 0.07f, 0.10f, 0.20f, 0.10f);
                Part("Rotor", 0, 0.90f, 0.07f, 1.24f, 0.07f, 0.10f);
                Part("Left skid", -0.21f, 0.09f, 0.06f, 0.08f, 0.10f, 0.77f);
                Part("Right skid", 0.21f, 0.09f, 0.06f, 0.08f, 0.10f, 0.77f);
                if (profile.HasAbility("AMP"))
                {
                    Part("Left float", -0.26f, 0.13f, 0.02f, 0.18f, 0.20f, 0.85f);
                    Part("Right float", 0.26f, 0.13f, 0.02f, 0.18f, 0.20f, 0.85f);
                }
                modelBounds = new Bounds(new Vector3(0, BaseHeight + height / 2, 0), new Vector3(1.26f, height, 1.34f));
                return;
            }
            if (profile.IsMech)
            {
                Part("Cab", 0, 0.76f, 0, 0.58f, 0.48f, 0.49f);
                Part("Tool", 0.36f, 0.60f, 0.16f, 0.15f, 0.3f, 0.50f);
                foreach (int side in new[] { -1, 1 })
                    Part("Leg", side * 0.16f, 0.30f, 0, 0.16f, 0.60f, 0.25f);
            }
            else
            {
                Part("Hull", 0, 0.44f, 0, profile.Motive == GroundMotive.Hover ? 0.82f : 0.56f, 0.46f, 0.86f);
                Part("Cab", 0, 0.81f, -0.06f, 0.43f, 0.38f, 0.43f);
                foreach (int side in new[] { -1, 1 })
                {
                    if (profile.Motive == GroundMotive.Wheeled)
                    {
                        Part("Front wheel", side * 0.32f, 0.22f, 0.32f, 0.18f, 0.44f, 0.20f);
                        Part("Rear wheel", side * 0.32f, 0.22f, -0.32f, 0.18f, 0.44f, 0.20f);
                    }
                    else Part("Motive housing", side * 0.33f, 0.17f, 0, 0.18f, 0.34f, 1.03f);
                }
            }
            modelBounds = new Bounds(new Vector3(0, BaseHeight + height / 2, 0), new Vector3(0.88f, height, 1.03f));
        }

        internal void SetFlightHeight(float localHeight) =>
            model.localPosition = Vector3.up * (localHeight - transform.localPosition.y);

        internal void FallTo(float height, PlaybackSpeed speed)
        {
            fallFrom = transform.localPosition.y + model.localPosition.y;
            fallTo = height;
            fallTime = 0;
            float rate = speed == PlaybackSpeed.Quadruple ? 4 : speed == PlaybackSpeed.Double ? 2 : 1;
            fallDuration = speed == PlaybackSpeed.Instant ? 0 : 0.28f / rate;
            if (fallDuration == 0) SetFlightHeight(height);
        }

        internal void ShowVisuals(bool visible)
        {
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.SetActive(visible);
        }

        internal Vector3 ImpactPoint(int index)
        {
            float Sample(float step) => Mathf.Lerp(0.16f, 0.84f, Mathf.Repeat((index + 1) * step, 1));
            return model.TransformPoint(modelBounds.min + Vector3.Scale(modelBounds.size,
                new Vector3(Sample(0.618f), Sample(0.754f), Sample(0.414f))));
        }

        internal void Wobble(float speed)
        {
            if (State.IsDestroyed || State.CrewStunned || State.Readout.Heat == HeatStage.Shutdown ||
                (State.GroundMove == 0 && State.JumpMove == 0)) return;
            wobbleStart = Time.unscaledTime;
            wobbleDuration = 0.32f / speed;
            wobbleSide = -wobbleSide;
            if (wobbleSide == 0) wobbleSide = 1;
        }

        internal void ReactToRolls(int hits, int rolls, float speed)
        {
            if (hits < rolls) Wobble(speed);
            else if (wobbleDuration > 0)
            {
                model.localRotation = Quaternion.identity;
                wobbleDuration = 0;
            }
        }

        private void LateUpdate()
        {
            UpdateHeatGlow();
            if (fallTime < fallDuration)
            {
                fallTime = Mathf.Min(fallDuration, fallTime + Time.unscaledDeltaTime);
                float progress = fallTime / fallDuration;
                SetFlightHeight(Mathf.Lerp(fallFrom, fallTo, progress * progress));
            }
            if (wobbleDuration <= 0) return;
            float t = Mathf.Clamp01((Time.unscaledTime - wobbleStart) / wobbleDuration);
            model.localRotation = Quaternion.Euler(0, 0, 5 * wobbleSide * Mathf.Sin(t * 2 * Mathf.PI) * (1 - t));
            if (t >= 1)
            {
                model.localRotation = Quaternion.identity;
                wobbleDuration = 0;
            }
        }

        private void UpdateHeatLight(int stage)
        {
            if (heatLight == null || litHeatStage == stage) return;
            litHeatStage = stage;
            heatLight.color = TacticalUnitCard.HeatColor((HeatStage)stage);
            heatLight.intensity = stage == 0 ? 0 : (0.32f + 0.34f * stage * stage) * heatLightScale;
            heatLight.enabled = stage > 0;
        }

        private void UpdateHeatGlow()
        {
            int stage = (int)State.Readout.Heat;
            UpdateHeatLight(stage);
            if (heatRenderers == null) return;
            Color target = TacticalUnitCard.HeatColor(State.Readout.Heat) * (stage == 0 ? 0.025f : 0.075f * stage * stage);
            float rate = HeatPlayback == PlaybackSpeed.Double ? 2 : HeatPlayback == PlaybackSpeed.Quadruple ? 4 : 1;
            bool settled = (target - glow).maxColorComponent < 0.001f && (glow - target).maxColorComponent < 0.001f;
            Color next = HeatPlayback == PlaybackSpeed.Instant || settled
                ? target : Color.Lerp(glow, target, 1 - Mathf.Exp(-9 * rate * Time.unscaledDeltaTime));
            if (glowInitialized && next == glow) return;
            glowInitialized = true;
            glow = next;
            foreach (var renderer in heatRenderers)
            {
                renderer.GetPropertyBlock(heatProperties);
                heatProperties.SetColor(EmissionColor, glow);
                renderer.SetPropertyBlock(heatProperties);
            }
        }

        internal void Face(HexDirection direction) => transform.localRotation = Quaternion.Euler(0, (int)direction * 60, 0);

        public void SetSelected(bool value)
        {
            selected = value;
            UpdateOutline();
        }

        internal void SetTargeted(Material material)
        {
            targetOutline = material;
            UpdateOutline();
        }

        internal void SetOutlineOption(bool enabled)
        {
            outlinesVisible = enabled;
            UpdateOutline();
        }

        private void UpdateOutline()
        {
            ring.enabled = outlinesVisible && (selected || targetOutline != null);
            ring.sharedMaterial = selected || targetOutline == null ? selection : targetOutline;
        }

        private MeshRenderer AddMesh(string label, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var piece = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetParent(transform, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = scale;
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }
    }
}
