using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private RectTransform splitDraft;
        private HudText splitTitle;
        private readonly Button[] splitFocusButtons = new Button[2];
        private readonly Button[] splitMinus = new Button[2];
        private readonly Button[] splitPlus = new Button[2];
        private readonly Button[] splitRemove = new Button[2];
        private readonly HudText[] splitPoints = new HudText[2];
        private readonly HudText[] splitMarkers = new HudText[2];
        private Action showSplitFixture, showUiFixture;
        private bool SplitDraftVisible => splitDraft != null && splitDraft.gameObject.activeSelf;
        private float SplitDraftBottom => -splitDraft.anchoredPosition.y + splitDraft.rect.height;

        internal void ConfigureSplitFire(Action<int> focus, Action<int, int> edit, Action<int> remove, Action fixture, Action uiFixture)
        {
            showSplitFixture = fixture;
            showUiFixture = uiFixture;
            splitDraft = Panel("Split-fire declaration");
            splitTitle = HudWidgets.Label(splitDraft, "Split-fire title", "", 14);
            for (int i = 0; i < splitFocusButtons.Length; i++)
            {
                int slot = i;
                string row = i == 0 ? "Primary" : "Secondary";
                splitFocusButtons[i] = HudWidgets.Button(splitDraft, row + " split target", "", () => focus(slot));
                HintControl(splitFocusButtons[i], i == 0 ? "Primary target" : "Secondary target · +1 TN unless waived by a pilot ability");
                splitMinus[i] = IconButton(splitDraft, row + " allocate less", HudIcon.Minus, () => edit(slot, -1), "Allocate one less base damage point");
                splitPlus[i] = IconButton(splitDraft, row + " allocate more", HudIcon.Plus, () => edit(slot, 1), "Allocate one more base damage point");
                splitRemove[i] = IconButton(splitDraft, row + " remove target", HudIcon.Miss, () => remove(slot), "Remove this target without spending the attack");
                splitPoints[i] = HudWidgets.Label(splitDraft, row + " allocated damage", "", 15);
                splitPoints[i].alignment = TextAlignmentOptions.Center;
                var marker = HudWidgets.Rect(canvasRect, row + " damage marker");
                HudWidgets.Surface(marker, new Color(0.13f, 0.13f, 0.15f, 0.9f)).raycastTarget = false;
                splitMarkers[i] = HudWidgets.Label(marker, "Allocation", "", 14, Amber);
                splitMarkers[i].alignment = TextAlignmentOptions.Center;
                HudWidgets.Fill(splitMarkers[i].rectTransform, 3);
            }
            HideSplitDraft();
        }

        internal void ShowSplitDraft(bool ready, bool linked, bool standard)
        {
            string method = standard ? "Multi-Tasker" : "MAR";
            splitTitle.text = linked ? "REAR · Choose rear, then forward target" :
                ready ? $"{method} · Review allocation" : $"{method} · Select two targets";
            splitDraft.gameObject.SetActive(true);
            LayoutSplitDraft();
            LayoutEnvironment();
            if (hint.gameObject.activeSelf) LayoutHint();
        }

        private void LayoutSplitDraft()
        {
            if (!SplitDraftVisible) return;
            float panelWidth = Mathf.Min(width - 20, Mathf.Max(270, 4 * touch + 106));
            float labelWidth = panelWidth - 4 * touch - 24;
            float y = shot.Active ? AttackPreviewPanel.TopMargin + shot.Height + 4 : 10;
            HudWidgets.Place(splitDraft, (width - panelWidth) / 2, y, panelWidth, 28 + 2 * (touch + 4));
            HudWidgets.Place(splitTitle.rectTransform, 8, 3, panelWidth - 16, 21);
            for (int i = 0; i < splitFocusButtons.Length; i++)
            {
                float row = 25 + i * (touch + 4);
                HudWidgets.Place((RectTransform)splitFocusButtons[i].transform, 5, row, labelWidth, touch);
                HudWidgets.Place((RectTransform)splitMinus[i].transform, labelWidth + 9, row, touch, touch);
                HudWidgets.Place(splitPoints[i].rectTransform, labelWidth + 11 + touch, row, touch, touch);
                HudWidgets.Place((RectTransform)splitPlus[i].transform, labelWidth + 13 + 2 * touch, row, touch, touch);
                HudWidgets.Place((RectTransform)splitRemove[i].transform, labelWidth + 17 + 3 * touch, row, touch, touch);
            }
        }

        internal void ShowSplitRow(int slot, string designation, int points, bool selected, bool canReduce, bool canIncrease)
        {
            var target = splitFocusButtons[slot];
            var caption = target.GetComponentInChildren<HudText>();
            caption.text = designation ?? (slot == 0 ? "Primary" : "Secondary");
            caption.color = designation == null ? HudWidgets.Secondary : selected ? Amber : Color.white;
            target.interactable = designation != null;
            splitMinus[slot].interactable = canReduce;
            splitPlus[slot].interactable = canIncrease;
            splitRemove[slot].interactable = designation != null;
            splitMinus[slot].GetComponentInChildren<HudIconGraphic>().color = canReduce ? Color.white : HudWidgets.Secondary;
            splitPlus[slot].GetComponentInChildren<HudIconGraphic>().color = canIncrease ? Color.white : HudWidgets.Secondary;
            splitRemove[slot].GetComponentInChildren<HudIconGraphic>().color = designation != null ? Color.white : HudWidgets.Secondary;
            splitPoints[slot].text = designation == null ? "" : $"{HudIcons.Mark(HudIcon.Damage)} {points}";
        }

        internal void PlaceSplitMarker(int slot, Vector3 screen, int points)
        {
            var label = splitMarkers[slot];
            var rect = (RectTransform)label.transform.parent;
            bool visible = points > 0 && screen.z > 0 && screen.x > 0 && screen.x < Screen.width && screen.y > 0 && screen.y < Screen.height;
            rect.gameObject.SetActive(visible);
            if (!visible) return;
            string value = $"{HudIcons.Mark(HudIcon.Damage)} {points}";
            if (label.text != value) label.text = value;
            float markerWidth = label.preferredWidth + 10;
            float x = Mathf.Clamp(screen.x / canvas.scaleFactor - markerWidth / 2, 3, width - markerWidth - 3);
            float y = Mathf.Clamp(height - screen.y / canvas.scaleFactor - 43, 3, height - 26);
            var draft = splitDraft.rect;
            float top = -splitDraft.anchoredPosition.y;
            if (new Rect(x, y, markerWidth, 23).Overlaps(new Rect(splitDraft.anchoredPosition.x,
                AttackPreviewPanel.TopMargin, draft.width, top + draft.height - AttackPreviewPanel.TopMargin)))
                y = top + draft.height + 3;
            HudWidgets.Place(rect, x, y, markerWidth, 23);
        }

        internal void HideSplitDraft()
        {
            splitDraft.gameObject.SetActive(false);
            LayoutEnvironment();
            if (hint.gameObject.activeSelf) LayoutHint();
            foreach (var marker in splitMarkers) marker.transform.parent.gameObject.SetActive(false);
        }
    }
}
