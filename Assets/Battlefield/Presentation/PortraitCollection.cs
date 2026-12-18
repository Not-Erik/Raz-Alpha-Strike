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

        [Serializable] internal sealed class Asset
        {
            public string id, category, sprite, mask, hairPolicy, layerRole;
            public string[] slots, compatibleHeadFamilies, compatibleMouthIds, conflictsWithIds, pairedPartIds,
                hiddenCategories, compatibleHairIds;
            public int sortingOrder;
            public float midtone, highlightStrength;

            internal string TextureKey(string path) => ResourcePath + path.Substring(0, path.Length - 4);
            internal bool Fits(string head, string mouth) => Includes(compatibleHeadFamilies, head) &&
                Includes(compatibleMouthIds, mouth);
        }

        [Serializable] private sealed class Manifest
        {
            public string background;
            public string[] colorSlots;
            public Asset[] assets;
        }

        private static readonly (string Category, string Label, bool Optional)[] Categories =
        {
            ("Bases", "Head", false), ("Clothing", "Clothing", false), ("Eyes", "Eyes", false),
            ("Eyebrows", "Eyebrows", false), ("Noses", "Nose", false), ("Mouths", "Mouth", false),
            ("Hair", "Hair", true), ("FacialHair", "Facial hair", true), ("Details", "Details", true),
            ("Glasses", "Glasses", true), ("Cybernetics", "Cybernetics", true), ("Headgear", "Headgear", true)
        };

        internal static readonly string[] SkinPalette = { "pale", "peach", "sand", "copper", "brown", "umber", "ebony" };
        internal static readonly string[] EyePalette = { "hazel", "blue", "green", "slate", "amber", "dark", "ice", "olive", "umber" };
        internal static readonly string[] HairPalette = { "dark", "brown", "ash", "gold", "auburn", "silver", "blue", "violet", "umber", "ebony", "copper" };
        internal static readonly string[] EquipmentPalette = { "slate", "dark", "olive", "tan", "red", "blue", "silver", "gold", "umber" };

        private readonly Dictionary<string, Asset> assets;
        internal PortraitCatalog.Layer[] Layers { get; }
        internal Color Background { get; }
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
            Background = ColorUtility.TryParseHtmlString(manifest.background, out var background) ? background : new Color32(56, 60, 66, 255);
            var layers = new List<PortraitCatalog.Layer>();
            foreach (var (category, label, optional) in Categories)
            {
                var choices = manifest.assets.Where(asset => asset.category == category && asset.layerRole != "rear")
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

        private static string PartLabel(string value) =>
            System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace("_front", "").Replace('_', ' '));

        private static bool Includes(string[] options, string id) => options == null || Array.IndexOf(options, id) >= 0;
        private Asset Get(string id) => string.IsNullOrEmpty(id) ? null : assets.GetValueOrDefault(id);
        private static bool Conflicts(Asset a, Asset b) =>
            a != null && b != null && (Array.IndexOf(a.conflictsWithIds ?? Array.Empty<string>(), b.id) >= 0 ||
                Array.IndexOf(b.conflictsWithIds ?? Array.Empty<string>(), a.id) >= 0);

        internal bool IsModern(IReadOnlyList<PortraitLayerChoice> portrait) =>
            !string.IsNullOrEmpty(PortraitCatalog.FindChoice(portrait, "Bases").VariantId);

        internal PortraitCatalog.Variant[] Choices(PortraitCatalog.Layer layer, IReadOnlyList<PortraitLayerChoice> current)
        {
            if (layer.palette.Length != 0) return layer.variants;
            string head = PortraitCatalog.FindChoice(current, "Bases").VariantId;
            string mouth = PortraitCatalog.FindChoice(current, "Mouths").VariantId;
            var chosen = current?.Where(item => item.LayerId != layer.id).Select(item => Get(item.VariantId)).ToArray() ?? Array.Empty<Asset>();
            return layer.variants.Where(option => option.id == None || layer.id == "Bases" ||
                Get(option.id).Fits(HeadFamily(head), mouth) && !chosen.Any(other => Conflicts(Get(option.id), other))).ToArray();
        }

        internal PortraitLayerChoice[] Normalize(IReadOnlyList<PortraitLayerChoice> current, System.Random random)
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
                        color = RandomColor(layer, result, random);
                    }
                    else if (!layer.palette.Contains(color)) color = layer.palette[0];
                    result.Add(new PortraitLayerChoice(layer.id, "color", color));
                    continue;
                }
                var choices = Choices(layer, result);
                if (choices.Length == 0) continue;
                var variant = choices.FirstOrDefault(choice => choice.id == prior.VariantId) ?? choices[0];
                if (random != null)
                    variant = choices[choices[0].id == None && random.Next(3) != 0 ? 0 : random.Next(choices.Length)];
                result.Add(new PortraitLayerChoice(layer.id, variant.id, null));
            }
            return result.ToArray();
        }

        private static readonly int[] SkinWeights = { 7, 12, 21, 19, 18, 12, 11 };
        private static readonly int[] LightHairWeights = { 14, 24, 12, 14, 8, 6, 1, 1, 12, 12, 6 };
        private static readonly int[] DeepHairWeights = { 29, 18, 6, 4, 5, 6, 1, 1, 14, 24, 7 };

        private static string RandomColor(PortraitCatalog.Layer layer, IReadOnlyList<PortraitLayerChoice> result, System.Random random)
        {
            if (layer.id == "tint:skin") return Weighted(layer.palette, SkinWeights, random);
            if (layer.id == "tint:hairPrimary")
            {
                string skin = PortraitCatalog.FindChoice(result, "tint:skin").ColorId;
                return Weighted(layer.palette, skin is "pale" or "peach" or "sand" ? LightHairWeights : DeepHairWeights, random);
            }
            if (layer.id is "tint:hairSecondary" or "tint:hairTertiary")
            {
                if (random.Next(8) != 0) return PortraitCatalog.FindChoice(result, "tint:hairPrimary").ColorId;
                return Weighted(layer.palette, LightHairWeights, random);
            }
            return layer.palette[random.Next(layer.palette.Length)];
        }

        private static string Weighted(string[] colors, int[] weights, System.Random random)
        {
            int roll = random.Next(weights.Sum());
            for (int i = 0; i < colors.Length; i++)
            {
                roll -= weights[i];
                if (roll < 0) return colors[i];
            }
            return colors[^1];
        }

        internal Asset[] Composition(IReadOnlyList<PortraitLayerChoice> normalized)
        {
            var headgear = Get(PortraitCatalog.FindChoice(normalized, "Headgear").VariantId);
            var layers = new List<Asset>();
            foreach (var choice in normalized)
            {
                var asset = Get(choice.VariantId);
                if (asset == null || headgear?.hiddenCategories?.Contains(asset.category) == true) continue;
                if (asset.category == "Hair" && headgear?.hairPolicy == "compatibleOnly" &&
                    headgear.compatibleHairIds?.Contains(asset.id) != true) continue;
                layers.Add(asset);
                foreach (string pair in asset.pairedPartIds ?? Array.Empty<string>())
                    if (Get(pair) is { layerRole: "rear" } rear) layers.Add(rear);
            }
            return layers.OrderBy(asset => asset.sortingOrder).ToArray();
        }

        private static string HeadFamily(string id) => id != null && id.StartsWith("head_", StringComparison.Ordinal)
            ? id.Substring(5) : null;
    }
}
