using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Func<bool> nextEnvironment, nextFire;
        private Action toggleEnvironment, toggleFire, showStormFixture, showLowGravityFixture;
        private RectTransform environmentPanel;
        private HudText environmentText;
        private Button searchlight;
        private bool environmentActive, lightOn;

        internal void ConfigureEnvironment(Func<bool> enabled, Action toggle, Func<bool> fire, Action changeFire,
            Action storm, Action lowGravity, Action switchLight)
        {
            nextEnvironment = enabled;
            toggleEnvironment = toggle;
            nextFire = fire;
            toggleFire = changeFire;
            showStormFixture = storm;
            showLowGravityFixture = lowGravity;
            environmentText = PassiveOverlay("Environmental conditions", 0.9f);
            environmentText.raycastTarget = false;
            environmentPanel = (RectTransform)environmentText.transform.parent;
            HudWidgets.Anchor(environmentPanel, 1, 1);
            searchlight = HudWidgets.Button(canvasRect, "Searchlight", "Light", switchLight);
            HintControl(searchlight, "Toggle searchlight during the final End step");
            HudWidgets.Anchor((RectTransform)searchlight.transform, 1, 1);
            blocking.Add((RectTransform)searchlight.transform);
            searchlight.gameObject.SetActive(false);
        }

        internal void ShowEnvironment(string readout, bool canSwitchLight, bool light)
        {
            bool active = readout != null;
            if (environmentActive == active && environmentText.text == (readout ?? "") &&
                searchlight.gameObject.activeSelf == canSwitchLight && lightOn == light) return;
            environmentActive = active;
            lightOn = light;
            environmentText.text = readout ?? "";
            environmentPanel.gameObject.SetActive(active);
            searchlight.gameObject.SetActive(canSwitchLight);
            searchlight.GetComponentInChildren<HudText>().color = light ? Amber : HudWidgets.Ink;
            LayoutEnvironment();
        }

        private void LayoutEnvironment()
        {
            if (environmentPanel == null || !environmentActive) return;
            float panelWidth = Mathf.Min(225, width * 0.30f);
            float top = touch + 17;
            if (shot.Active && width - panelWidth - 10 < (width + shot.Root.rect.width) * 0.5f + 5)
                top = Mathf.Max(top, AttackPreviewPanel.TopMargin + shot.Height + 5);
            if (SplitDraftVisible && width - panelWidth - 10 < splitDraft.anchoredPosition.x + splitDraft.rect.width + 5)
                top = Mathf.Max(top, SplitDraftBottom + 5);
            HudWidgets.Place(environmentPanel, -10, top, panelWidth, 68);
            float panelHeight = Mathf.Max(68, environmentText.preferredHeight + 14);
            HudWidgets.Place(environmentPanel, -10, top, panelWidth, panelHeight);
            HudWidgets.Place((RectTransform)searchlight.transform, -10, top + panelHeight + 4, touch * 1.6f, touch);
        }
    }
}
