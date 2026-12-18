using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    // The old sprites were stylized placeholders. Map known choices to the closest offered artwork.
    internal static class LegacyPortrait
    {
        private static readonly Dictionary<(string Layer, string Part), string> Parts = new()
        {
            [("background", "field")] = null, [("background", "hangar")] = null,
            [("clothing", "flight")] = "pilot_suit_m_001", [("clothing", "dress")] = "uniform_dress_001",
            [("face", "oval")] = "head_m_001", [("face", "angular")] = "head_m_002",
            [("skin", "oval")] = "head_m_001", [("skin", "angular")] = "head_m_002",
            [("eyes", "steady")] = "eyes_m_001", [("eyes", "narrow")] = "eyes_004",
            [("hair", "none")] = "none", [("hair", "crop")] = "hair_buzz_001_front", [("hair", "swept")] = "hair_sidepart_001_front",
            [("facial-hair", "none")] = "none", [("facial-hair", "stubble")] = "beard_003", [("facial-hair", "beard")] = "beard_004",
            [("accessories", "none")] = "none", [("accessories", "visor")] = "glasses_goggle_001",
            [("accessories", "headset")] = null
        };

        internal static bool IsRecognized(PortraitLayerChoice choice) => Parts.ContainsKey((choice.LayerId, choice.VariantId));
        internal static bool HasRecognizedParts(IReadOnlyList<PortraitLayerChoice> choices) => choices?.Any(IsRecognized) == true;

        internal static PortraitLayerChoice[] Translate(IReadOnlyList<PortraitLayerChoice> source)
        {
            var result = new List<PortraitLayerChoice>();
            var face = Choice("face");
            var skin = Choice("skin");
            var clothing = Choice("clothing");
            var eyes = Choice("eyes");
            var hair = Choice("hair");
            var beard = Choice("facial-hair");
            Add("Bases", Map(face) ?? Map(skin));
            Add("Clothing", Map(clothing));
            Add("Eyes", Map(eyes));
            Add("Hair", Map(hair));
            Add("FacialHair", Map(beard));
            Add("Glasses", Map(Choice("accessories")));
            Tint("skin", skin.ColorId);
            Tint("eyeLeft", eyes.ColorId);
            Tint("eyeRight", eyes.ColorId);
            foreach (var slot in new[] { "hairPrimary", "hairSecondary", "hairTertiary" })
                Tint(slot, IsRecognized(hair) && hair.VariantId != "none" ? hair.ColorId : beard.ColorId);
            Tint("uniformPrimary", clothing.ColorId);
            Tint("uniformSecondary", clothing.ColorId);
            return result.ToArray();

            PortraitLayerChoice Choice(string id) => PortraitCatalog.FindChoice(source, id);
            void Add(string category, string part)
            {
                if (part != null) result.Add(new PortraitLayerChoice(category, part, null));
            }
            void Tint(string slot, string color)
            {
                if (color != null) result.Add(new PortraitLayerChoice(PortraitCollection.ColorPrefix + slot, "color", color));
            }
        }

        private static string Map(PortraitLayerChoice choice) => Parts.GetValueOrDefault((choice.LayerId, choice.VariantId));
    }
}
