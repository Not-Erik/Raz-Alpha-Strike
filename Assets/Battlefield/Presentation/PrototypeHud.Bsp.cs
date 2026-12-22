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
        private (BspCommand Command, Button Button)[] bspButtons;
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

        internal void ConfigureBsp(Func<bool> next, Action toggle, Action fixture, Func<string> tier, Action changeTier,
            Action<BspCommand, BattlefieldSupport?> command)
        {
            nextBsp = next;
            toggleBsp = toggle;
            showBspFixture = fixture;
            bspTierLabel = tier;
            changeBspTier = changeTier;
            bspPanel = Panel("Battlefield support controls");
            bspPanel.SetParent(leftContext, false);
            bspText = IconText(bspPanel, "Battlefield support preview", "", 14);
            var actions = new[]
            {
                (BspCommand.Confirm, "Confirm", "Commit the chosen support target · Space"),
                (BspCommand.Back, "Back", "Cancel support aiming"),
                (BspCommand.LightCover, "Light cover", "Spend one Light Air Cover reaction"),
                (BspCommand.HeavyCover, "Heavy cover", "Spend one Heavy Air Cover reaction"),
                (BspCommand.Decline, "Decline", "Let the incoming support resolve")
            };
            bspButtons = new (BspCommand, Button)[actions.Length];
            for (int i = 0; i < actions.Length; i++)
            {
                var (action, label, details) = actions[i];
                var button = HudWidgets.Button(bspPanel, $"BSP {label}", label, () => command(action, null));
                HintControl(button, details);
                bspButtons[i] = (action, button);
            }
            CreateBspCards(command);
            bspPanel.gameObject.SetActive(false);
        }

        internal void ShowBsp(string message, int visible = 0, int enabled = -1)
        {
            if (bspPanel == null || (!bspCardPanel.gameObject.activeSelf && bspText.text == message && bspVisible == visible && bspEnabled == enabled)) return;
            bspCardPanel.gameObject.SetActive(false);
            if (message == null) bspCardSide = null;
            bspText.gameObject.SetActive(true);
            bspText.text = message;
            bspVisible = visible;
            bspEnabled = enabled;
            foreach (var (command, button) in bspButtons)
            {
                button.gameObject.SetActive((visible & 1 << (int)command) != 0);
                button.interactable = (enabled & 1 << (int)command) != 0;
            }
            LayoutBsp();
        }

        private void LayoutBsp()
        {
            if (bspPanel == null) return;
            if (bspCardPanel.gameObject.activeSelf) { LayoutContextRail(); return; }
            bool visible = !string.IsNullOrEmpty(bspText.text);
            bspPanel.gameObject.SetActive(visible);
            if (!visible) { LayoutContextRail(); return; }
            float panelWidth = ContextWidth;
            float lineWidth = panelWidth - 12;
            HudWidgets.Place(bspText.rectTransform, 6, 4, lineWidth, 0);
            float height = Mathf.Max(24, bspText.preferredHeight + 5);
            HudWidgets.Place(bspText.rectTransform, 6, 4, lineWidth, height);
            float x = 6, y = height + 5;
            foreach (var (_, button) in bspButtons)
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
