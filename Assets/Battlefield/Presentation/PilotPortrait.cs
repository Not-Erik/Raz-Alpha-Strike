using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PortraitCatalog
    {
        [Serializable] internal sealed class PaletteEntry
        {
            public string id, label, rgb;
        }

        [Serializable] internal sealed class Variant
        {
            public string id, label, sprite;
            public int tile = -1;
            public string[] provides, requires, excludes;

            internal bool Compatible(HashSet<string> tags) =>
                (requires == null || requires.All(tags.Contains)) &&
                (excludes == null || !excludes.Any(tags.Contains));
        }

        [Serializable] internal sealed class Layer
        {
            public string id, label;
            public string[] palette = Array.Empty<string>();
            public Variant[] variants = Array.Empty<Variant>();
        }

        [Serializable] private sealed class Manifest
        {
            public int columns, tileSize;
            public PaletteEntry[] palette = Array.Empty<PaletteEntry>();
            public Layer[] layers = Array.Empty<Layer>();
        }

        private const string ResourceDirectory = "PilotPortraits/";
        private static PortraitCatalog shared;
        private readonly Manifest manifest;
        private readonly Texture2D atlas;
        private readonly Dictionary<Variant, Sprite> sprites = new();
        internal static PortraitCatalog Shared => shared ??= new PortraitCatalog();
        internal IReadOnlyList<Layer> Layers => manifest.layers;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => shared = null;

        private PortraitCatalog()
        {
            var definition = Resources.Load<TextAsset>(ResourceDirectory + "PortraitCatalog");
            manifest = definition == null ? new Manifest() : JsonUtility.FromJson<Manifest>(definition.text);
            atlas = Resources.Load<Texture2D>(ResourceDirectory + "PlaceholderAtlas");
        }

        internal Variant[] Choices(string layerId, IReadOnlyList<PortraitLayerChoice> current)
        {
            var tags = new HashSet<string>(StringComparer.Ordinal);
            foreach (var layer in Layers)
            {
                if (layer.id == layerId) return layer.variants.Where(variant => variant.Compatible(tags)).ToArray();
                var variant = Find(layer, FindChoice(current, layer.id).VariantId);
                if (variant?.provides != null) tags.UnionWith(variant.provides);
            }
            return Array.Empty<Variant>();
        }

        internal PortraitLayerChoice[] Normalize(IReadOnlyList<PortraitLayerChoice> current, System.Random random = null)
        {
            var tags = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<PortraitLayerChoice>(Layers.Count);
            foreach (var layer in Layers)
            {
                var choices = layer.variants.Where(variant => variant.Compatible(tags)).ToArray();
                if (choices.Length == 0) continue;
                var prior = FindChoice(current, layer.id);
                var variant = random != null ? choices[random.Next(choices.Length)] :
                    choices.FirstOrDefault(choice => choice.id == prior.VariantId) ?? choices[0];
                string color = null;
                if (layer.palette.Length != 0)
                    color = random != null ? layer.palette[random.Next(layer.palette.Length)] :
                        layer.palette.Contains(prior.ColorId) ? prior.ColorId : layer.palette[0];
                result.Add(new PortraitLayerChoice(layer.id, variant.id, color));
                if (variant.provides != null) tags.UnionWith(variant.provides);
            }
            return result.ToArray();
        }

        private static PortraitLayerChoice FindChoice(IReadOnlyList<PortraitLayerChoice> choices, string id)
        {
            if (choices != null)
                foreach (var choice in choices)
                    if (choice.LayerId == id) return choice;
            return default;
        }

        private static Variant Find(Layer layer, string id) => Array.Find(layer.variants, variant => variant.id == id);
        internal Variant Find(PortraitLayerChoice choice)
        {
            var layer = Array.Find(manifest.layers, item => item.id == choice.LayerId);
            return layer == null ? null : Find(layer, choice.VariantId);
        }

        internal string ColorLabel(string id) => Array.Find(manifest.palette, color => color.id == id)?.label;
        internal Color Tint(string id)
        {
            var color = Array.Find(manifest.palette, entry => entry.id == id);
            return color != null && ColorUtility.TryParseHtmlString(color.rgb, out var value) ? value : Color.white;
        }

        internal Sprite Sprite(Variant variant)
        {
            if (variant == null) return null;
            if (sprites.TryGetValue(variant, out var sprite) && sprite != null) return sprite;
            if (!string.IsNullOrEmpty(variant.sprite))
                sprite = Resources.Load<Sprite>(variant.sprite);
            else if (atlas != null && variant.tile >= 0 && manifest.columns > 0 && manifest.tileSize > 0)
            {
                int size = manifest.tileSize, x = variant.tile % manifest.columns * size;
                int y = atlas.height - (variant.tile / manifest.columns + 1) * size;
                if (x + size <= atlas.width && y >= 0)
                    sprite = UnityEngine.Sprite.Create(atlas, new Rect(x, y, size, size), Vector2.one / 2,
                        100, 0, SpriteMeshType.FullRect);
            }
            if (sprite != null) sprites[variant] = sprite;
            return sprite;
        }
    }

    internal sealed class PilotPortraitView
    {
        private readonly ActionGlyph fallback;
        private readonly List<Image> images = new();
        private IReadOnlyList<PortraitLayerChoice> active;
        internal RectTransform Root { get; }

        internal PilotPortraitView(Transform parent)
        {
            Root = HudWidgets.Rect(parent, "Pilot portrait");
            HudWidgets.Surface(Root, Color.white).raycastTarget = false;
            fallback = HudWidgets.Rect(Root, "Portrait placeholder").gameObject.AddComponent<ActionGlyph>();
            HudWidgets.Fill(fallback.rectTransform);
            fallback.raycastTarget = false;
            fallback.Icon = BattleAction.Pilot;
            fallback.color = HudWidgets.Graphite;
        }

        internal void Bind(IReadOnlyList<PortraitLayerChoice> portrait)
        {
            if (ReferenceEquals(active, portrait)) return;
            active = portrait;
            var catalog = PortraitCatalog.Shared;
            var choices = portrait == null || portrait.Count == 0 ? Array.Empty<PortraitLayerChoice>() : catalog.Normalize(portrait);
            int visible = 0;
            foreach (var part in choices)
            {
                var sprite = catalog.Sprite(catalog.Find(part));
                if (sprite == null) continue;
                if (visible == images.Count)
                {
                    var rect = HudWidgets.Rect(Root, "Portrait sprite layer");
                    HudWidgets.Fill(rect);
                    var image = HudWidgets.Surface(rect, Color.white);
                    image.raycastTarget = false;
                    image.preserveAspect = true;
                    images.Add(image);
                }
                var target = images[visible++];
                target.sprite = sprite;
                target.color = catalog.Tint(part.ColorId);
                target.enabled = true;
            }
            for (int i = visible; i < images.Count; i++) images[i].enabled = false;
            fallback.enabled = visible == 0;
        }
    }
}
