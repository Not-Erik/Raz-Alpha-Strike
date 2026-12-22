using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        internal const string DetailedLogPreference = "AlphaStrike.DetailedCombatLog";
        private bool detailedCombatLog = PlayerPrefs.GetInt(DetailedLogPreference, 1) != 0;
        private RectTransform bspPanel;
        private HudText bspText;
        private Button[] bspButtons;
        private int bspVisible, bspEnabled;
        private Func<bool> nextBsp;
        private Func<string> bspTierLabel;
        private Action toggleBsp, showBspFixture, changeBspTier;

        private string HistoryText(CombatHistoryEntry entry) =>
            detailedCombatLog ? entry.Detailed : entry.Compact;

        private void ToggleDetailedLog()
        {
            detailedCombatLog = !detailedCombatLog;
            recentLogOffset = 0;
            PlayerPrefs.SetInt(DetailedLogPreference, detailedCombatLog ? 1 : 0);
            PlayerPrefs.Save();
            UpdateRecentLog();
            DrawDrawer();
        }

        internal void ConfigureBsp(Func<bool> next, Action toggle, Action fixture, Func<string> tier, Action changeTier, Action<int> command)
        {
            nextBsp = next;
            toggleBsp = toggle;
            showBspFixture = fixture;
            bspTierLabel = tier;
            changeBspTier = changeTier;
            bspPanel = Panel("Battlefield support controls");
            bspPanel.SetParent(leftContext, false);
            bspText = IconText(bspPanel, "Battlefield support preview", "", 14);
            string[] labels = { "Previous", "Next", "Buy", "Refund", "Aim", "Confirm", "Back", "Ready", "Light cover", "Heavy cover", "Decline" };
            string[] hints =
            {
                "Previous support option", "Next support option", "Purchase one use with scenario BSP",
                "Refund one unplaced or unused setup purchase", "Select the support point, lane or unit",
                "Commit the chosen support target · Space", "Cancel support aiming",
                "Lock purchases and hand off setup", "Spend one Light Air Cover reaction",
                "Spend one Heavy Air Cover reaction", "Let the incoming support resolve"
            };
            bspButtons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = HudWidgets.Button(bspPanel, $"BSP {labels[i]}", labels[i], () => command(index));
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = hints[i];
                hint.Show = ShowHint;
                bspButtons[i] = button;
            }
            bspPanel.gameObject.SetActive(false);
        }

        internal void ShowBsp(string message, int visible = 0, int enabled = -1)
        {
            if (bspPanel == null || (bspText.text == message && bspVisible == visible && bspEnabled == enabled)) return;
            bspText.text = message;
            bspVisible = visible;
            bspEnabled = enabled;
            for (int i = 0; i < bspButtons.Length; i++)
            {
                bspButtons[i].gameObject.SetActive((visible & 1 << i) != 0);
                bspButtons[i].interactable = (enabled & 1 << i) != 0;
            }
            LayoutBsp();
        }

        private void LayoutBsp()
        {
            if (bspPanel == null) return;
            bool visible = !string.IsNullOrEmpty(bspText.text);
            bspPanel.gameObject.SetActive(visible);
            if (!visible) { LayoutContextRail(); return; }
            float panelWidth = ContextWidth;
            float lineWidth = panelWidth - 12;
            HudWidgets.Place(bspText.rectTransform, 6, 4, lineWidth, 0);
            float height = Mathf.Max(24, bspText.preferredHeight + 5);
            HudWidgets.Place(bspText.rectTransform, 6, 4, lineWidth, height);
            float x = 6, y = height + 5;
            foreach (var button in bspButtons)
            {
                if (!button.gameObject.activeSelf) continue;
                float buttonWidth = Mathf.Min(panelWidth - 12, Mathf.Max(touch, 12 + button.GetComponentInChildren<HudText>().preferredWidth));
                if (x + buttonWidth > panelWidth - 6)
                {
                    x = 6;
                    y += touch + 4;
                }
                HudWidgets.Place((RectTransform)button.transform, x, y, buttonWidth, touch);
                x += buttonWidth + 4;
            }
            bspPanel.sizeDelta = new Vector2(panelWidth, y + touch + 5);
            LayoutContextRail();
        }
    }
}
