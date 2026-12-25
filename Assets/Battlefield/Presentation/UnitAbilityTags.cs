using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class UnitAbilityTags
    {
        private const float AbilityRow = 23 * PrototypeHud.ButtonScale;
        private const float AbilityRowGap = 2;
        internal const float ViewportHeight = 3 * AbilityRow + 2 * AbilityRowGap;
        private readonly RectTransform abilityContent;
        private readonly ScrollRect scroll;
        private readonly Action<string> showHint, showExplanation;
        private readonly List<(RectTransform Rect, float Width, bool Button)> tags = new();

        internal RectTransform Root => (RectTransform)scroll.transform;
        internal bool Empty => tags.Count == 0;

        internal UnitAbilityTags(RectTransform parent, string name, Action<string> hint, Action<string> explain,
            bool showScrollbar = false)
        {
            showHint = hint;
            showExplanation = explain;
            scroll = showScrollbar
                ? BrowserList.CreateScroll(parent, name, out abilityContent)
                : HudWidgets.Scroll(parent, name, out abilityContent).GetComponent<ScrollRect>();
            scroll.viewport.GetComponent<Image>().color = HudWidgets.Graphite;
        }

        internal void ResetScroll()
        {
            scroll.StopMovement();
            abilityContent.anchoredPosition = Vector2.zero;
        }

        internal void Clear()
        {
            foreach (var old in tags)
            {
                old.Rect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(old.Rect.gameObject);
            }
            tags.Clear();
        }

        internal void Add(string group, IReadOnlyList<AbilityTag> abilitiesInGroup, string inactiveReason = null, Color? color = null)
        {
            if (abilitiesInGroup == null || abilitiesInGroup.Count == 0) return;
            var label = HudWidgets.Label(abilityContent, group, group, 12, HudWidgets.Secondary);
            tags.Add((label.rectTransform, 27, false));
            foreach (var tag in abilitiesInGroup)
            {
                if (string.IsNullOrWhiteSpace(tag.Code)) continue;
                string explanation = inactiveReason == null ? tag.Explanation : $"{tag.Explanation}\nInactive: {inactiveReason}";
                var button = HudWidgets.Button(abilityContent, tag.Code, tag.Code,
                    () => showExplanation(explanation), inactiveReason == null ? color ?? HudWidgets.Amber : HudWidgets.Secondary);
                var caption = button.GetComponentInChildren<HudText>();
                caption.fontSize = 12;
                caption.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = explanation;
                hint.Show = showHint;
                // A freshly bound or pooled card can have no usable TMP width until its first layout pass.
                float textWidth = tag.Code.Length * 8;
                if (scroll.verticalScrollbar != null)
                    textWidth = Mathf.Max(textWidth, Mathf.Ceil(caption.preferredWidth));
                tags.Add(((RectTransform)button.transform, Mathf.Max(30, textWidth + 10), true));
            }
        }

        internal void Layout(float width) => LayoutRows(width, AbilityRow, AbilityRowGap);

        internal void LayoutThreeLines(float width, float height)
        {
            float pitch = height / 3;
            float overflow = LayoutRows(width, pitch, 0);
            bool hasOverflow = overflow > height + .01f;
            scroll.viewport.offsetMax = new Vector2(hasOverflow ? -14 : 0, 0);
            if (hasOverflow) overflow = LayoutRows(Mathf.Max(1, width - 14), pitch, 0);
            var offset = abilityContent.anchoredPosition;
            offset.y = Mathf.Clamp(offset.y, 0, Mathf.Max(0, overflow - height));
            abilityContent.anchoredPosition = offset;
        }

        private float LayoutRows(float width, float row, float gap)
        {
            float x = 0, y = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float w = Mathf.Min(width, tag.Width);
                float next = !tag.Button && i + 1 < tags.Count ? Mathf.Min(width, tags[i + 1].Width) + 3 : 0;
                if (x > 0 && x + w + next > width) { x = 0; y += row + gap; }
                HudWidgets.Place(tag.Rect, x, y, w, row - (gap == 0 ? 2 : 0));
                x += w + 3;
            }
            float height = tags.Count == 0 ? 0 : y + row;
            abilityContent.sizeDelta = new Vector2(0, height);
            return height;
        }


    }
}
