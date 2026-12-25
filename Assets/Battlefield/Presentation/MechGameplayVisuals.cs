using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    internal static class MechGameplayVisuals
    {
        internal const float MinimumMm = 26;
        internal const float MaximumMm = 50.8f;
        internal const float UnityPerMm = BattlefieldView.ElevationStep / 25.4f;
        internal static string PaintRoot => Path.Combine(PlayerData.Root, "MiniaturePaint");

        [Serializable]
        internal sealed class Mapping
        {
            public string chassisId, chassis, weightClass, assetId, assetChassis, assetPath, confidence, reason;
            public float totalMm;
            public bool exact;
            public string[] variants, aliases, exactAssetIds;
            public VariantAsset[] variantAssets;
        }

        [Serializable]
        internal sealed class VariantAsset
        {
            public string id, assetId;
        }

        [Serializable]
        internal sealed class Override
        {
            public string chassisId, assetId, paintScheme;
            public float heightMm, uniformScale, yaw;
        }

        [Serializable]
        private sealed class Database
        {
            public int version;
            public Mapping[] entries;
        }

        [Serializable]
        private sealed class Overrides
        {
            public Override[] entries;
        }

        [Serializable]
        private sealed class VehicleCrosswalk
        {
            [Serializable] internal sealed class Row { public string id, key; }
            public int version;
            public Row[] entries;
        }

        internal sealed class VisualSet
        {
            internal GameObject Prefab;
            internal Bounds Bounds, Lod0Bounds;
            internal Material Material;
            internal Texture2D Paint, Regions, Palette;
            internal MechPatternBinding Patterns;
            internal int References;
            internal (string Asset, string Scheme) Key;
        }

        internal readonly struct Instance
        {
            internal readonly VisualSet Source;
            internal readonly Bounds Bounds;
            internal Instance(VisualSet source, Bounds bounds) => (Source, Bounds) = (source, bounds);
        }

        private static Dictionary<string, MechPaintCatalog.Entry> assets;
        private static Dictionary<string, Mapping> mappings, variantMappings;
        private static Dictionary<string, string> assetWeightClasses;
        private static Dictionary<string, string> variantSculpts;
        private static Dictionary<string, Override> overrides;
        private static Dictionary<string, MechPaintCatalog.Entry> exactStems;
        private static Dictionary<string, MechPaintCatalog.Entry> vehicleVariants, vehicleModels;
        private static readonly Dictionary<(string, string), VisualSet> sets = new();
        private static int unloadedOnFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            assets = null;
            mappings = null;
            variantMappings = null;
            assetWeightClasses = null;
            variantSculpts = null;
            overrides = null;
            exactStems = null;
            vehicleVariants = null;
            vehicleModels = null;
            sets.Clear();
            unloadedOnFrame = -1;
        }

        internal static Mapping MappingFor(string variantId)
        {
            LoadMappings();
            return variantId != null && variantMappings.TryGetValue(variantId, out var entry) ? entry : null;
        }

        internal static float HeightMm(string variantId, int size, string assetId = null)
        {
            const float lightMm = 40.64f;
            const float mediumMm = 43.18f;
            LoadMappings();
            string weight = MappingFor(variantId)?.weightClass;
            if (size == 0 && assetId != null) weight ??= assetWeightClasses.GetValueOrDefault(assetId);
            return weight switch
            {
                "Light" or "Ultra Light/PA(L)/Exoskeleton" => lightMm,
                "Medium" => mediumMm,
                "Heavy" => 45.72f,
                "Assault" or "Colossal/Super-Heavy" => 50.80f,
                _ => size switch { 1 => lightMm, 3 => 45.72f, >= 4 => 50.80f, _ => mediumMm }
            };
        }

        internal static bool IsVehicleAsset(string assetId)
        {
            LoadMappings();
            return assetId != null && assets.TryGetValue(assetId, out var asset) && asset.spanMm > 0;
        }

        internal static bool Installed(string assetId)
        {
            LoadMappings();
            return assetId != null && assets.ContainsKey(assetId);
        }

        // Existing schemes are UV-bound. Keep their sculpt when an automatic assignment changes.
        internal static string RosterAsset(UnitDefinition definition, string individual, string painted, string scheme)
        {
            if (individual != null) return individual;
            if (!string.IsNullOrWhiteSpace(scheme) && Installed(painted)) return painted;
            return definition?.VisualAsset;
        }

        internal static string CatalogAsset(CatalogUnit unit)
        {
            string assigned = DatabaseOverrides.AssignedModel(unit.Id, unit.ChassisId);
            if (assigned == null && DatabaseOverrides.Current?.Data.VariantPaint.TryGetValue(unit.Id, out var binding) == true &&
                Installed(binding.Model)) assigned = binding.Model;
            return AssetIdFor(unit.VisualSource ?? unit.Id, unit.Chassis, unit.Size ?? 2, assigned,
                unit.UnitClass is "BattleMech" or "IndustrialMech") ?? Formation(unit.UnitClass, unit.Movement, unit.Size ?? 2);
        }

        internal static float ClassScale(float boundsHeight, float totalMm, float unitsPerMm, float baseHeight) =>
            (totalMm * unitsPerMm - baseHeight) / boundsHeight;

        internal static bool TryAttach(UnitDefinition definition, Transform parent, Material ghost, out Instance visual)
        {
            visual = default;
            return definition.Profile != null &&
                TryAttach(definition.Id, definition.DisplayName, definition.Profile.Size, parent, ghost, out visual,
                    AssetIdFor(definition), definition.VisualPaint, automatic: definition.Profile.IsMech);
        }

        internal static string AssetIdFor(UnitDefinition definition, string individual = null)
        {
            if (definition == null) return null;
            var profile = definition.Profile;
            var id = AssetIdFor(definition.Id, definition.DisplayName, profile?.Size ?? 2, individual ?? definition.VisualAsset,
                profile?.IsMech == true);
            if (id != null || profile == null) return id;
            string movement = profile.Motive switch
            {
                GroundMotive.Tracked => "t", GroundMotive.Wheeled => "w", GroundMotive.Hover => "h",
                GroundMotive.Vtol => "v", GroundMotive.Motorized => "m",
                GroundMotive.Foot when definition.JumpMove > 0 => "j", GroundMotive.Foot => "f", _ => null
            };
            return Formation(profile.Kind.ToString(), movement, profile.Size);
        }

        // Handcrafted units and custom records may have no database crosswalk.
        private static string Formation(string type, string movement, int size)
        {
            var key = (type, movement) switch
            {
                ("BattleArmor", _) or ("ConventionalInfantry", "j") => "jump-infantry",
                ("ConventionalInfantry", "m") => "motorized-infantry",
                ("ConventionalInfantry", "v") => "vtol-infantry",
                ("ConventionalInfantry", "t") => "mechanized-infantry-tracked-field-gun",
                ("ConventionalInfantry", "h") => "mechanized-infantry-hover-field-gun",
                ("ConventionalInfantry", "w") => "mechanized-infantry-wheeled-field-gun",
                ("ConventionalInfantry", _) => "foot-infantry",
                ("Vtol", _) => size == 1 ? "warrior" : "yellow-jacket",
                ("CombatVehicle" or "SupportVehicle", "v") => "warrior",
                ("CombatVehicle" or "SupportVehicle", "h") => size == 1 ? "pegasus" : "drillson",
                ("CombatVehicle" or "SupportVehicle", "w") => size == 1 ? "striker" : "hetzer",
                ("CombatVehicle" or "SupportVehicle", "t") => size switch
                {
                    1 => "scorpion", 2 => "vedette-ac-turret-proxy", 3 => "manticore", _ => "demolisher"
                },
                _ => null
            };
            return key == null ? null : vehicleModels.GetValueOrDefault("vehicle-pack-" + key)?.assetId;
        }

        internal static string AssetIdFor(string variant, string name, int size, string assigned, bool automatic)
        {
            LoadMappings();
            if (assigned != null && assets.ContainsKey(assigned)) return assigned;
            if (variant != null && vehicleVariants.TryGetValue(variant, out var vehicle)) return vehicle.assetId;
            if (!automatic) return null;
            var mapping = MappingFor(variant);
            var custom = mapping != null && overrides.TryGetValue(mapping.chassisId, out var found) ? found : null;
            if (custom?.assetId is string forced && assets.ContainsKey(forced)) return forced;
            if (variant != null && variantSculpts.TryGetValue(variant, out var sculpt) && assets.ContainsKey(sculpt)) return sculpt;
            return ResolveAsset(variant, name, size, mapping)?.assetId;
        }

        internal static bool TryAttach(string variant, string name, int size, Transform parent, Material ghost, out Instance visual,
            string assigned = null, string paint = null, bool automatic = true)
        {
            visual = default;
            LoadMappings();
            var mapping = MappingFor(variant);
            var custom = mapping != null && overrides.TryGetValue(mapping.chassisId, out var found) ? found : null;
            var assetId = AssetIdFor(variant, name, size, assigned, automatic);
            var asset = assetId == null ? null : assets.GetValueOrDefault(assetId);
            if (asset == null) return false;
            // A preview can supply the resolved asset explicitly, even for a painted chassis override.
            bool useChassisPaint = assigned == null || custom?.assetId == assetId;
            string scheme = paint ?? (useChassisPaint ? custom?.paintScheme?.Trim() : null) ?? "";
            var key = (asset.assetId, scheme);
            if (!sets.TryGetValue(key, out var set))
            {
                set = LoadSet(asset, key, PaintRoot);
                if (set == null) return false;
                sets.Add(key, set);
            }

            float height = mapping?.totalMm ?? DefaultHeight(size);
            if (custom != null && Positive(custom.heightMm)) height = custom.heightMm;
            if (!Positive(height)) height = DefaultHeight(size);
            bool classHeight = automatic && (size > 0 || asset.spanMm <= 0);
            var bounds = classHeight ? set.Lod0Bounds : set.Bounds;
            float scale = classHeight ? ClassScale(bounds.size.y, HeightMm(variant, size, assetId), UnityPerMm, UnitPiece.BaseHeight) :
                asset.spanMm > 0 ? asset.FitVehicleScale(bounds.size) :
                ClampScale(bounds.size.y, Positive(custom?.uniformScale ?? 0)
                    ? custom.uniformScale : ScaleFor(bounds.size.y, height));
            var assembly = Object.Instantiate(set.Prefab, parent);
            assembly.name = asset.spanMm > 0 ? "Prepared miniature" : "Prepared BattleMech";
            float trim = custom != null && !DatabaseOverrides.HasYaw(asset.assetId) && float.IsFinite(custom.yaw) ? custom.yaw : 0;
            assembly.transform.localRotation = Quaternion.Euler(0, asset.VisualYaw + trim, 0);
            assembly.transform.localScale = Vector3.one * scale;
            assembly.transform.localPosition = Vector3.up * (UnitPiece.BaseHeight - bounds.min.y * scale);
            foreach (var collider in assembly.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            var group = assembly.GetComponent<LODGroup>();
            var levels = group.GetLODs();
            float[] transitions = { .12f, .055f, .001f };
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i].screenRelativeTransitionHeight = transitions[i];
                foreach (var renderer in levels[i].renderers) renderer.sharedMaterial = ghost ?? set.Material;
            }
            group.SetLODs(levels);
            if (ghost == null && set.Patterns?.Active == true) MechPatternBinding.SetSpace(group);
            group.RecalculateBounds();
            set.References++;
            visual = new Instance(set, TransformBounds(assembly.transform, bounds, parent));
            return true;
        }

        internal static float ScaleFor(float meshHeight, float targetMm) =>
            (Mathf.Clamp(targetMm, MinimumMm, MaximumMm) * UnityPerMm - UnitPiece.PreviousBaseHeight) / meshHeight;

        private static float ClampScale(float meshHeight, float scale) =>
            Mathf.Clamp(scale, ScaleFor(meshHeight, MinimumMm), ScaleFor(meshHeight, MaximumMm));

        private static bool Positive(float value) => float.IsFinite(value) && value > 0;
        private static float DefaultHeight(int size) => size switch { 1 => 29, 2 => 35, 3 => 42, _ => MaximumMm };

        internal static int Revision { get; private set; }

        internal static void InvalidateSavedVisuals()
        {
            sets.Clear();
            Revision++;
        }

        internal static void Release(VisualSet set)
        {
            if (set == null || --set.References > 0) return;
            if (sets.TryGetValue(set.Key, out var current) && ReferenceEquals(set, current)) sets.Remove(set.Key);
            Object.Destroy(set.Material);
            Object.Destroy(set.Paint);
            Object.Destroy(set.Regions);
            Object.Destroy(set.Palette);
            set.Patterns?.Dispose();
            set.Prefab = null;
            if (unloadedOnFrame == Time.frameCount) return;
            unloadedOnFrame = Time.frameCount;
            Resources.UnloadUnusedAssets();
        }

        private static MechPaintCatalog.Entry ResolveAsset(string variant, string name, int size, Mapping mapping)
        {
            if (mapping != null)
            {
                if (mapping.assetId != null && assets.TryGetValue(mapping.assetId, out var preferred)) return preferred;
                foreach (string id in mapping.exactAssetIds ?? Array.Empty<string>())
                    if (assets.TryGetValue(id, out var exact)) return exact;
                return DefaultMech(size);
            }
            if (exactStems.TryGetValue(Normalize(name), out var named)) return named;
            return DefaultMech(size);
        }

        private static MechPaintCatalog.Entry DefaultMech(int size)
        {
            string fallback = size switch
            {
                1 => "Locust", 2 => "Hunchback", 3 => "Timber Wolf", _ => "Atlas"
            };
            return exactStems.TryGetValue(Normalize(fallback), out var choice) ? choice :
                assets.Values.FirstOrDefault(asset => asset.spanMm == 0);
        }

        private static void LoadMappings()
        {
            if (assets != null) return;
            assets = new Dictionary<string, MechPaintCatalog.Entry>(StringComparer.Ordinal);
            exactStems = new Dictionary<string, MechPaintCatalog.Entry>(StringComparer.Ordinal);
            vehicleVariants = new Dictionary<string, MechPaintCatalog.Entry>(StringComparer.Ordinal);
            vehicleModels = new Dictionary<string, MechPaintCatalog.Entry>(StringComparer.Ordinal);
            var aliases = new HashSet<string>(StringComparer.Ordinal);
            foreach (var asset in MechPaintCatalog.Load().OrderBy(a => a.modelPath, StringComparer.Ordinal))
            {
                if (string.IsNullOrEmpty(asset.assetId) || !assets.TryAdd(asset.assetId, asset)) continue;
                if (asset.spanMm > 0)
                {
                    vehicleModels.TryAdd(asset.chassisId, asset);
                    continue;
                }
                Index(Normalize(asset.chassis), asset);
                string stem = Normalize(Path.GetFileName(asset.modelPath));
                Index(stem, asset);
                // Printed designations often omit the sculpt revision suffix.
                if (!stem.Contains("iic", StringComparison.Ordinal))
                {
                    string noRevision = stem.TrimEnd("0123456789".ToCharArray());
                    if (noRevision != stem)
                        for (int i = stem.Length - 1; i >= noRevision.Length && i > 3; i--) Index(stem[..i], asset);
                }
            }
            var packaged = Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/VehicleMappings");
            var crosswalk = packaged != null ? JsonUtility.FromJson<VehicleCrosswalk>(packaged.text) : null;
            if (crosswalk?.version == 1)
                foreach (var row in crosswalk.entries ?? Array.Empty<VehicleCrosswalk.Row>())
                    if (!string.IsNullOrWhiteSpace(row?.id) && row.key != null && vehicleModels.TryGetValue(row.key, out var model))
                        vehicleVariants.TryAdd(row.id, model);
            mappings = new Dictionary<string, Mapping>(StringComparer.Ordinal);
            variantMappings = new Dictionary<string, Mapping>(StringComparer.Ordinal);
            assetWeightClasses = new Dictionary<string, string>(StringComparer.Ordinal);
            variantSculpts = new Dictionary<string, string>(StringComparer.Ordinal);
            overrides = new Dictionary<string, Override>(StringComparer.Ordinal);
            var reviewed = Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/GameplayMappings");
            bool external = PlayerData.TestRoot == null && Array.IndexOf(Environment.GetCommandLineArgs(), "-mech-visual-map") >= 0;
            var database = reviewed == null || external ? Read<Database>(Option("-mech-visual-map", "GameplayMappings.json")) :
                JsonUtility.FromJson<Database>(reviewed.text);
            if (database?.version == 1)
                foreach (var entry in database.entries ?? Array.Empty<Mapping>())
                {
                    if (string.IsNullOrEmpty(entry?.chassisId) || !mappings.TryAdd(entry.chassisId, entry)) continue;
                    foreach (string variant in entry.variants ?? Array.Empty<string>())
                        if (!string.IsNullOrWhiteSpace(variant)) variantMappings.TryAdd(variant, entry);
                    foreach (var choice in entry.variantAssets ?? Array.Empty<VariantAsset>())
                        if (choice?.id != null && choice.assetId != null && variantMappings.GetValueOrDefault(choice.id) == entry)
                            variantSculpts.TryAdd(choice.id, choice.assetId);
                    if (Normalize(entry.chassis) == "atlas") variantMappings.TryAdd("atlas", entry);
                    foreach (string assetId in entry.exactAssetIds ?? Array.Empty<string>())
                        if (assetId != null) assetWeightClasses.TryAdd(assetId, entry.weightClass);
                    if (entry.exact && entry.assetId != null) assetWeightClasses.TryAdd(entry.assetId, entry.weightClass);
                }
            var manual = Read<Overrides>(Option("-mech-visual-overrides", "GameplayOverrides.json"));
            foreach (var entry in manual?.entries ?? Array.Empty<Override>())
                if (!string.IsNullOrWhiteSpace(entry?.chassisId)) overrides[entry.chassisId] = entry;

            void Index(string key, MechPaintCatalog.Entry asset)
            {
                if (key.Length < 4 || aliases.Contains(key)) return;
                if (exactStems.TryGetValue(key, out var existing) && existing != asset)
                {
                    exactStems.Remove(key);
                    aliases.Add(key);
                }
                else exactStems[key] = asset;
            }
        }

        private static string Normalize(string value) =>
            string.IsNullOrEmpty(value) ? "" : new string(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        private static string Option(string argument, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, argument);
            return PlayerData.TestRoot == null && index >= 0 && index + 1 < args.Length ? args[index + 1] : Path.Combine(PaintRoot, fallback);
        }

        private static T Read<T>(string path) where T : class
        {
            try { return File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) : null; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning($"BattleMech visual settings unavailable: {ex.Message}");
                return null;
            }
        }

        internal static VisualSet LoadSet(MechPaintCatalog.Entry asset, (string, string) key, string paintRoot)
        {
            var prefab = Resources.Load<GameObject>(asset.modelPath);
            var shader = Resources.Load<Shader>(MechCelPreview.ShaderResource);
            if (prefab == null || shader == null || !prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount != 3)
                return null;
            var levels = group.GetLODs();
            Bounds lod0Bounds = ModelBounds(group);
            Bounds bounds = lod0Bounds;
            foreach (var level in levels)
                foreach (var renderer in level.renderers)
                    bounds.Encapsulate(TransformBounds(renderer.transform, renderer.localBounds, prefab.transform));
            if (!Positive(lod0Bounds.size.y)) return null;

            var material = new Material(shader) { name = asset.chassis + " tactical cel", renderQueue = 2010 };
            material.SetColor("_BaseColor", new Color(.49f, .56f, .57f));
            material.SetTexture("_AOMap", Resources.Load<Texture2D>($"{asset.AssetFolder}/AO"));
            material.SetShaderPassEnabled("SRPDefaultUnlit", false);
            var set = new VisualSet { Prefab = prefab, Bounds = bounds, Lod0Bounds = lod0Bounds, Material = material, Key = key };
            var schemes = new MechPaintSchemes(paintRoot, asset.chassisId, asset.assetId, asset.Resolution);
            var templates = new MechRegionTemplates(schemes.Folder, asset.chassisId, asset.assetId, asset.Resolution);
            Color32[] colors = null;
            MechPattern[] patterns = null;
            if (!string.IsNullOrWhiteSpace(key.Item2))
            {
                try
                {
                    var paint = schemes.Load(key.Item2, out colors, out patterns);
                    set.Paint = Upload(asset.Resolution, paint, false);
                    material.SetTexture("_PaintMap", set.Paint);
                    material.SetFloat("_PaintStrength", 1);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {
                    colors = null;
                    patterns = null;
                    Debug.LogWarning($"BattleMech paint unavailable for {asset.chassis}: {ex.Message}");
                }
            }
            bool hasPattern = patterns != null && Array.Exists(patterns, value => !string.IsNullOrEmpty(value.id));
            if (!hasPattern && (colors == null || !Array.Exists(colors, color => color.a != 0))) return set;
            try
            {
                if (!templates.HasDefault) return set;
                var mask = templates.Load(MechRegionTemplates.DefaultName);
                set.Regions = Upload(asset.Resolution, mask, true);
                set.Palette = new Texture2D(MechRegionDocument.Definitions.Length, 2, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < colors.Length; i++)
                {
                    set.Palette.SetPixel(i, 0, colors[i]);
                    set.Palette.SetPixel(i, 1, MechRegionDocument.LegendColor(i));
                }
                set.Palette.Apply(false, true);
                material.SetTexture("_RegionIdMap", set.Regions);
                material.SetTexture("_RegionPalette", set.Palette);
                material.SetFloat("_RegionsEnabled", 1);
                if (hasPattern)
                {
                    set.Patterns = new MechPatternBinding(paintRoot == PaintRoot ? MechPatternLibrary.Local :
                        new MechPatternLibrary(Path.Combine(paintRoot, "Patterns")));
                    set.Patterns.Apply(material, patterns);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            { Debug.LogWarning($"BattleMech template unavailable for {asset.chassis}: {ex.Message}"); }
            return set;
        }

        private static Texture2D Upload(int size, Color32[] pixels, bool ids)
        {
            var texture = MechPaintDocument.NewTexture(size, ids);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal static Bounds ModelBounds(LODGroup model)
        {
            var renderers = model.GetLODs()[0].renderers;
            var first = renderers[0];
            var bounds = TransformBounds(first.transform, first.localBounds, model.transform);
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(TransformBounds(renderers[i].transform, renderers[i].localBounds, model.transform));
            return bounds;
        }

        internal static Bounds TransformBounds(Transform source, Bounds local, Transform target)
        {
            var transform = target.worldToLocalMatrix * source.localToWorldMatrix;
            var result = new Bounds(transform.MultiplyPoint3x4(local.min), Vector3.zero);
            for (int bits = 1; bits < 8; bits++)
                result.Encapsulate(transform.MultiplyPoint3x4(new Vector3(
                    (bits & 1) != 0 ? local.max.x : local.min.x,
                    (bits & 2) != 0 ? local.max.y : local.min.y,
                    (bits & 4) != 0 ? local.max.z : local.min.z)));
            return result;
        }
    }
}
