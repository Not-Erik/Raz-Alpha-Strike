using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class PortraitCollection
    {
        internal const string ResourcePath = "AlphaStrikePortraitCollection/";
        internal const string ColorPrefix = "tint:";
        internal const string None = "none";
        internal const string CanopusFactionId = "mul:33";
        internal const string AnimalEars = "AnimalEars";

        [Serializable] internal sealed class Asset
        {
            public string id, category, sprite, mask, hairPolicy, layerRole;
            public string[] slots, compatibleHeadFamilies, compatibleMouthIds, conflictsWithIds, pairedPartIds,
                hiddenCategories, compatibleHairIds;
            public int sortingOrder;
            public bool deprecated;
            public float midtone, highlightStrength;

            internal string TextureKey(string path) => ResourcePath + path.Substring(0, path.Length - 4);
            internal bool Fits(string head, string mouth) => Includes(compatibleHeadFamilies, head) &&
                Includes(compatibleMouthIds, mouth);
        }

        [Serializable] private sealed class Manifest
        {
            public string[] colorSlots;
            public Asset[] assets;
        }

        private static readonly (string Category, string Label, bool Optional)[] Categories =
        {
            ("Bases", "Head", false), ("Clothing", "Clothing", false), ("Eyes", "Eyes", false),
            ("Eyebrows", "Eyebrows", false), ("Noses", "Nose", false), ("Mouths", "Mouth", false),
            ("Hair", "Hair", true), ("FacialHair", "Facial hair", true), ("Details", "Details", true),
            ("Glasses", "Glasses", true), ("Cybernetics", "Cybernetics", true),
            (AnimalEars, "Cat ears", true), ("Headgear", "Headgear", true)
        };

        internal static readonly string[] SkinPalette = { "pale", "peach", "sand", "copper", "brown", "umber", "ebony" };
        internal static readonly string[] EyePalette = { "hazel", "blue", "green", "slate", "amber", "dark", "ice", "olive", "umber" };
        internal static readonly string[] HairPalette = { "dark", "brown", "ash", "gold", "auburn", "silver", "blue", "violet", "umber", "ebony", "copper" };
        internal static readonly string[] EquipmentPalette = { "slate", "dark", "olive", "tan", "red", "blue", "silver", "gold", "umber" };

        [Serializable] private sealed class FramingCatalog
        {
            public Framing[] layers;
        }

        [Serializable] private sealed class Framing
        {
            public string id;
            public Rect bounds;
        }

        private readonly Dictionary<string, Asset> assets;
        private readonly Dictionary<string, Rect> framing;
        internal PortraitCatalog.Layer[] Layers { get; }
        internal static readonly Color32 Background = new(0x20, 0x20, 0x24, 255);
        internal IEnumerable<Asset> Assets => assets.Values;

        internal static PortraitCollection Load()
        {
            var resource = Resources.Load<TextAsset>(ResourcePath + "Definitions/portrait_catalog");
            if (resource == null)
            {
                Debug.LogWarning("Modular pilot portrait collection missing. Run AlphaStrike > Import Pilot Portrait Collection.");
                return null;
            }
            var collection = new PortraitCollection(JsonUtility.FromJson<Manifest>(resource.text));
            int variants = collection.Layers.Where(layer => layer.palette.Length == 0)
                .Sum(layer => layer.variants.Count(part => part.id != None));
            Debug.Log($"Modular pilot portraits loaded: {variants} selectable variants, {collection.assets.Count} sprite layers, " +
                $"{collection.Layers.Count(layer => layer.palette.Length != 0)} tint controls.");
            return collection;
        }

        private PortraitCollection(Manifest manifest)
        {
            assets = manifest.assets.ToDictionary(asset => asset.id, StringComparer.Ordinal);
            var bounds = Resources.Load<TextAsset>(ResourcePath + "Definitions/portrait_framing");
            framing = bounds == null ? new Dictionary<string, Rect>() :
                JsonUtility.FromJson<FramingCatalog>(bounds.text).layers.ToDictionary(layer => layer.id, layer => layer.bounds);
            var layers = new List<PortraitCatalog.Layer>();
            foreach (var (category, label, optional) in Categories)
            {
                if (category == AnimalEars && !manifest.assets.Any(asset => asset.category == AnimalEars)) continue;
                var choices = manifest.assets.Where(asset => asset.category == category && asset.layerRole != "rear" && !asset.deprecated)
                    .Select(asset => new PortraitCatalog.Variant { id = asset.id, label = PartLabel(asset.id) });
                if (optional) choices = choices.Prepend(new PortraitCatalog.Variant { id = None, label = "None" });
                layers.Add(new PortraitCatalog.Layer { id = category, label = label, variants = choices.ToArray() });
            }
            foreach (string slot in manifest.colorSlots)
                layers.Add(new PortraitCatalog.Layer
                {
                    id = ColorPrefix + slot, label = ColorSlotLabel(slot), palette = Palette(slot),
                    variants = new[] { new PortraitCatalog.Variant { id = "color", label = "" } }
                });
            Layers = layers.ToArray();
        }

        private static string[] Palette(string slot) => slot == "skin" ? SkinPalette :
            slot.StartsWith("eye", StringComparison.Ordinal) ? EyePalette :
            slot.StartsWith("hair", StringComparison.Ordinal) ? HairPalette : EquipmentPalette;

        private static string ColorSlotLabel(string slot) => slot switch
        {
            "skin" => "Skin", "eyeLeft" => "Left iris", "eyeRight" => "Right iris",
            "hairPrimary" => "Hair primary", "hairSecondary" => "Hair secondary", "hairTertiary" => "Hair tertiary",
            "helmetPrimary" => "Helmet primary", "helmetSecondary" => "Helmet secondary",
            "uniformPrimary" => "Clothing primary", "uniformSecondary" => "Clothing secondary",
            _ => slot
        };

        private static string PartLabel(string value) => value switch
        {
            "cat_ears_001" => "Upright",
            "cat_ears_002" => "Outward",
            _ => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace("_front", "").Replace('_', ' '))
        };

        internal static string CanonicalBirthplace(string value) =>
            string.Equals(value, "MOC", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "Magistracy of Canopus", StringComparison.OrdinalIgnoreCase) ? CanopusFactionId : value;

        internal static bool CanUseAnimalEars(string factionBorn) => factionBorn == CanopusFactionId;

        internal static bool IsAnimalEarsVariant(string variant) => variant is "cat_ears_001" or "cat_ears_002";

        internal static string AnimalEarsIssue(string variant, string factionBorn)
        {
            if (string.IsNullOrEmpty(variant) || variant == None) return null;
            if (!IsAnimalEarsVariant(variant)) return "Unknown cat-ear variant.";
            return CanUseAnimalEars(factionBorn) ? null : "Cat ears require Faction Born to be Magistracy of Canopus.";
        }

        private static bool Includes(string[] options, string id) => options == null || Array.IndexOf(options, id) >= 0;
        private Asset Get(string id) => string.IsNullOrEmpty(id) ? null : assets.GetValueOrDefault(id);
        private static bool Conflicts(Asset a, Asset b) =>
            a != null && b != null && (Array.IndexOf(a.conflictsWithIds ?? Array.Empty<string>(), b.id) >= 0 ||
                Array.IndexOf(b.conflictsWithIds ?? Array.Empty<string>(), a.id) >= 0);

        internal bool IsModern(IReadOnlyList<PortraitLayerChoice> portrait) =>
            !string.IsNullOrEmpty(PortraitCatalog.FindChoice(portrait, "Bases").VariantId);

        internal PortraitCatalog.Variant[] Choices(PortraitCatalog.Layer layer, IReadOnlyList<PortraitLayerChoice> current,
            string factionBorn = null)
        {
            if (layer.palette.Length != 0) return layer.variants;
            if (layer.id == AnimalEars && !CanUseAnimalEars(factionBorn))
                return layer.variants.Where(option => option.id == None).ToArray();
            string head = PortraitCatalog.FindChoice(current, "Bases").VariantId;
            string mouth = PortraitCatalog.FindChoice(current, "Mouths").VariantId;
            var chosen = current?.Where(item => item.LayerId != layer.id).Select(item => Get(item.VariantId)).ToArray() ?? Array.Empty<Asset>();
            return layer.variants.Where(option => option.id == None || layer.id == "Bases" ||
                Get(option.id).Fits(HeadFamily(head), mouth) && !chosen.Any(other => Conflicts(Get(option.id), other))).ToArray();
        }

        internal PortraitLayerChoice[] Normalize(IReadOnlyList<PortraitLayerChoice> current, System.Random random,
            PilotNameCatalog.Culture background = null, string factionBorn = null, bool rollAnimalEars = false)
        {
            var result = new List<PortraitLayerChoice>(Layers.Length);
            foreach (var layer in Layers)
            {
                var prior = PortraitCatalog.FindChoice(current, layer.id);
                if (layer.palette.Length != 0)
                {
                    string color = prior.ColorId;
                    if (random != null)
                    {
                        color = PilotNameCatalog.Shared.PortraitColor(layer.id,
                            PortraitCatalog.FindChoice(result, "tint:skin").ColorId,
                            PortraitCatalog.FindChoice(result, "tint:hairPrimary").ColorId, background, random)
                            ?? layer.palette[random.Next(layer.palette.Length)];
                    }
                    else if (!layer.palette.Contains(color)) color = layer.palette[0];
                    result.Add(new PortraitLayerChoice(layer.id, "color", color));
                    continue;
                }
                var choices = Choices(layer, result, factionBorn);
                if (choices.Length == 0) continue;
                if (random == null && Get(prior.VariantId) is { } saved && saved.category == layer.id &&
                    (saved.deprecated || layer.id == AnimalEars))
                {
                    string head = PortraitCatalog.FindChoice(result, "Bases").VariantId;
                    string mouth = PortraitCatalog.FindChoice(result, "Mouths").VariantId;
                    if (saved.Fits(HeadFamily(head), mouth) && !result.Any(part => Conflicts(saved, Get(part.VariantId))))
                    {
                        result.Add(prior);
                        continue;
                    }
                }
                var variant = choices.FirstOrDefault(choice => choice.id == prior.VariantId) ?? choices[0];
                if (random != null && (layer.id != AnimalEars || rollAnimalEars && CanUseAnimalEars(factionBorn)))
                    variant = choices[choices[0].id == None && random.Next(3) != 0 ? 0 : random.Next(choices.Length)];
                result.Add(new PortraitLayerChoice(layer.id, variant.id, null));
            }
            return result.ToArray();
        }

        internal Asset[] Composition(IReadOnlyList<PortraitLayerChoice> normalized, string factionBorn = null)
        {
            var headgear = Get(PortraitCatalog.FindChoice(normalized, "Headgear").VariantId);
            var layers = new List<Asset>();
            foreach (var choice in normalized)
            {
                var asset = Get(choice.VariantId);
                if (asset == null || headgear?.hiddenCategories?.Contains(asset.category) == true) continue;
                if (asset.category == AnimalEars && (headgear != null || AnimalEarsIssue(asset.id, factionBorn) != null)) continue;
                if (asset.category == "Hair" && headgear?.hairPolicy == "compatibleOnly" &&
                    headgear.compatibleHairIds?.Contains(asset.id) != true) continue;
                layers.Add(asset);
                foreach (string pair in asset.pairedPartIds ?? Array.Empty<string>())
                    if (Get(pair) is { layerRole: "rear" } rear) layers.Add(rear);
            }
            return layers.OrderBy(asset => asset.sortingOrder).ToArray();
        }

        internal Rect HeadshotFrame(Asset[] visible)
        {
            var min = Vector2.one;
            var max = Vector2.zero;
            foreach (var layer in visible)
            {
                if (layer.category == "Clothing") continue;
                if (!framing.TryGetValue(layer.id, out var bounds)) return new Rect(0, 0, 1, 1);
                min = Vector2.Min(min, bounds.min);
                max = Vector2.Max(max, bounds.max);
            }

            if (min.x >= max.x || min.y >= max.y) return new Rect(0, 0, 1, 1);
            var extent = max - min;
            float size = Mathf.Min(1, Mathf.Max(extent.x, extent.y) + .045f);
            var origin = (min + max - Vector2.one * size) * .5f;
            return new Rect(Mathf.Clamp(origin.x, 0, 1 - size), Mathf.Clamp(origin.y, 0, 1 - size), size, size);
        }

        private static string HeadFamily(string id) => id != null && id.StartsWith("head_", StringComparison.Ordinal)
            ? id.Substring(5) : null;
    }
}
