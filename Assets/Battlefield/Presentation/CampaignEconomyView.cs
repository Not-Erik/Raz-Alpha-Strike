using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignEconomyView
    {
        private readonly RectTransform root;
        private readonly CampaignSession session;
        private readonly CampaignEconomy economy;
        private readonly StrategicAtlas atlas;
        private readonly Action<CampaignState> committed;
        private RectTransform body;
        private HudText summary;
        private bool finances;
        private string message;
        internal bool IsOpen => root != null && root.gameObject.activeSelf;

        internal CampaignEconomyView(RectTransform parent, CampaignSession session, CampaignEconomy economy,
            StrategicAtlas atlas, bool finances, Action<CampaignState> committed)
        {
            (this.session, this.economy, this.atlas, this.committed, this.finances) = (session, economy, atlas, committed, finances);
            root = HudWidgets.Rect(parent, "Campaign economy");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(.09f, .10f, .12f, .84f));
            Draw();
        }

        internal void Close()
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        internal void OpenTransaction(string title, Func<CampaignTransition> project) => Preview(project, title);

        private RectTransform Panel(string title, out RectTransform content)
        {
            if (body != null)
            {
                body.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(body.gameObject);
            }
            body = HudWidgets.Rect(root, "Economic panel");
            body.anchorMin = new Vector2(.22f, .13f);
            body.anchorMax = new Vector2(.78f, .87f);
            body.offsetMin = Vector2.zero;
            body.offsetMax = Vector2.zero;
            HudWidgets.Surface(body, HudWidgets.Graphite);
            var top = Strip(body, 0, 39);
            HudWidgets.Surface(top, HudWidgets.Title);
            Text(top, title, 20, 8, 0, 180, 39);
            RightButton(top, "Close campaign economy", "Return", Close, 5, 86);
            RightButton(top, "Switch campaign economy", finances ? "Market" : "Finances", () =>
            { finances = !finances; message = null; Draw(); }, 96, 96);
            summary = Text(body, message ?? "", 14, 8, 43, 0, 46);
            summary.rectTransform.anchorMax = Vector2.one;
            summary.rectTransform.offsetMax = new Vector2(-8, -43);
            summary.textWrappingMode = TextWrappingModes.Normal;
            var scroll = HudWidgets.Scroll(body, "Finance and market entries", out content);
            scroll.anchorMin = Vector2.zero;
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(6, 6);
            scroll.offsetMax = new Vector2(-6, -92);
            return body;
        }

        private void Draw()
        {
            try
            {
                var state = session.Snapshot();
                var ledger = CampaignEconomy.Read(state);
                Panel(finances ? "Finances" : "Market", out var content);
                var location = atlas.Systems.TryGetValue(state.LocationSystemId, out var world)
                    ? world.NameAt(CampaignCalendar.FirstDay(state.Month)) : state.LocationSystemId;
                summary.text = message ?? $"{location} · {Money(state.Treasury)} · {state.Month / 100:0000}-{state.Month % 100:00}";
                float row = 0;
                if (finances) DrawFinances(state, ledger, content, ref row);
                else DrawMarket(state, ledger, content, ref row);
                content.sizeDelta = new Vector2(0, row + 3);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                Panel(finances ? "Finances" : "Market", out _);
                summary.text = error.Message;
            }
        }

        private void DrawMarket(CampaignState state, CampaignAccounts ledger, RectTransform content, ref float row)
        {
            var market = economy.Market(state);
            if (market.Faction == null) Line(content, "No verified local market at this location.", ref row);
            if (state.Career == CampaignCareer.Military)
            {
                Heading(content, "Faction requisitions", ref row);
                if (ledger.RequisitionMonth != state.Month)
                    Command(content, "Roll monthly requisition", () => Transaction(new(CampaignEconomyAction.RollRequisition)), ref row);
                else
                {
                    Line(content, $"Rolled {ledger.TableDie} / {ledger.RowDie}" +
                        (ledger.RequisitionUsed ? " · Filled" : ""), ref row);
                    var options = economy.RequisitionOptions(state).ToArray();
                    if (!ledger.RequisitionUsed && options.Length == 0)
                        Line(content, "This roll has no eligible result.", ref row);
                    foreach (var option in options)
                        Command(content, $"{economy.UnitName(option.Variant)} · {Money(option.Price)}" +
                            $" · {ledger.TableDie + option.TableShift}/{ledger.RowDie + option.RowShift}" +
                            (option.Adapted ? " · Era catalog fallback" : " · Published table"),
                            () => Transaction(new(CampaignEconomyAction.Requisition, tableShift: option.TableShift,
                                rowShift: option.RowShift)), ref row);
                }
            }
            else
            {
                Heading(content, "Equipment", ref row);
                var equipment = market.Stock.Where(item => item.Source != CampaignStockSource.Recruitment && !item.Sold).ToArray();
                if (equipment.Length == 0) Line(content, "No equipment offers this month.", ref row);
                foreach (var entry in equipment)
                {
                    string origin = entry.Source switch
                    {
                        CampaignStockSource.Manufactured => "Local manufacturing",
                        CampaignStockSource.Salvage => "Surplus salvage",
                        _ => "Planetary stock"
                    };
                    Command(content, $"{economy.UnitName(entry.Variant)} · {Money(economy.OfferPrice(state, market, entry))} · {origin}",
                        () => Transaction(new(CampaignEconomyAction.Buy, entry.Id)), ref row);
                }
            }
            Heading(content, "Recruitment", ref row);
            var recruits = market.Stock.Where(item => item.Source == CampaignStockSource.Recruitment && !item.Sold).ToArray();
            if (recruits.Length == 0) Line(content, "No permanent pilots available this month.", ref row);
            foreach (var entry in recruits)
            {
                var pilot = economy.PreviewRecruit(state, market, entry);
                Command(content, $"{pilot.Name} · Skill {entry.Skill} · {Money(economy.OfferPrice(state, market, entry))}",
                    () => Transaction(new(CampaignEconomyAction.Recruit, entry.Id)), ref row);
            }
            if (state.Career != CampaignCareer.Mercenary) return;
            Heading(content, "Sell owned equipment", ref row);
            foreach (var unit in state.Units)
            {
                long? epv = economy.EquipmentEpv(unit.VariantId);
                string quote = (ledger.DamagedEquipment.Contains(unit.Id) || CampaignWorkshop.BlocksSale(state, unit.Id)) ? "Repair required" :
                    epv.HasValue ? Money(CampaignPricing.Resale(epv.Value)) : "Unknown value";
                Command(content, $"{economy.UnitName(unit.VariantId)} · {quote}", () =>
                    Transaction(new(CampaignEconomyAction.Sell, unit.Id)), ref row);
            }
        }

        private void DrawFinances(CampaignState state, CampaignAccounts ledger, RectTransform content, ref float row)
        {
            var upkeep = economy.Maintenance(state);
            Line(content, "Monthly maintenance · " + (upkeep is long cost ? Money(cost) : "Missing equipment PV"), ref row);
            Line(content, $"Warchest Debt · {Money(ledger.Debt)}", ref row);
            if (ledger.Loan is { } loan)
                Line(content, $"Voluntary loan · {Money(loan.Balance)} · " +
                    (loan.Defaulted ? "In default" : $"Next installment {Money(CampaignEconomy.LoanDue(loan))}"), ref row);
            if (ledger.Debt > 0 || ledger.Loan != null)
                AmountCommand(content, "Repay", Math.Min(state.Treasury, ledger.Debt > 0 ? ledger.Debt : ledger.Loan.Balance),
                    value => Transaction(new(CampaignEconomyAction.Repay, amount: value)), ref row);
            if (ledger.Loan == null && state.Career == CampaignCareer.Mercenary)
            {
                if (economy.LoanBlock(state) is string issue) Line(content, issue, ref row);
                else AmountCommand(content, "Request loan", CampaignPricing.LoanLimit(state.Scale),
                    value => Transaction(new(CampaignEconomyAction.Borrow, amount: value)), ref row);
            }
            Command(content, "Preview Advance Month", () => Preview(session.PreviewAdvance, "Advance Month"), ref row);
            Heading(content, "Transaction history", ref row);
            var entries = state.History.Where(entry => entry.Kind != CampaignEventKind.MonthOpened).Reverse().ToArray();
            if (entries.Length == 0) Line(content, "There are no logged transactions.", ref row);
            foreach (var entry in entries)
            {
                string effect = entry.Amount != 0 ? " · " + Money(entry.Amount) : entry.Roll is int die ? " · D6 " + die : "";
                Line(content, $"{entry.Month / 100:0000}-{entry.Month % 100:00} · {entry.Label}{effect}", ref row);
            }
        }

        private void Transaction(CampaignEconomyOrder order) =>
            Preview(() => session.PreviewAction(economy.Action(order)), order.Action == CampaignEconomyAction.RollRequisition
                ? "Roll faction requisition" : "Confirm " + order.Action.ToString().ToLowerInvariant(),
                concealDice: order.Action == CampaignEconomyAction.RollRequisition);

        private void Preview(Func<CampaignTransition> project, string title, bool concealDice = false)
        {
            try
            {
                var preview = project();
                Panel(title, out var content);
                summary.text = $"{Money(preview.StartingBalance)} → {Money(preview.ProjectedBalance)}" +
                    $"  ·  In {Money(preview.Income)}  ·  Out {Money(preview.Expenses)}";
                float row = 0;
                foreach (var blocker in preview.Blockers) Line(content, blocker, ref row);
                if (concealDice) Line(content, "One roll per month. The dice are revealed on confirmation.", ref row);
                else foreach (var effect in preview.Events)
                    Line(content, effect.Label + (effect.Amount == 0 ? "" : " · " + Money(effect.Amount)), ref row);
                var accept = Command(content, "Confirm transaction", () =>
                {
                    try
                    {
                        if (session.Confirm(preview))
                        {
                            message = "Transaction recorded.";
                            committed(session.Snapshot());
                        }
                        else
                        {
                            session.Reload();
                            committed(session.Snapshot());
                            message = "The save changed. Review a new transaction preview.";
                        }
                    }
                    catch (Exception error) when (ArmyLibrary.FileError(error)) { message = error.Message; }
                    Draw();
                }, ref row);
                accept.interactable = preview.CanConfirm;
                Command(content, "Cancel", Draw, ref row);
                content.sizeDelta = new Vector2(0, row + 3);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            { message = error.Message; Draw(); }
        }

        private void AmountCommand(RectTransform parent, string caption, long amount, Action<long> apply, ref float y)
        {
            var row = Strip(parent, y, 32);
            var input = HudWidgets.Input(row, caption + " amount", "Whole C-Bills");
            input.characterLimit = 19;
            input.SetTextWithoutNotify(amount.ToString(CultureInfo.InvariantCulture));
            HudWidgets.Place((RectTransform)input.transform, 4, 0, 170, 30);
            var button = HudWidgets.Button(row, caption, caption, () =>
            {
                if (long.TryParse(input.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long value))
                    apply(value);
                else summary.text = "Enter a whole C-Bill amount.";
            });
            HudWidgets.Place((RectTransform)button.transform, 181, 0, 149, 30);
            y += 36;
        }

        private static void Heading(RectTransform parent, string label, ref float y)
        {
            var row = Strip(parent, y, 27);
            HudWidgets.Surface(row, HudWidgets.Title);
            Text(row, label, 15, 5, 0, 300, 27);
            y += 30;
        }

        private static void Line(RectTransform parent, string label, ref float y)
        {
            var row = Strip(parent, y, 30);
            var text = Text(row, label, 15, 5, 0, 0, 30);
            text.rectTransform.anchorMax = new Vector2(1, 1);
            text.rectTransform.offsetMax = new Vector2(-5, 0);
            text.overflowMode = TextOverflowModes.Ellipsis;
            y += 32;
        }

        private static Button Command(RectTransform parent, string label, Action action, ref float y)
        {
            var row = Strip(parent, y, 32);
            var button = HudWidgets.Button(row, label, label, action);
            HudWidgets.Fill((RectTransform)button.transform, 1);
            var text = button.GetComponentInChildren<HudText>();
            text.richText = false;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.overflowMode = TextOverflowModes.Ellipsis;
            y += 35;
            return button;
        }

        private static RectTransform Strip(RectTransform parent, float y, float h)
        {
            var rect = HudWidgets.Rect(parent, "Campaign row");
            rect.anchorMax = Vector2.one;
            HudWidgets.Place(rect, 0, y, 0, h);
            return rect;
        }

        private static HudText Text(RectTransform parent, string label, int size, float x, float y, float w, float h)
        {
            var text = HudWidgets.Label(parent, label, label, size);
            text.richText = false;
            HudWidgets.Place(text.rectTransform, x, y, w, h);
            return text;
        }

        private static void RightButton(RectTransform parent, string name, string caption, Action action, float x, float w)
        {
            var button = (RectTransform)HudWidgets.Button(parent, name, caption, action).transform;
            HudWidgets.Anchor(button, 1, 1);
            HudWidgets.Place(button, -x, 4, w, 31);
        }

        private static string Money(long amount) => $"{amount:N0} C-Bills";
    }
}
