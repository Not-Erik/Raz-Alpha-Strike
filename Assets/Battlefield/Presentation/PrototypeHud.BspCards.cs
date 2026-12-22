using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private RectTransform bspCardPanel, bspCardContent, bspCardTitle;
        private HudText bspCardHeader, bspCardStatus;
        private (RectTransform Root, HudText Name, HudText Count, Button Plus, Button Minus, Button Aim)[] bspCards;
        private ScrollRect bspCardScroll;
        private Button bspReady;
        private Team? bspCardSide;
        private bool bspShopping;
        private int bspCardCount;
        private decimal bspBalance;
        private readonly (int Count, bool CanBuy)[] bspQuantities = new (int, bool)[SupportRules.Count];
        private const float BspCardHeight = 47, BspCardGap = 3;

        private void CreateBspCards(Action<BspCommand, BattlefieldSupport?> command)
        {
            bspCardPanel = HudWidgets.Rect(bspPanel, "BSP cards");
            HudWidgets.Fill(bspCardPanel);
            bspCardTitle = HudWidgets.Rect(bspCardPanel, "BSP header");
            HudWidgets.Surface(bspCardTitle, HudWidgets.Title).raycastTarget = false;
            bspCardHeader = HudWidgets.Label(bspCardTitle, "BSP balance", "", 15);
            HudWidgets.Fill(bspCardHeader.rectTransform, 4);
            bspCardScroll = BrowserList.CreateScroll(bspCardPanel, "BSP scroll", out bspCardContent);
            bspCardScroll.scrollSensitivity = BspCardHeight;
            bspCardStatus = HudWidgets.Label(bspCardPanel, "BSP setup status", "", 13, HudWidgets.Amber);
            bspReady = HudWidgets.Button(bspCardPanel, "BSP Ready", "Ready", () => command(BspCommand.Ready, null));
            var check = HudIconGraphic.Create(bspReady.transform, HudIcon.Confirm, 15);
            check.rectTransform.anchoredPosition = new Vector2(-31, 0);
            check.color = HudWidgets.Amber;
            HintControl(bspReady, "Lock purchases and hand off setup");
            bspCards = new (RectTransform, HudText, HudText, Button, Button, Button)[SupportRules.Count];
            for (int i = 0; i < bspCards.Length; i++)
            {
                var kind = (BattlefieldSupport)i;
                var profile = SupportRules.Profile(kind);
                var row = HudWidgets.Rect(bspCardContent, "BSP card " + profile.Name);
                HudWidgets.Surface(row, HudWidgets.Background);
                var name = HudWidgets.Label(row, "Support name", profile.Name, 15);
                name.textWrappingMode = TextWrappingModes.NoWrap;
                name.overflowMode = TextOverflowModes.Ellipsis;
                var count = HudWidgets.Label(row, "Support quantity", "", 13, HudWidgets.Secondary);
                var icon = HudIconGraphic.Create(row, profile.Target switch
                {
                    SupportTarget.Reaction => HudIcon.Armor,
                    SupportTarget.Minefield => HudIcon.Damage,
                    SupportTarget.Lane => HudIcon.Range,
                    SupportTarget.Unit => HudIcon.Target,
                    _ => HudIcon.Artillery
                }, 19);
                HudWidgets.Anchor(icon.rectTransform, 0, .5f);
                icon.rectTransform.anchoredPosition = new Vector2(7, 0);
                icon.color = HudWidgets.Amber;
                var hover = row.gameObject.AddComponent<HudHint>();
                hover.Show = ShowHint;
                hover.Explanation = BspEffect(kind, profile);
                bspCards[i] = (row, name, count,
                    CardButton(BspCommand.Buy, "+"), CardButton(BspCommand.Refund, "−"),
                    CardButton(BspCommand.Aim, profile.Target == SupportTarget.Minefield ? "Place" : "Aim"));

                Button CardButton(BspCommand action, string caption) =>
                    HudWidgets.Button(row, $"BSP {action} {profile.Name}", caption, () => command(action, kind));
            }
        }

        private static string BspEffect(BattlefieldSupport kind, SupportProfile profile)
        {
            if (profile.Target == SupportTarget.Reaction)
                return $"{profile.Name} · Spend one reaction against incoming air support\n" +
                    $"Light strike TN {SupportRules.AirCoverNumber(kind, BattlefieldSupport.LightStrike)} · Light bombing TN {SupportRules.AirCoverNumber(kind, BattlefieldSupport.LightBombing)}\n" +
                    $"Heavy strike TN {SupportRules.AirCoverNumber(kind, BattlefieldSupport.HeavyStrike)} · Heavy bombing / strafing TN {SupportRules.AirCoverNumber(kind, BattlefieldSupport.HeavyBombing)}";
            string effect = profile.Target switch
            {
                SupportTarget.Minefield => $"Place before Ready. Triggers on eligible movement. Radius {profile.Radius} hexes.",
                SupportTarget.Lane => "Choose a straight lane with endpoints four hexes apart. Roll per eligible target.",
                SupportTarget.Unit => "Choose an opposing unit.",
                _ => $"Choose an impact hex. Scatters on a miss. Radius {profile.Radius} hexes."
            };
            string damage = profile.Fringe > 0 ? $"{profile.Damage} inner / {profile.Fringe} outer" : profile.Damage.ToString();
            return $"{profile.Name} · TN {profile.Number} · {damage} damage\n{effect}";
        }

        internal void ShowBspCards(BattleTurn turn, Team side, bool setup, string status)
        {
            bool reset = bspCardSide != side || bspShopping != setup;
            decimal balance = setup ? turn.RemainingSupportPoints(side) : 0;
            string message = status ?? "";
            bool redraw = reset || !bspCardPanel.gameObject.activeSelf || bspBalance != balance ||
                bspCardStatus.text != message;
            for (int i = 0; i < bspCards.Length; i++)
            {
                var kind = (BattlefieldSupport)i;
                var quantity = (turn.SupportCount(side, kind), setup && turn.CanPurchaseSupport(side, kind));
                if (bspQuantities[i] != quantity) redraw = true;
                bspQuantities[i] = quantity;
            }
            if (!redraw) return;
            bspCardSide = side;
            bspShopping = setup;
            bspBalance = balance;
            bspText.gameObject.SetActive(false);
            bspCardPanel.gameObject.SetActive(true);
            bspReady.gameObject.SetActive(setup);
            foreach (var (_, button) in bspButtons) button.gameObject.SetActive(false);
            bspCardHeader.text = setup ? $"{side} BSP · {balance:0.#} remaining" : $"{side} battlefield support";
            bspCardStatus.text = message;
            bspCardCount = 0;
            for (int i = 0; i < bspCards.Length; i++)
            {
                var kind = (BattlefieldSupport)i;
                var profile = SupportRules.Profile(kind);
                var card = bspCards[i];
                var (count, canBuy) = bspQuantities[i];
                bool show = setup || (count > 0 && profile.Target is SupportTarget.Unit or SupportTarget.Point or SupportTarget.Lane);
                card.Root.gameObject.SetActive(show);
                if (!show) continue;
                bspCardCount++;
                card.Count.text = $"{profile.Cost:0.#} BSP  ·  ×{count}";
                card.Plus.gameObject.SetActive(setup);
                card.Minus.gameObject.SetActive(setup);
                card.Aim.gameObject.SetActive(!setup || (profile.Target == SupportTarget.Minefield && count > 0));
                card.Plus.interactable = canBuy;
                card.Minus.interactable = count > 0;
            }
            bspPanel.gameObject.SetActive(true);
            LayoutContextRail();
            if (reset) bspCardContent.anchoredPosition = Vector2.zero;
        }

        private void LayoutBspCards(float railTop)
        {
            if (bspCardPanel == null || !bspCardPanel.gameObject.activeInHierarchy) return;
            const float header = 27, footer = 33;
            float panelWidth = ContextWidth;
            float bodyWidth = panelWidth - 12;
            float rowWidth = bodyWidth - 14;
            float listHeight = bspCardCount * (BspCardHeight + BspCardGap);
            float statusHeight = bspCardStatus.text.Length == 0 ? 0 :
                bspCardStatus.GetPreferredValues(bspCardStatus.text, bodyWidth, 0).y + 4;
            float footerHeight = bspShopping ? footer + statusHeight : 0;
            float available = height - railTop - TacticalUnitCard.Height - header - footerHeight - 24;
            float scrollHeight = Mathf.Min(listHeight, Mathf.Clamp(available, BspCardHeight, 196));
            HudWidgets.Place(bspCardTitle, 0, 0, panelWidth, header);
            HudWidgets.Place((RectTransform)bspCardScroll.transform, 6, header + 5, bodyWidth, scrollHeight);
            bspCardContent.sizeDelta = new Vector2(0, listHeight);
            float rowY = 0;
            foreach (var card in bspCards)
            {
                if (!card.Root.gameObject.activeSelf) continue;
                HudWidgets.Place(card.Root, 0, rowY, rowWidth, BspCardHeight);
                bool aim = card.Aim.gameObject.activeSelf;
                float actionWidth = (bspShopping ? 54 : 0) + (aim ? 50 : 0);
                HudWidgets.Place(card.Name.rectTransform, 32, 0, rowWidth - 38 - (aim ? 50 : 0), 23);
                HudWidgets.Place(card.Count.rectTransform, 32, 23, Mathf.Max(16, rowWidth - 38 - actionWidth), 20);
                HudWidgets.Place((RectTransform)card.Plus.transform, rowWidth - 26, 19, 24, 25);
                HudWidgets.Place((RectTransform)card.Minus.transform, rowWidth - 52, 19, 24, 25);
                HudWidgets.Place((RectTransform)card.Aim.transform, rowWidth - 48, 2, 45, bspShopping ? 18 : 41);
                rowY += BspCardHeight + BspCardGap;
            }
            float bottom = header + 9 + scrollHeight;
            HudWidgets.Place(bspCardStatus.rectTransform, 6, bottom, bodyWidth, statusHeight);
            HudWidgets.Place((RectTransform)bspReady.transform, 6, bottom + statusHeight, bodyWidth, 28);
            bspPanel.sizeDelta = new Vector2(panelWidth, bottom + footerHeight + 3);
        }
    }
}
