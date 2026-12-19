using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace AlphaStrike.Battlefield
{
    internal sealed class BrowserList
    {
        private const float RowHeight = 42;
        private readonly ScrollRect scroll;
        private readonly RectTransform content;
        private readonly List<(Button Button, HudText Text, HudHint Hint, RawImage Image)> pool = new();
        private readonly Func<int, (string Text, Color Ink, bool Selected)> describe;
        private readonly Action<int> choose;
        private int count;
        private ArmyDragSurface dragSurface;
        private Func<int, PointerEventData, bool> beginDrag;
        private Func<int, string> describeHint;
        private Action<string> showHint;
        private int previousStart = -1;
        private readonly Func<int, Texture> preview;

        internal RectTransform Root => (RectTransform)scroll.transform;
        internal int PoolCount => pool.Count;

        internal void EnableDrag(ArmyDragSurface surface, Func<int, PointerEventData, bool> start)
        {
            dragSurface = surface;
            beginDrag = start;
        }

        internal void EnableHints(Func<int, string> description, Action<string> show)
        {
            describeHint = description;
            showHint = show;
        }

        internal BrowserList(RectTransform parent, string name,
            Func<int, (string Text, Color Ink, bool Selected)> describe, Action<int> choose, Func<int, Texture> preview = null)
        {
            this.describe = describe;
            this.choose = choose;
            this.preview = preview;
            scroll = CreateScroll(parent, name, out content);
            scroll.onValueChanged.AddListener(_ => Bind());
        }

        internal static ScrollRect CreateScroll(RectTransform parent, string name, out RectTransform content)
        {
            var root = HudWidgets.Scroll(parent, name, out content);
            var scroll = root.GetComponent<ScrollRect>();
            scroll.viewport.offsetMax = new Vector2(-14, 0);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0, 1);

            var barRect = HudWidgets.Rect(root, "Scrollbar");
            barRect.anchorMin = new Vector2(1, 0);
            barRect.anchorMax = Vector2.one;
            barRect.offsetMin = new Vector2(-12, 0);
            barRect.offsetMax = Vector2.zero;
            HudWidgets.Surface(barRect, HudWidgets.Background);
            var sliding = HudWidgets.Rect(barRect, "Sliding area");
            HudWidgets.Fill(sliding, 2);
            var handle = HudWidgets.Rect(sliding, "Handle");
            HudWidgets.Fill(handle);
            var ink = HudWidgets.Surface(handle, HudWidgets.Secondary);
            var bar = barRect.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle;
            bar.targetGraphic = ink;
            bar.direction = Scrollbar.Direction.BottomToTop;
            var navigation = bar.navigation;
            navigation.mode = Navigation.Mode.None;
            bar.navigation = navigation;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        internal void SetCount(int value, bool resetScroll)
        {
            count = value;
            scroll.StopMovement();
            content.sizeDelta = new Vector2(0, count * RowHeight);
            float y = resetScroll ? 0 : Mathf.Clamp(content.anchoredPosition.y, 0,
                Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height));
            content.anchoredPosition = new Vector2(0, y);
            Refresh();
        }

        internal void Refresh()
        {
            int visible = Mathf.Max(0, Mathf.CeilToInt(scroll.viewport.rect.height / RowHeight)) + 2;
            int needed = Mathf.Min(visible, count);
            while (pool.Count < needed)
            {
                int index = pool.Count;
                var button = HudWidgets.Button(content, $"{Root.gameObject.name} row {index + 1}", "",
                    () => { int row = previousStart + index; if (row >= 0 && row < count) choose(row); }, label: false);
                var rect = (RectTransform)button.transform;
                rect.anchorMax = new Vector2(1, 1);
                rect.sizeDelta = new Vector2(0, RowHeight - 2);
                var label = HudWidgets.Label(rect, "Row text", "", 17);
                label.richText = false;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                HudWidgets.Fill(label.rectTransform, 2);
                label.rectTransform.offsetMin = new Vector2(10, 2);
                label.rectTransform.offsetMax = new Vector2(-10, -2);
                if (dragSurface != null)
                    rect.gameObject.AddComponent<ArmyDragHandle>().Bind(dragSurface, data =>
                    {
                        int row = previousStart + index;
                        return row >= 0 && row < count && beginDrag(row, data);
                    });
                HudHint hint = null;
                if (describeHint != null)
                {
                    hint = button.gameObject.AddComponent<HudHint>();
                    hint.Show = showHint;
                }
                RawImage image = null;
                if (preview != null)
                {
                    image = HudWidgets.Rect(rect, "Thumbnail").gameObject.AddComponent<RawImage>();
                    image.raycastTarget = false;
                    HudWidgets.Place(image.rectTransform, 5, 4, 34, 34);
                    label.rectTransform.offsetMin = new Vector2(47, 2);
                    label.fontSize = 15;
                }
                pool.Add((button, label, hint, image));
            }
            previousStart = -1;
            Bind();
        }

        internal void RefreshPreviews()
        {
            if (preview == null || previousStart < 0) return;
            for (int i = 0; i < pool.Count && previousStart + i < count; i++)
                pool[i].Image.texture = preview(previousStart + i);
        }

        private void Bind()
        {
            int first = Mathf.Max(0, Mathf.FloorToInt(content.anchoredPosition.y / RowHeight));
            if (first == previousStart) return;
            previousStart = first;
            for (int i = 0; i < pool.Count; i++)
            {
                var row = pool[i];
                int index = first + i;
                row.Button.gameObject.SetActive(index < count);
                if (index >= count) continue;
                ((RectTransform)row.Button.transform).anchoredPosition = new Vector2(0, -index * RowHeight);
                var state = describe(index);
                row.Text.text = state.Text;
                row.Text.color = state.Ink;
                if (row.Image != null) row.Image.texture = preview(index);
                if (row.Hint != null) row.Hint.Explanation = describeHint(index);
                row.Button.targetGraphic.color = state.Selected ? HudWidgets.Title : HudWidgets.Background;
            }
        }
    }
}
