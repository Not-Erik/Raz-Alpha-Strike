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

        internal void Add(string group, IReadOnlyList<AbilityTag> abilitiesInGroup, string inactiveReason = null)
        {
            if (abilitiesInGroup == null || abilitiesInGroup.Count == 0) return;
            var label = HudWidgets.Label(abilityContent, group, group, 12, HudWidgets.Secondary);
            tags.Add((label.rectTransform, 27, false));
            foreach (var tag in abilitiesInGroup)
            {
                if (string.IsNullOrWhiteSpace(tag.Code)) continue;
                string explanation = inactiveReason == null ? tag.Explanation : $"{tag.Explanation}\nInactive: {inactiveReason}";
                var button = HudWidgets.Button(abilityContent, tag.Code, tag.Code,
                    () => showExplanation(explanation), inactiveReason == null ? HudWidgets.Amber : HudWidgets.Secondary);
                button.GetComponentInChildren<HudText>().fontSize = 12;
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = explanation;
                hint.Show = showHint;
                tags.Add(((RectTransform)button.transform, Mathf.Max(30, tag.Code.Length * 8 + 10), true));
            }
        }

        internal void Layout(float width)
        {
            float x = 0, y = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float w = Mathf.Min(width, tag.Width);
                float next = !tag.Button && i + 1 < tags.Count ? Mathf.Min(width, tags[i + 1].Width) + 3 : 0;
                if (x > 0 && x + w + next > width) { x = 0; y += AbilityRow + AbilityRowGap; }
                HudWidgets.Place(tag.Rect, x, y, w, AbilityRow);
                x += w + 3;
            }
            abilityContent.sizeDelta = new Vector2(0, tags.Count == 0 ? 0 : y + AbilityRow);
        }


    }
}
