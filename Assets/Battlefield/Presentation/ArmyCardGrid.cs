using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyCardGrid
    {
        private const float Gap = 5, Scrollbar = 14;
        private readonly ScrollRect scroll;
        private readonly RectTransform content, marker;
        private readonly List<ArmyUnitCard> cards = new();
        private readonly List<float> starts = new(), heights = new();
        private readonly HashSet<Guid> collapsed = new();
        private readonly LocalUnitDatabase catalog;
        private readonly Action<ArmySlot> select, editPilot;
        private readonly Action<string> hint, explain;
        private readonly ArmyDragSurface drag;
        private readonly Func<ArmySlot, PointerEventData, bool> begin;
        private ArmyDraft draft;
        private ArmySlot selected;
        private bool trained, layingOut;
        private float cardWidth;
        private int visibleStart = -1, visibleEnd = -1;

        internal RectTransform Root => (RectTransform)scroll.transform;

        internal ArmyCardGrid(RectTransform parent, LocalUnitDatabase catalog, Action<ArmySlot> select,
            Action<ArmySlot> editPilot, Action<string> hint, Action<string> explain,
            ArmyDragSurface drag = null, Func<ArmySlot, PointerEventData, bool> begin = null)
        {
            this.catalog = catalog;
            this.select = select;
            this.editPilot = editPilot;
            this.hint = hint;
            this.explain = explain;
            this.drag = drag;
            this.begin = begin;
            scroll = BrowserList.CreateScroll(parent, "Army roster", out content);
            scroll.scrollSensitivity = 105;
            scroll.onValueChanged.AddListener(_ => { if (!layingOut) BindVisible(); });
            marker = HudWidgets.Rect(content, "Unit insertion marker");
            HudWidgets.Surface(marker, HudWidgets.Amber).raycastTarget = false;
            marker.gameObject.SetActive(false);
        }

        internal void Layout(float x, float y, float width, float height)
        {
            HudWidgets.Place(Root, x, y, width, height);
            cardWidth = Mathf.Max(100, width - Scrollbar);
            Reflow(reset: false);
        }

        internal void Bind(ArmyDraft draft, ArmySlot selection, bool pilotAbilities, bool reset)
        {
            this.draft = draft;
            selected = selection;
            trained = pilotAbilities;
            Reflow(reset);
        }

        internal int InsertionIndex(Vector2 screenPoint, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPoint, camera, out var local);
            float y = -local.y;
            for (int i = 0; i < starts.Count; i++)
                if (y < starts[i] + heights[i] / 2) return i;
            return starts.Count;
        }

        internal void ShowInsertion(int? index)
        {
            marker.gameObject.SetActive(index.HasValue);
            if (index is not int at) return;
            float y = at == 0 ? 0 : at < starts.Count ? starts[at] - Gap / 2 : content.sizeDelta.y - 3;
            HudWidgets.Place(marker, 0, Mathf.Max(0, y), cardWidth, 3);
            marker.SetAsLastSibling();
        }

        internal void AutoScroll(Vector2 point, Camera camera, float delta)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, point, camera)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(scroll.viewport, point, camera, out var local);
            const float edge = 44, speed = 620;
            float fromTop = scroll.viewport.rect.yMax - local.y;
            float fromBottom = local.y - scroll.viewport.rect.yMin;
            float direction = Mathf.Clamp01(1 - fromBottom / edge) - Mathf.Clamp01(1 - fromTop / edge);
            if (direction == 0) return;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y + direction * speed * delta,
                0, Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height)));
            BindVisible();
        }

        private void Toggle(ArmySlot slot)
        {
            if (slot == null) return;
            if (!collapsed.Add(slot.Id)) collapsed.Remove(slot.Id);
            hint(null);
            Reflow(reset: false);
        }

        private void Reflow(bool reset)
        {
            layingOut = true;
            starts.Clear();
            heights.Clear();
            float y = 0;
            if (draft != null)
                foreach (var slot in draft.Slots)
                {
                    float height = collapsed.Contains(slot.Id) ? ArmyUnitCard.HeaderHeight : ArmyUnitCard.ExpandedHeight;
                    starts.Add(y);
                    heights.Add(height);
                    y += height + Gap;
                }
            content.sizeDelta = new Vector2(0, Mathf.Max(0, y - Gap));
            float limit = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
            if (reset) scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, reset ? 0 : Mathf.Clamp(content.anchoredPosition.y, 0, limit));
            layingOut = false;
            BindVisible(force: true);
        }

        private void BindVisible(bool force = false)
        {
            float top = content.anchoredPosition.y, bottom = top + scroll.viewport.rect.height;
            int first = 0;
            while (first < starts.Count && starts[first] + heights[first] < top) first++;
            int last = first;
            while (last < starts.Count && starts[last] < bottom) last++;
            if (!force && first == visibleStart && last == visibleEnd) return;
            (visibleStart, visibleEnd) = (first, last);
            int used = 0;
            for (int index = first; index < last; index++)
            {
                var slot = draft.Slots[index];
                if (used == cards.Count) cards.Add(new ArmyUnitCard(content, select, Toggle, editPilot, hint, explain, drag, begin));
                var card = cards[used++];
                HudWidgets.Place(card.Root, 0, starts[index], cardWidth, heights[index]);
                card.Bind(slot, selected == slot, !collapsed.Contains(slot.Id), trained, draft.GroupLabel(index), draft.EntryBlock(slot), catalog, cardWidth);
            }
            for (int index = used; index < cards.Count; index++)
                if (cards[index].Slot != null) cards[index].Recycle();
        }
    }
}
