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
        private readonly List<(Button Title, Button Edit)> groupHeaders = new();
        private readonly List<float> starts = new(), heights = new();
        private readonly List<(int Slot, ForceGroup Group)> rows = new();
        private readonly Action<ForceGroup> editGroup;
        private readonly Func<ForceGroup, PointerEventData, bool> beginGroup;
        private readonly HashSet<Guid> collapsed = new();
        private readonly LocalUnitDatabase catalog;
        private readonly Action<ArmySlot> select, editPilot, editModel, paint;
        private readonly Action<string> hint, explain;
        private readonly Team team;
        private readonly ArmyDragSurface drag;
        private readonly Func<ArmySlot, PointerEventData, bool> begin;
        private ArmyDraft draft;
        private IReadOnlyList<CampaignCard> equipment;
        private ArmySlot selected;
        private bool trained, layingOut;
        private float cardWidth;
        private int visibleStart = -1, visibleEnd = -1;

        internal RectTransform Root => (RectTransform)scroll.transform;

        internal ArmyCardGrid(RectTransform parent, LocalUnitDatabase catalog, Action<ArmySlot> select,
            Action<ArmySlot> editPilot, Action<string> hint, Action<string> explain,
            ArmyDragSurface drag = null, Func<ArmySlot, PointerEventData, bool> begin = null, Action<ForceGroup> editGroup = null,
            Func<ForceGroup, PointerEventData, bool> beginGroup = null, Action<ArmySlot> editModel = null, Action<ArmySlot> paint = null,
            Team team = Team.Allied)
        {
            this.catalog = catalog;
            this.team = team;
            this.select = select;
            this.editPilot = editPilot;
            this.editModel = editModel;
            this.paint = paint;
            this.hint = hint;
            this.explain = explain;
            this.drag = drag;
            this.begin = begin;
            this.editGroup = editGroup;
            this.beginGroup = beginGroup;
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

        internal void ResizeEquipment()
        {
            float width = Mathf.Max(100, Root.rect.width - Scrollbar);
            if (equipment == null || layingOut || cardWidth == width) return;
            cardWidth = width;
            Reflow(false);
        }

        internal void BindEquipment(IReadOnlyList<CampaignCard> rows, ArmySlot selection, bool reset)
        {
            equipment = rows;
            cardWidth = Mathf.Max(100, Root.rect.width - Scrollbar);
            selected = selection;
            trained = true;
            Reflow(reset);
        }

        internal void Bind(ArmyDraft draft, ArmySlot selection, bool pilotAbilities, bool reset)
        {
            this.draft = draft;
            selected = selection;
            trained = pilotAbilities;
            Reflow(reset);
        }

        internal (int Index, Guid? Group, int Row) DropAt(Vector2 screenPoint, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPoint, camera, out var local);
            float y = -local.y;
            Guid? group = null;
            for (int i = 0; i < starts.Count; i++)
            {
                var row = rows[i];
                if (row.Slot < 0 && y >= starts[i] - Gap / 2) group = row.Group?.Id;
                if (row.Slot < 0 && y >= starts[i] - Gap / 2 && y < starts[i] + heights[i] + Gap / 2)
                {
                    for (int index = 0; index < draft.Slots.Count; index++)
                        if (draft.Slots[index].GroupId == group) return (index, group, i + 1);
                    return (draft.Slots.Count, group, i + 1);
                }
                if (row.Slot >= 0 && y < starts[i] + heights[i] / 2) return (row.Slot, row.Group?.Id, i);
            }
            return (draft?.Slots.Count ?? 0, group, rows.Count);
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
            rows.Clear();
            float y = 0;
            if (equipment != null)
            {
                for (int i = 0; i < equipment.Count; i++)
                    Add(i, null, collapsed.Contains(equipment[i].Slot.Id) ? ArmyUnitCard.HeaderHeight : ArmyUnitCard.ExpandedHeight);
            }
            else if (draft != null)
            {
                foreach (var group in draft.Groups)
                {
                    Add(-1, group, 30);
                    if (!group.Collapsed) AddMembers(group);
                }
                if (draft.Groups.Count > 0) Add(-1, null, 30);
                AddMembers(null);
            }
            content.sizeDelta = new Vector2(0, Mathf.Max(0, y - Gap));
            float limit = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
            if (reset) scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, reset ? 0 : Mathf.Clamp(content.anchoredPosition.y, 0, limit));
            layingOut = false;
            BindVisible(force: true);

            void AddMembers(ForceGroup group)
            {
                for (int i = 0; i < draft.Slots.Count; i++)
                    if (draft.Slots[i].GroupId == group?.Id)
                        Add(i, group, collapsed.Contains(draft.Slots[i].Id) ? ArmyUnitCard.HeaderHeight : ArmyUnitCard.ExpandedHeight);
            }

            void Add(int slot, ForceGroup group, float height)
            {
                rows.Add((slot, group));
                starts.Add(y);
                heights.Add(height);
                y += height + Gap;
            }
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
            int used = 0, usedGroups = 0;
            for (int index = first; index < last; index++)
            {
                var row = rows[index];
                if (row.Slot < 0)
                {
                    BindGroup(usedGroups++, row.Group, starts[index]);
                    continue;
                }
                var slot = equipment == null ? draft.Slots[row.Slot] : equipment[row.Slot].Slot;
                if (used == cards.Count) cards.Add(new ArmyUnitCard(content, select, Toggle, editPilot, hint, explain, drag, begin, editModel, paint, team));
                var card = cards[used++];
                HudWidgets.Place(card.Root, 0, starts[index], cardWidth, heights[index]);
                card.Bind(slot, equipment?[row.Slot].InForce ?? selected == slot, !collapsed.Contains(slot.Id), trained, null, draft?.EntryBlock(slot), catalog,
                    cardWidth, equipment?[row.Slot]);
            }
            for (int index = used; index < cards.Count; index++)
                if (cards[index].Slot != null) cards[index].Recycle();
            for (int index = usedGroups; index < groupHeaders.Count; index++)
            {
                groupHeaders[index].Title.gameObject.SetActive(false);
                groupHeaders[index].Edit.gameObject.SetActive(false);
            }
        }

        private void BindGroup(int index, ForceGroup group, float y)
        {
            if (index == groupHeaders.Count)
            {
                var title = HudWidgets.Button(content, "Organization group", "", () => { });
                var edit = HudWidgets.Button(content, "Edit organization group", "Edit", () => { });
                title.gameObject.AddComponent<ArmyDragHandle>();
                groupHeaders.Add((title, edit));
            }
            var header = groupHeaders[index];
            header.Title.gameObject.SetActive(true);
            header.Title.targetGraphic.color = group == null ? HudWidgets.Background : HudWidgets.Title;
            header.Edit.gameObject.SetActive(group != null);
            int count = 0, capacity = 0;
            long pv = 0;
            foreach (var slot in draft.Slots)
            {
                if (slot.GroupId != group?.Id) continue;
                count++;
                capacity += slot.Capacity;
                pv += slot.Pv.GetValueOrDefault();
            }
            var label = header.Title.GetComponentInChildren<HudText>();
            label.fontSize = 14;
            label.richText = false;
            label.color = HudWidgets.Ink;
            label.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            label.text = group == null ? $"Ungrouped · {count}" :
                $"{(group.Collapsed ? "▸" : "▾")} {group.Label} · {group.Role} · {count}/{group.Size} · {pv} PV · Cap {ForceScaleDefinition.DisplayCapacity(capacity)}";
            header.Title.interactable = group != null;
            header.Title.onClick.RemoveAllListeners();
            header.Edit.onClick.RemoveAllListeners();
            header.Title.GetComponent<ArmyDragHandle>().Bind(drag, data => group != null && beginGroup?.Invoke(group, data) == true);
            if (group != null)
            {
                header.Title.onClick.AddListener(() => { group.Collapsed = !group.Collapsed; Reflow(reset: false); });
                header.Edit.onClick.AddListener(() => editGroup?.Invoke(group));
            }
            HudWidgets.Place((RectTransform)header.Title.transform, 0, y, cardWidth - (group == null ? 0 : 54), 30);
            HudWidgets.Place((RectTransform)header.Edit.transform, cardWidth - 51, y, 51, 30);
        }
    }
}
