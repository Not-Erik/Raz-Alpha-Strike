using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;


namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignEconomyView
    {
        private static readonly Color IncomeColor = new Color32(132, 218, 159, 255);
        private static readonly Color ExpenseColor = new Color32(255, 143, 143, 255);
        private bool expanded, reviewing;
        private const int HistoryBatch = 48;

        internal void Back()
        {
            if (directReview) Close();
            else if (reviewing) Draw();
            else if (page == Page.Loans) Show(Page.Finances);
            else Close();
        }

        private static Color CashColor(long amount) => amount < 0 ? ExpenseColor : amount > 0 ? IncomeColor : HudWidgets.Ink;
        private static string Signed(long amount) => amount.ToString("+#,0;-#,0;0", CultureInfo.CurrentCulture);

        private static void AmountRow(RectTransform parent, string label, long amount, ref float y)
        {
            var strip = Strip(parent, y, 30);
            HudWidgets.Surface(strip, HudWidgets.Background);
            var value = Text(strip, Signed(amount), 16, 0, 0, 0, 30);
            value.color = CashColor(amount);
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.textWrappingMode = TextWrappingModes.NoWrap;
            float width = Mathf.Max(120, value.preferredWidth + 15);
            value.rectTransform.anchorMin = new Vector2(1, 0);
            value.rectTransform.offsetMin = new Vector2(-width, 0);
            value.rectTransform.offsetMax = new Vector2(-8, 0);
            var description = Text(strip, label, 15, 8, 0, 0, 30);
            description.textWrappingMode = TextWrappingModes.Normal;
            description.rectTransform.offsetMax = new Vector2(-width - 6, 0);
            description.rectTransform.anchorMin = Vector2.zero;
            description.rectTransform.offsetMin = new Vector2(8, 0);
            float height = CampaignRowLayout.Fit(strip, description, 30, 8);
            y += height + 2;
        }

        private void DrawFinances(CampaignState state, CampaignAccounts ledger, RectTransform content)
        {
            var forecast = session.PreviewAdvance();
            body.anchorMin = new Vector2(.12f, .08f);
            body.anchorMax = new Vector2(.88f, .92f);
            var top = (RectTransform)body.GetChild(0);
            if (state.Career == CampaignCareer.Mercenary)
                RightButton(top, "Loans", "Loans", () => Show(Page.Loans), 197, 96);
            summary.text = message ?? $"Cash forecast · {CampaignWorkshop.MonthText(forecast.ToMonth)} · C-Bills" +
                (forecast.CanConfirm ? "" : " · Advance blocked");
            var totals = Strip(body, 88, 64);
            var net = forecast.ProjectedBalance - forecast.StartingBalance;
            Total("Current treasury", Money(state.Treasury), 0, HudWidgets.Ink);
            Total("Net monthly change", forecast.Maintenance.HasValue ? Signed(net) : "Unavailable", 1, CashColor(net));
            Total("Projected end-of-month balance", forecast.Maintenance.HasValue ? Money(forecast.ProjectedBalance) : "Unavailable", 2, HudWidgets.Ink);

            var scroll = (RectTransform)content.parent.parent;
            scroll.anchorMax = new Vector2(.51f, 1);
            scroll.offsetMax = new Vector2(-4, -159);
            var history = HudWidgets.Scroll(body, "Transaction history", out var entries);
            history.anchorMin = new Vector2(.51f, 0);
            history.anchorMax = Vector2.one;
            history.offsetMin = new Vector2(4, 6);
            history.offsetMax = new Vector2(-6, -159);
            var posted = state.History.Where(entry => entry.Kind == CampaignEventKind.Cash ||
                entry.Kind == CampaignEventKind.Effect && (entry.Label.StartsWith("Loan default", StringComparison.Ordinal) ||
                    entry.Label.StartsWith("Warchest Debt covered", StringComparison.Ordinal) ||
                    entry.Label.StartsWith("One-time interest", StringComparison.Ordinal) ||
                    entry.Label.StartsWith("Prolonged Warchest Debt", StringComparison.Ordinal))).Reverse().ToArray();
            DrawHistory(entries, posted, 0);
            DrawForecast();

            void Total(string caption, string value, int column, Color color)
            {
                var cell = HudWidgets.Rect(totals, caption);
                cell.anchorMin = new Vector2(column / 3f, 0);
                cell.anchorMax = new Vector2((column + 1) / 3f, 1);
                cell.offsetMin = new Vector2(6, 0);
                cell.offsetMax = new Vector2(-6, 0);
                HudWidgets.Surface(cell, HudWidgets.Background);
                var title = Text(cell, caption, 15, 8, 1, 0, 26);
                title.rectTransform.offsetMax = new Vector2(-8, -1);
                var figure = Text(cell, value, 20, 8, 25, 0, 36);
                figure.rectTransform.offsetMax = new Vector2(-8, -25);
                figure.textWrappingMode = TextWrappingModes.NoWrap;
                figure.color = color;
            }

            void DrawForecast()
            {
                ClearRows(content);
                float row = 0;
                foreach (string blocker in forecast.Blockers) Line(content, blocker, ref row);
                Heading(content, forecast.CanConfirm ? "Guaranteed income" : "Scheduled income · pending resolution", ref row);
                var cash = forecast.Events.Where(entry => entry.Kind == CampaignEventKind.Cash).ToArray();
                foreach (var receipt in cash.Where(entry => entry.Amount > 0))
                    AmountRow(content, receipt.Label, receipt.Amount, ref row);
                if (forecast.Income == 0) Line(content, "No scheduled receipts.", ref row);
                else if (cash.Count(entry => entry.Amount > 0) > 1) AmountRow(content, "Total income", forecast.Income, ref row);

                Heading(content, "Scheduled expenses", ref row);
                if (forecast.Maintenance is { } upkeep)
                {
                    AmountRow(content, "Maintenance", -upkeep.Cost, ref row);
                    Command(content, expanded ? "Hide maintenance" : "Maintenance breakdown", () =>
                    {
                        expanded = !expanded;
                        DrawForecast();
                    }, ref row);
                    if (expanded)
                    {
                        AmountRow(content, $"Equipment · {upkeep.EquipmentCount} units · {upkeep.EquipmentEpv} EPV",
                            -upkeep.EquipmentCost, ref row);
                        AmountRow(content, $"Personnel · {upkeep.PilotCount} pilots · {upkeep.PilotEpv} EPV",
                            -upkeep.PilotCost, ref row);
                        Line(content, $"{Money(CampaignPricing.Upkeep(1))} per EPV · Includes reserves", ref row);
                        if (upkeep.Percent < 100)
                            AmountRow(content, $"Hiring hall discount · {100 - upkeep.Percent}%",
                                upkeep.EquipmentCost + upkeep.PilotCost - upkeep.Cost, ref row);
                    }
                    if (forecast.CanConfirm && forecast.MaintenancePaid < upkeep.Cost)
                        Line(content, $"Warchest Debt covers {Money(upkeep.Cost - forecast.MaintenancePaid)} of maintenance.", ref row);
                }
                else Line(content, "Maintenance unavailable. Restore missing equipment PV.", ref row);
                if (forecast.InstallmentDue > 0)
                {
                    AmountRow(content, "Loan installment due", -forecast.InstallmentDue, ref row);
                    if (forecast.InstallmentPaid < forecast.InstallmentDue)
                        Line(content, $"Default risk · Only {Money(forecast.InstallmentPaid)} available for this installment.", ref row);
                }
                foreach (var expense in cash.Where(entry => entry.Amount < 0 &&
                    entry.Label != "Maintenance" && entry.Label != "Voluntary loan installment"))
                    AmountRow(content, expense.Label, expense.Amount, ref row);
                AmountRow(content, "Total cash out", -forecast.Expenses, ref row);
                Heading(content, state.Career == CampaignCareer.Military ? "Military funding" : "Debt and repayments", ref row);
                if (state.Career == CampaignCareer.Military)
                {
                    Line(content, $"{CampaignMilitary.RankName(CampaignMilitary.Rank(state))} · Assigned duty pays full base rate.", ref row);
                    string status = CampaignEconomy.RequisitionBlock(state, ledger) ??
                        (ledger.RequisitionMonth != state.Month ? "Monthly requisition available" :
                            ledger.RequisitionUsed ? "Monthly requisition used" : "Requisition roll awaiting selection");
                    Line(content, status + " · Market", ref row);
                    Line(content, "Contract equipment costs 150% of the standard price.", ref row);
                }
                Line(content, $"Warchest Debt · {Money(ledger.Debt)}", ref row);
                if (ledger.Debt > 0)
                {
                    Line(content, "Half of receipts goes to Warchest Debt first, up to the amount owed.", ref row);
                    if (state.Treasury > 0)
                        AmountCommand(content, "Repay Warchest", Math.Min(state.Treasury, ledger.Debt),
                            value => Transaction(new(CampaignEconomyAction.Repay, amount: value)), ref row);
                }
                if (ledger.Loan != null)
                    Line(content, $"Voluntary loan · {Money(ledger.Loan.Balance)}" + (ledger.Loan.Defaulted ? " · In default" : ""), ref row);
                Command(content, "Preview Advance Month", () => Preview(() => forecast, "Advance Month"), ref row);
                content.sizeDelta = new Vector2(0, row + 4);
            }
        }

        private void DrawHistory(RectTransform parent, CampaignEvent[] entries, int start)
        {
            ClearRows(parent);
            float row = 0;
            Heading(parent, "Transaction history · newest first", ref row);
            if (entries.Length == 0) Line(parent, "No transactions yet.", ref row);
            if (start > 0)
                Command(parent, "Newer transactions", () => DrawHistory(parent, entries, start - HistoryBatch), ref row);
            foreach (var entry in entries.Skip(start).Take(HistoryBatch))
            {
                string label = entry.Label;
                if (label == "Equipment purchase" && !string.IsNullOrEmpty(entry.RelatedId))
                    label += " · " + economy.UnitName(entry.RelatedId);
                string description = $"{CampaignWorkshop.MonthText(entry.Month)}   {label}";
                if (entry.Kind == CampaignEventKind.Cash) AmountRow(parent, description, entry.Amount, ref row);
                else Line(parent, description, ref row);
            }
            if (start + HistoryBatch < entries.Length)
                Command(parent, "Older transactions", () => DrawHistory(parent, entries, start + HistoryBatch), ref row);
            parent.sizeDelta = new Vector2(0, row + 3);
            parent.anchoredPosition = Vector2.zero;
        }

        private static void ClearRows(RectTransform content)
        {
            content.GetComponent<CampaignRowLayout>()?.Clear();
            foreach (Transform child in content)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }
}
