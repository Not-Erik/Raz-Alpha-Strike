using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AlphaStrike.Battlefield
{
    internal sealed class HudText : TextMeshProUGUI, ITextPreprocessor, IPointerMoveHandler, IPointerExitHandler
    {
        internal const string Symbol = "\u2B21";
        private static readonly char[] InlineSymbols = CreateInlineSymbols();

        internal Action<string> ShowHint { get; set; }
        internal string DefaultHint { get; set; }

        internal void Initialize()
        {
            font = TMP_Settings.defaultFontAsset;
            spriteAsset = TMP_Settings.defaultSpriteAsset;
            fontStyle = FontStyles.Normal;
            fontWeight = FontWeight.Regular;
            enableAutoSizing = false;
            tintAllSprites = true;
            textPreprocessor = this;
        }

        private static char[] CreateInlineSymbols()
        {
            var symbols = new char[(int)HudIcon.Count + 1];
            for (int i = 0; i < (int)HudIcon.Count; i++) symbols[i] = (char)(HudIcons.Start + i);
            symbols[^1] = Symbol[0];
            return symbols;
        }

        public string PreprocessText(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            int first = value.IndexOfAny(InlineSymbols);
            if (first < 0) return value;
            var markup = new StringBuilder(value.Length + 32);
            markup.Append(value, 0, first);
            for (int i = first; i < value.Length; i++)
            {
                char character = value[i];
                int icon = character - HudIcons.Start;
                bool movement = character == Symbol[0];
                // Explicit sprites bypass platform font fallbacks for the private-use markers.
                if (movement || (uint)icon < (int)HudIcon.Count)
                    markup.Append("<sprite index=").Append(movement ? (int)HudIcon.Count : icon).Append(" tint=1>");
                else
                    markup.Append(character);
            }
            return markup.ToString();
        }

        internal float MeasureCompactHeight(float firstLineHeight)
        {
            var face = font.faceInfo;
            float naturalLineHeight = (face.ascentLine - face.descentLine) * fontSize * face.scale / face.pointSize;
            // The face has taller line metrics than the existing slots. Reserve more room only for wrapped lines.
            float addedLinesHeight = Mathf.Max(0, Mathf.Round(preferredHeight - naturalLineHeight));
            return firstLineHeight + addedLinesHeight;
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            if (ShowHint == null) return;
            int index = TMP_TextUtilities.FindIntersectingCharacter(this, eventData.position,
                eventData.enterEventCamera, true);
            if (index >= 0 && textInfo.characterInfo[index].textElement is TMP_SpriteCharacter sprite)
            {
                int icon = (int)sprite.unicode - HudIcons.Start;
                if (icon >= 0 && icon < (int)HudIcon.Count)
                {
                    ShowHint(HudIcons.Name((HudIcon)icon));
                    return;
                }
            }
            ShowHint(DefaultHint);
        }

        public void OnPointerExit(PointerEventData eventData) => ShowHint?.Invoke(null);
    }
}
