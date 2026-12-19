using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PortraitCatalog
    {
        internal sealed class Variant
        {
            public string id, label;
        }

        internal sealed class Layer
        {
            public string id, label;
            public string[] palette = Array.Empty<string>();
            public Variant[] variants = Array.Empty<Variant>();
        }

        private static readonly Dictionary<string, (string Label, string Rgb)> Palette = new()
        {
            ["slate"] = ("Slate", "#7C8797"), ["olive"] = ("Olive", "#788762"), ["blue"] = ("Steel blue", "#5A7C9C"),
            ["umber"] = ("Umber", "#655144"), ["sand"] = ("Sand", "#EDBA98"), ["copper"] = ("Copper", "#BC7856"),
            ["brown"] = ("Brown", "#966246"), ["ebony"] = ("Deep brown", "#633D33"), ["ice"] = ("Ice", "#7AA8B5"),
            ["ash"] = ("Ash", "#A8A09C"), ["pale"] = ("Pale", "#E8C4AC"), ["peach"] = ("Peach", "#E3AE92"),
            ["hazel"] = ("Hazel", "#A57643"), ["green"] = ("Green", "#689760"), ["amber"] = ("Amber", "#C98737"),
            ["dark"] = ("Dark", "#302A2B"), ["gold"] = ("Gold", "#CC9E58"), ["auburn"] = ("Auburn", "#91493D"),
            ["silver"] = ("Silver", "#C5C8CD"), ["violet"] = ("Violet", "#78539E"), ["tan"] = ("Tan", "#C4A780"),
            ["red"] = ("Red", "#A04D49")
        };

        private static PortraitCatalog shared;
        internal static PortraitCatalog Shared => shared ??= new PortraitCatalog();
        internal PortraitCollection Collection { get; } = PortraitCollection.Load();
        internal IReadOnlyList<Layer> Layers => Collection?.Layers ?? Array.Empty<Layer>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => shared = null;

        internal Variant[] Choices(string layerId, IReadOnlyList<PortraitLayerChoice> current)
        {
            var layer = Layers.FirstOrDefault(item => item.id == layerId);
            return layer == null ? Array.Empty<Variant>() : Collection.Choices(layer, current);
        }

        internal PortraitLayerChoice[] Normalize(IReadOnlyList<PortraitLayerChoice> current, System.Random random = null, PilotNameCatalog.Culture background = null)
        {
            if (Collection == null) return current?.ToArray() ?? Array.Empty<PortraitLayerChoice>();
            if (random == null && !Collection.IsModern(current) && LegacyPortrait.HasRecognizedParts(current))
                current = LegacyPortrait.Translate(current);
            return Collection.Normalize(current, random, background);
        }

        internal BattlePilot MigrateSavedPilot(BattlePilot pilot)
        {
            if (Collection == null || Collection.IsModern(pilot.Portrait) || !LegacyPortrait.HasRecognizedParts(pilot.Portrait))
                return pilot;
            var modern = Normalize(pilot.Portrait);
            return new BattlePilot(pilot.Id, pilot.Name, pilot.Callsign, pilot.Skill, pilot.Abilities,
                WithUnrecognizedParts(modern, pilot.Portrait), pilot.OriginFaction, pilot.CultureId);
        }

        internal IEnumerable<PortraitLayerChoice> WithUnrecognizedParts(IEnumerable<PortraitLayerChoice> normalized,
            IReadOnlyList<PortraitLayerChoice> original) =>
            normalized.Concat(original.Where(part => !LegacyPortrait.IsRecognized(part) && !Layers.Any(layer => string.Equals(layer.id, part.LayerId, StringComparison.OrdinalIgnoreCase))));

        internal static PortraitLayerChoice FindChoice(IReadOnlyList<PortraitLayerChoice> choices, string id)
        {
            if (choices != null)
                foreach (var choice in choices)
                    if (choice.LayerId == id) return choice;
            return default;
        }

        internal Variant Find(PortraitLayerChoice choice) => Layers.FirstOrDefault(layer => layer.id == choice.LayerId)?
            .variants.FirstOrDefault(variant => variant.id == choice.VariantId);

        internal string ColorLabel(string id) => id != null && Palette.TryGetValue(id, out var color) ? color.Label : null;
        internal Color Tint(string id) => id != null && Palette.TryGetValue(id, out var color) &&
            ColorUtility.TryParseHtmlString(color.Rgb, out var value) ? value : Color.white;
    }

    internal sealed class PilotPortraitView
    {
        private readonly ActionGlyph fallback;
        private readonly PilotPortraitImage composite;
        private IReadOnlyList<PortraitLayerChoice> active;
        private string activeName;
        internal RectTransform Root { get; }

        internal PilotPortraitView(Transform parent, bool headshot = false)
        {
            Root = HudWidgets.Rect(parent, "Pilot portrait");
            HudWidgets.Surface(Root, PortraitCollection.Background).raycastTarget = false;
            fallback = HudWidgets.Rect(Root, "Portrait unavailable").gameObject.AddComponent<ActionGlyph>();
            HudWidgets.Fill(fallback.rectTransform);
            fallback.raycastTarget = false;
            fallback.Icon = BattleAction.Pilot;
            fallback.color = HudWidgets.Secondary;
            var frame = HudWidgets.Rect(Root, "Square portrait frame");
            var aspect = frame.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var image = HudWidgets.Rect(frame, "Composited portrait");
            HudWidgets.Fill(image);
            if (!headshot)
            {
                // Keep every source layer in view and anchor the clothing at the bottom.
                image.anchorMin = new Vector2(.135f, 0);
                image.anchorMax = new Vector2(.865f, .73f);
            }
            composite = image.gameObject.AddComponent<PilotPortraitImage>();
            composite.Headshot = headshot;
            composite.raycastTarget = false;
            composite.gameObject.SetActive(false);
        }

        internal void Bind(IReadOnlyList<PortraitLayerChoice> portrait, string pilotName = null)
        {
            if (ReferenceEquals(active, portrait) && activeName == pilotName) return;
            active = portrait;
            activeName = pilotName;
            var catalog = PortraitCatalog.Shared;
            bool missingAppearance = portrait == null || portrait.Count == 0;
            bool canDraw = catalog.Collection != null && (!missingAppearance || !string.IsNullOrWhiteSpace(pilotName));
            if (canDraw)
                composite.Bind(catalog.Normalize(portrait, missingAppearance ? new System.Random(StableSeed(pilotName)) : null));
            composite.gameObject.SetActive(canDraw);
            fallback.enabled = !canDraw;
        }

        private static int StableSeed(string name)
        {
            int seed = 23;
            foreach (char character in name) seed = unchecked(seed * 31 + character);
            return seed;
        }
    }
}
