using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private CatalogUnit catalogDrag;
        private ArmySlot rosterDrag;
        private ForceGroup groupDrag;
        private Team dragSide;
        private Camera dragCamera;
        private int describedDrop, dragPointerId;
        private PointerEventData.InputButton dragButton;
        private float ghostWidth;
        private Vector2 dragPointer;
        private readonly string[] dropBlock = new string[2];
        private (ArmyDraft Draft, System.Action Apply)? rosterUndo;
        private bool Dragging => groupDrag != null || rosterDrag != null || catalogDrag.Id != null;

        private bool BeginCatalogDrag(CatalogUnit unit, PointerEventData data)
        {
            if (dragShield.gameObject.activeSelf || unit.Id == null) return false;
            var blocks = CatalogDropBlocks(unit.Id);
            if (blocks.Blue != null && blocks.Red != null) return false;
            catalogDrag = unit;
            BeginDrag(data);
            return true;
        }

        internal bool BeginRosterDrag(Team team, ArmySlot slot, PointerEventData data)
        {
            if (dragShield.gameObject.activeSelf || !drafts[(int)team].Slots.Contains(slot)) return false;
            (dragSide, rosterDrag) = (team, slot);
            BeginDrag(data);
            return true;
        }

        internal bool BeginGroupDrag(Team team, ForceGroup group, PointerEventData data)
        {
            if (dragShield.gameObject.activeSelf || !drafts[(int)team].Groups.Contains(group)) return false;
            (dragSide, groupDrag) = (team, group);
            BeginDrag(data);
            return true;
        }

        private void BeginDrag(PointerEventData data)
        {
            SetNoFocus();
            ShowHint(null);
            dragCamera = data.pressEventCamera;
            (dragPointerId, dragButton) = (data.pointerId, data.button);
            dragPointer = data.position;
            for (int i = 0; i < columns.Length; i++)
            {
                dropBlock[i] = DropBlock(i);
            }
            dragShield.gameObject.SetActive(true);
            dragShield.SetAsLastSibling();
            describedDrop = -2;
            ghostText.transform.parent.gameObject.SetActive(true);
            ghostText.transform.parent.SetAsLastSibling();
            UpdateDrag(false);
        }

        private string CatalogDropBlock(int destination, string id) => IsCampaignRoster && destination == 1
            ? "Campaign creation has one company roster." : battle.Historical && invalidYear
            ? "Enter a valid battle year." : drafts[destination].InsertBlock(id);

        private (string Blue, string Red) CatalogDropBlocks(string id) =>
            (CatalogDropBlock((int)Team.Allied, id), CatalogDropBlock((int)Team.Enemy, id));

        private string DropBlock(int destination)
        {
            if (groupDrag != null) return destination == (int)dragSide ? null : "Reorder this group within its own force.";
            if (rosterDrag == null) return CatalogDropBlock(destination, catalogDrag.Id);
            if (destination == (int)dragSide) return null;
            return battle.Historical && invalidYear ? "Enter a valid battle year." : drafts[destination].TransferBlock(rosterDrag);
        }

        private bool OwnsDrag(PointerEventData data) => data.pointerId == dragPointerId && data.button == dragButton;

        private void DragMoved(PointerEventData data)
        {
            if (!Dragging || !OwnsDrag(data)) return;
            dragPointer = data.position;
            UpdateDrag(false);
        }

        private int DropColumn()
        {
            for (int i = 0; i < columns.Length; i++)
                if (columns[i].Root.gameObject.activeSelf &&
                    RectTransformUtility.RectangleContainsScreenPoint(columns[i].Root, dragPointer, dragCamera)) return i;
            return -1;
        }

        private void UpdateDrag(bool autoScroll)
        {
            int hovered = DropColumn();
            for (int i = 0; i < columns.Length; i++)
            {
                var roster = columns[i].Roster;
                bool valid = dropBlock[i] == null;
                if (i == hovered && valid && autoScroll) roster.AutoScroll(dragPointer, dragCamera, Time.unscaledDeltaTime);
                columns[i].ShowDrop(valid, i == hovered && valid ? roster.DropAt(dragPointer, dragCamera).Row : null);
            }
            if (hovered != describedDrop)
            {
                describedDrop = hovered;
                string unit = groupDrag?.Label ?? rosterDrag?.DisplayName ?? (catalogDrag.Chassis + " " + catalogDrag.Variant).Trim();
                ghostText.text = hovered >= 0 ? unit + " · " + (dropBlock[hovered] ?? SideName((Team)hovered))
                    : rosterDrag != null ? "Remove · " + unit : unit;
                ghostWidth = Mathf.Clamp(ghostText.GetPreferredValues().x + 14, 115, 380);
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, dragPointer, dragCamera, out var local);
            HudWidgets.Place((RectTransform)ghostText.transform.parent, Mathf.Clamp(local.x + 14, 0, width - ghostWidth),
                Mathf.Clamp(-local.y + 15, 0, height - 30), ghostWidth, 30);
        }

        private void EndDrag(PointerEventData data)
        {
            if (!OwnsDrag(data)) return;
            dragShield.gameObject.SetActive(false);
            if (!Dragging) return;
            dragPointer = data.position;
            int destination = DropColumn();
            var slot = rosterDrag;
            var group = groupDrag;
            Team from = dragSide;
            var source = drafts[(int)from];
            string variant = catalogDrag.Id;
            var drop = destination < 0 ? (Index: -1, Group: (System.Guid?)null, Row: -1) :
                columns[destination].Roster.DropAt(dragPointer, dragCamera);
            string blocked = destination < 0 ? null : DropBlock(destination);
            CancelDrag();
            if (group != null)
            {
                if (destination == (int)from) { source.MoveGroupBefore(group, drop.Group); Changed(); }
                return;
            }
            if (destination < 0)
            {
                if (slot == null) return;
                int previous = source.Slots.ToList().IndexOf(slot);
                if (!source.Remove(slot)) return;
                if (selection[(int)from] == slot) selection[(int)from] = null;
                rosterUndo = (source, () =>
                {
                    if (!source.Restore(slot, previous))
                    {
                        Notify("Free a force slot or remove the duplicate before undoing.");
                        return;
                    }
                    rosterUndo = null;
                    Select(from, slot);
                    Notify("Restored " + slot.DisplayName + ".");
                });
                Changed("Removed " + slot.DisplayName + " from " + SideName(from) + ".");
                return;
            }

            if (blocked != null)
            {
                Changed(SideName((Team)destination) + " · " + blocked);
                return;
            }
            var target = drafts[destination];
            string error = slot == null ? target.TryInsert(variant, drop.Index, out slot) : source.TransferTo(target, slot, drop.Index);
            if (error != null) { Changed(error); return; }
            target.AssignGroup(slot, drop.Group);
            AssignDefaultCampaignCommander(slot);
            if (source != target && selection[(int)from] == slot) selection[(int)from] = null;
            Select((Team)destination, slot);
        }

        internal void CancelDrag(bool waitForRelease = false)
        {
            // Keep the shield through a cancelled gesture's release so the pointer cannot activate another control.
            if (!waitForRelease) dragShield.gameObject.SetActive(false);
            if (!Dragging) return;
            catalogDrag = default;
            rosterDrag = null;
            groupDrag = null;
            dragCamera = null;
            ghostText.transform.parent.gameObject.SetActive(false);
            foreach (var column in columns) column.ShowDrop(null, null);
        }

        private void UndoRosterChange()
        {
            if (rosterUndo is not { } change) return;
            change.Apply();
        }

        private void ClearRosterUndo(ArmyDraft draft)
        {
            if (rosterUndo is not { } change || change.Draft != draft) return;
            rosterUndo = null;
            notice.gameObject.SetActive(false);
        }

        private void Notify(string message)
        {
            noticeText.text = message;
            noticeUntil = Time.unscaledTime + 5;
            notice.gameObject.SetActive(true);
            notice.SetAsLastSibling();
            LayoutNotice();
        }

        private void LayoutNotice()
        {
            float w = Mathf.Min(405, width * .42f), h = 40, button = rosterUndo.HasValue ? 64 : 0;
            HudWidgets.Place(notice, (width - w) * .5f, height - Gutter - h, w, h);
            HudWidgets.Place(noticeText.rectTransform, 7, 0, w - button - 14, h);
            undo.gameObject.SetActive(rosterUndo.HasValue);
            Put(undo, w - button - 4, 4, button, h - 8);
        }
    }
}
