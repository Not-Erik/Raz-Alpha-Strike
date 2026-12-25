using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal static class HudChoicePopup
    {
        internal static RectTransform Open(RectTransform parent, float width, float height, float touch, string caption,
            IEnumerable<(string Key, string Label)> options, string current, Action<string, string> choose, Action close)
        {
            var overlay = HudWidgets.Rect(parent, "Choice overlay");
            HudWidgets.Fill(overlay);
            // A scrollbar click must not bubble up to the outside-dismiss button.
            var backdrop = HudWidgets.Rect(overlay, "Dismiss choice");
            HudWidgets.Fill(backdrop);
            var outside = backdrop.gameObject.AddComponent<Button>();
            outside.targetGraphic = HudWidgets.Surface(backdrop, new Color(0, 0, 0, .57f));
            outside.transition = Selectable.Transition.None;
            outside.onClick.AddListener(() => close());
            var panel = HudWidgets.Rect(overlay, "Choose " + caption);
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            float w = Mathf.Min(475, width - 40), h = Mathf.Min(460, height - 42);
            HudWidgets.Place(panel, (width - w) / 2, (height - h) / 2, w, h);
            var heading = HudWidgets.Label(panel, "Choice title", caption, 21);
            HudWidgets.Place(heading.rectTransform, 9, 0, w - 18, 40);
            var source = new List<(string Key, string Label)>(options);
            var items = new List<(string Key, string Label)>(source);
            var picker = new BrowserList(panel, "Available options",
                i => (items[i].Label, items[i].Key == current ? HudWidgets.Amber : HudWidgets.Ink, items[i].Key == current),
                i => choose(items[i].Key, items[i].Label));
            float top = 42;
            if (source.Count > 15)
            {
                var find = HudWidgets.Input(panel, "Filter options", "Find " + caption.ToLowerInvariant(), value =>
                {
                    items.Clear();
                    foreach (var option in source)
                        if (option.Label.IndexOf(value.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) items.Add(option);
                    picker.SetCount(items.Count, true);
                });
                HudWidgets.Place((RectTransform)find.transform, 7, top, w - 14, touch);
                top += touch + 6;
            }
            HudWidgets.Place(picker.Root, 7, top, w - 14, h - top - 7);
            picker.SetCount(items.Count, true);
            return overlay;
        }
    }
}
