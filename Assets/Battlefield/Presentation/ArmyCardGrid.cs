using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyCardGrid
    {
        private const float Gap = 7, Scrollbar = 14;
        private readonly ScrollRect scroll;
        private readonly RectTransform content;
        private readonly List<ArmyUnitCard> cards = new();
        private readonly List<float> rowStarts = new(), rowHeights = new();
        private readonly HashSet<Guid> collapsed = new();
        private readonly LocalUnitDatabase catalog;
        private readonly Action<ArmySlot> select, editPilot;
        private readonly Action<string> hint, explain;
        private ArmyDraft draft;
        private ArmySlot selected;
        private bool trained, layingOut;
        private float cardWidth;
        private int columns = 1, visibleStart = -1, visibleEnd = -1;

        internal RectTransform Root => (RectTransform)scroll.transform;

        internal ArmyCardGrid(RectTransform parent, LocalUnitDatabase catalog, Action<ArmySlot> select,
            Action<ArmySlot> editPilot, Action<string> hint, Action<string> explain)
        {
            this.catalog = catalog;
            this.select = select;
            this.editPilot = editPilot;
            this.hint = hint;
            this.explain = explain;
            scroll = BrowserList.CreateScroll(parent, "Army roster", out content);
            scroll.scrollSensitivity = 105;
            scroll.onValueChanged.AddListener(_ =>
            {
                if (!layingOut) BindVisible();
            });
        }

        internal static int ColumnCount(float logicalWidth, int pixels)
        {
            int screenColumns = pixels >= 1760 ? 4 : pixels >= 1200 ? 3 : pixels >= 800 ? 2 : 1;
            return Mathf.Clamp(Mathf.FloorToInt((logicalWidth + Gap) / (306 + Gap)), 1, screenColumns);
        }

        internal void Layout(float x, float y, float width, float height, int pixels)
        {
            HudWidgets.Place(Root, x, y, width, height);
            float available = width - Scrollbar;
            columns = ColumnCount(available, pixels);
            cardWidth = (available - (columns - 1) * Gap) / columns;
            Reflow(reset: false);
        }

        internal void Bind(ArmyDraft draft, ArmySlot selection, bool pilotAbilities, bool reset)
        {
            this.draft = draft;
            selected = selection;
            trained = pilotAbilities;
            Reflow(reset);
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
            rowStarts.Clear();
            rowHeights.Clear();
            float y = 0;
            int count = draft?.Slots.Count ?? 0;
            for (int first = 0; first < count; first += columns)
            {
                float height = ArmyUnitCard.HeaderHeight;
                for (int index = first; index < Mathf.Min(count, first + columns); index++)
                    if (!collapsed.Contains(draft.Slots[index].Id)) height = ArmyUnitCard.ExpandedHeight;
                rowStarts.Add(y);
                rowHeights.Add(height);
                y += height + Gap;
            }
            content.sizeDelta = new Vector2(0, Mathf.Max(0, y - Gap));
            float scrollLimit = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
            if (reset) scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, reset ? 0 : Mathf.Clamp(content.anchoredPosition.y, 0, scrollLimit));
            layingOut = false;
            BindVisible(force: true);
        }

        private void BindVisible(bool force = false)
        {
            float top = content.anchoredPosition.y, bottom = top + scroll.viewport.rect.height;
            int firstRow = 0;
            while (firstRow < rowStarts.Count && rowStarts[firstRow] + rowHeights[firstRow] < top) firstRow++;
            int lastRow = firstRow;
            while (lastRow < rowStarts.Count && rowStarts[lastRow] < bottom) lastRow++;
            if (!force && firstRow == visibleStart && lastRow == visibleEnd) return;
            (visibleStart, visibleEnd) = (firstRow, lastRow);

            int used = 0;
            if (draft != null)
                for (int row = firstRow; row < lastRow; row++)
                {
                    int first = row * columns;
                    for (int column = 0; column < columns && first + column < draft.Slots.Count; column++)
                    {
                        int index = first + column;
                        var slot = draft.Slots[index];
                        if (used == cards.Count) cards.Add(new ArmyUnitCard(content, select, Toggle, editPilot, hint, explain));
                        var card = cards[used++];
                        bool expanded = !collapsed.Contains(slot.Id);
                        HudWidgets.Place(card.Root, column * (cardWidth + Gap), rowStarts[row], cardWidth,
                            expanded ? ArmyUnitCard.ExpandedHeight : ArmyUnitCard.HeaderHeight);
                        card.Bind(slot, selected == slot, expanded, trained, draft.GroupLabel(index), draft.EntryBlock(slot), catalog, cardWidth);
                    }
                }
            for (int index = used; index < cards.Count; index++)
                if (cards[index].Slot != null) cards[index].Recycle();
        }
    }
}
