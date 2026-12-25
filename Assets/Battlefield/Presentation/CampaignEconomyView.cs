using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignEconomyView
    {
        private readonly RectTransform root;
        private readonly CampaignSession session;
        private readonly CampaignEconomy economy;
        private readonly StrategicAtlas atlas;
        private readonly Action<CampaignState> committed;
        private RectTransform body;
        private HudText summary;
        internal enum Page { Market, Finances, Loans, Factions }
        private Page page;
        private bool selling;
        private readonly bool directReview;
        private readonly LocalUnitDatabase catalog;
        private readonly CampaignPersonnel personnel;
        private Guid selectedUnit;
        private string message;
        internal bool IsOpen => root != null && root.gameObject.activeSelf;

        internal CampaignEconomyView(RectTransform parent, CampaignSession session, CampaignEconomy economy,
            StrategicAtlas atlas, Page page, Action<CampaignState> committed, LocalUnitDatabase catalog, CampaignPersonnel personnel, bool directReview)
        {
            (this.session, this.economy, this.atlas, this.committed, this.page) = (session, economy, atlas, committed, page);
            this.directReview = directReview;
            (this.catalog, this.personnel) = (catalog, personnel);
            root = HudWidgets.Rect(parent, "Campaign economy");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(.09f, .10f, .12f, .84f));
            if (!directReview) Draw();
        }

        internal void Close()
        {
            ReleaseEmblems();
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        internal void OpenTransaction(string title, Func<CampaignTransition> project, string[] review = null) =>
            Preview(project, title, review: review);

        private void Show(Page next)
        {
            page = next;
            message = null;
            Draw();
        }

        private RectTransform Panel(string title, out RectTransform content)
        {
            ReleaseEmblems();
            if (body != null)
            {
                body.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(body.gameObject);
            }
            body = HudWidgets.Rect(root, title + " window");
            body.anchorMin = new Vector2(.22f, .13f);
            body.anchorMax = new Vector2(.78f, .87f);
            body.offsetMin = Vector2.zero;
            body.offsetMax = Vector2.zero;
            HudWidgets.Surface(body, HudWidgets.Graphite);
            var top = Strip(body, 0, 39);
            HudWidgets.Surface(top, HudWidgets.Title);
            Text(top, title, 20, 8, 0, 0, 39).rectTransform.offsetMax = new Vector2(-300, 0);
            RightButton(top, "Close campaign economy", "Return", Close, 5, 86);
            if (!directReview && (page is Page.Finances or Page.Market))
            {
                var next = page == Page.Market ? Page.Finances : Page.Market;
                RightButton(top, "Switch campaign economy", next.ToString(), () => Show(next), 96, 96);
            }
            else if (!directReview && page == Page.Loans)
                RightButton(top, "Return to finances", "Finances", () => Show(Page.Finances), 96, 96);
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
                reviewing = false;
                var state = session.Snapshot();
                var ledger = CampaignEconomy.Read(state);
                Panel(page.ToString(), out var content);
                var location = atlas.Systems.TryGetValue(state.LocationSystemId, out var world)
                    ? world.NameAt(CampaignCalendar.FirstDay(state.Month)) : state.LocationSystemId;
                summary.text = message ?? $"{location} · {Money(state.Treasury)} · {state.Month / 100:0000}-{state.Month % 100:00}";
                switch (page)
                {
                    case Page.Market: DrawMarket(state, ledger, content); break;
                    case Page.Finances: DrawFinances(state, ledger, content); break;
                    case Page.Loans: DrawLoans(state, ledger, content); break;
                    case Page.Factions: DrawFactions(state, content); break;
                }
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                Panel(page.ToString(), out _);
                summary.text = error.Message;
            }
        }

        private void DrawMarket(CampaignState state, CampaignAccounts ledger, RectTransform content)
        {
            body.anchorMin = new Vector2(.08f, .08f);
            body.anchorMax = new Vector2(.92f, .92f);
            var scroll = (RectTransform)content.parent.parent;
            scroll.anchorMin = new Vector2(.65f, 0);
            scroll.offsetMax = new Vector2(-6, -143);
            summary.textWrappingMode = TextWrappingModes.NoWrap;
            summary.overflowMode = TextOverflowModes.Ellipsis;
            summary.transform.SetParent(body.GetChild(0), false);
            CampaignEquipmentList.Span(summary.rectTransform, 0, 1, 0, 39);
            summary.rectTransform.offsetMin = new Vector2(340, -39);
            summary.rectTransform.offsetMax = new Vector2(-205, 0);
            var buy = HudWidgets.Button(body.GetChild(0), "Market buy", "Buy", () => { selling = false; Draw(); });
            var sell = HudWidgets.Button(body.GetChild(0), "Market sell", "Sell", () => { selling = true; Draw(); });
            HudWidgets.Place((RectTransform)buy.transform, 128, 4, 98, 31);
            HudWidgets.Place((RectTransform)sell.transform, 231, 4, 98, 31);
            sell.interactable = state.Career == CampaignCareer.Mercenary;
            (selling ? sell : buy).targetGraphic.color = HudWidgets.Title;
            var market = economy.Market(state);
            var entries = new System.Collections.Generic.List<CampaignCard>();
            string empty = market.Faction == null ? "No verified local market at this location." : "No equipment offers this month.";
            if (selling)
            {
                empty = "No owned equipment.";
                var workshop = CampaignWorkshop.Read(state);
                foreach (var unit in state.Units)
                {
                    var card = CampaignCard.Owned(state, unit, personnel, workshop, catalog);
                    card.Order = new(CampaignEconomyAction.Sell, unit.Id);
                    long? epv = economy.EquipmentEpv(unit.VariantId);
                    card.Offer = epv.HasValue ? Money(CampaignPricing.Resale(epv.Value)) : "Unknown value";
                    card.Source = "Owned equipment · resale";
                    entries.Add(card);
                }
            }
            else if (state.Career == CampaignCareer.Military)
            {
                empty = ledger.RequisitionUsed ? "Monthly requisition filled." : "No eligible requisition result.";
                foreach (var option in economy.RequisitionOptions(state))
                {
                    var card = CampaignCard.Stock(catalog, CampaignEconomy.LotId(state.Id, state.Month, option.Variant), option.Variant);
                    card.Order = new(CampaignEconomyAction.Requisition, tableShift: option.TableShift, rowShift: option.RowShift);
                    card.Offer = Money(option.Price);
                    card.Affordable = state.Treasury >= option.Price;
                    card.Source = $"Requisition · {ledger.TableDie + option.TableShift}/{ledger.RowDie + option.RowShift}" +
                        (option.Adapted ? " · Era catalog fallback" : " · Published table");
                    entries.Add(card);
                }
            }
            else
            {
                var stock = market.Stock.Where(item => item.Source != CampaignStockSource.Recruitment && !item.Sold).ToArray();
                foreach (var lot in stock.GroupBy(item => (item.Variant, item.Price, item.Source)))
                {
                    var entry = lot.First();
                    long price = economy.OfferPrice(state, market, entry);
                    var card = CampaignCard.Stock(catalog, entry.Id, entry.Variant);
                    card.Order = new(CampaignEconomyAction.Buy, entry.Id);
                    card.Offer = $"×{lot.Count()} · {Money(price)}";
                    card.Affordable = state.Treasury >= price;
                    card.Source = entry.Source switch
                    {
                        CampaignStockSource.Manufactured => "Local manufacturing",
                        CampaignStockSource.Salvage => "Surplus salvage",
                        _ => "Planetary stock"
                    };
                    entries.Add(card);
                }
            }
            var list = new CampaignEquipmentList(body, catalog, Select);
            list.Bind(entries, selectedUnit);

            void Select(CampaignCard card)
            {
                foreach (Transform child in content) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
                float row = 0;
                if (card == null)
                {
                    Line(content, entries.Count == 0 ? empty : "No matching units.", ref row);
                    if (state.Career == CampaignCareer.Military && ledger.RequisitionMonth != state.Month)
                        Command(content, "Roll monthly requisition", () => Transaction(new(CampaignEconomyAction.RollRequisition)), ref row);
                }
                else
                {
                    selectedUnit = card.Slot.Id;
                    Heading(content, card.Slot.DisplayName, ref row);
                    Line(content, card.Source, ref row);
                    Line(content, card.Offer, ref row);
                    if (!card.Affordable) Line(content, "Insufficient funds.", ref row);
                    var proposal = session.PreviewAction(economy.Action(card.Order));
                    foreach (var issue in proposal.Blockers) Line(content, issue, ref row);
                    if (proposal.CanConfirm) Line(content, "After transaction · " + Money(proposal.ProjectedBalance), ref row);
                    var action = Command(content, selling ? "Sell equipment" : state.Career == CampaignCareer.Military ?
                        "Requisition equipment" : "Buy equipment", () => Transaction(card.Order), ref row);
                    action.interactable = proposal.CanConfirm;
                }
                content.sizeDelta = new Vector2(0, row + 3);
            }
        }

        private void Transaction(CampaignEconomyOrder order) =>
            Preview(() => session.PreviewAction(economy.Action(order)), order.Action == CampaignEconomyAction.RollRequisition
                ? "Roll faction requisition" : "Confirm " + order.Action.ToString().ToLowerInvariant(),
                concealDice: order.Action == CampaignEconomyAction.RollRequisition);

        private void Preview(Func<CampaignTransition> project, string title, bool concealDice = false, string[] review = null)
        {
            try
            {
                reviewing = true;
                var preview = project();
                Panel(title, out var content);
                body.anchorMin = new Vector2(.16f, .13f);
                body.anchorMax = new Vector2(.84f, .87f);
                summary.text = $"{Money(preview.StartingBalance)} → {Money(preview.ProjectedBalance)}" +
                    $"  ·  In {Money(preview.Income)}  ·  Out {Money(preview.Expenses)}";
                float row = 0;
                if (review != null)
                {
                    foreach (var line in review) Line(content, line, ref row);
                }
                foreach (var blocker in preview.Blockers) Line(content, blocker, ref row);
                if (concealDice) Line(content, "One roll per month. The dice are revealed on confirmation.", ref row);
                else foreach (var effect in preview.Events)
                {
                    if (review != null && (effect.Kind is CampaignEventKind.TravelArrived or CampaignEventKind.TravelDeparted ||
                        effect.Label == "Transportation" || effect.Label.StartsWith("Employer covers ", StringComparison.Ordinal))) continue;
                    if (effect.Kind == CampaignEventKind.Cash) AmountRow(content, effect.Label, effect.Amount, ref row);
                    else Line(content, effect.Label, ref row);
                }
                Button accept = null;
                accept = Command(content, "Confirm transaction", () =>
                {
                    bool finished = false;
                    try
                    {
                        if (session.Confirm(preview))
                        {
                            finished = true;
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
                    if (!directReview) Draw();
                    else if (finished) Close();
                    else
                    {
                        summary.text = message;
                        accept.interactable = false;
                    }
                }, ref row);
                accept.interactable = preview.CanConfirm;
                if (review != null) accept.GetComponentInChildren<HudText>().text = title == "Review travel" ? "Confirm travel" : "Confirm enlistment";
                Command(content, "Cancel", directReview ? Close : Draw, ref row);
                content.sizeDelta = new Vector2(0, row + 3);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                message = error.Message;
                if (directReview)
                {
                    Panel(title, out _);
                    summary.text = message;
                }
                else Draw();
            }
        }

        private TMP_InputField AmountCommand(RectTransform parent, string caption, long amount, Action<long> apply, ref float y)
        {
            var row = Strip(parent, y, 32);
            var input = HudWidgets.Input(row, caption + " amount", "Whole C-Bills");
            input.characterLimit = 19;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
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
            return input;
        }

        private static void Heading(RectTransform parent, string label, ref float y)
        {
            var row = Strip(parent, y, 27);
            HudWidgets.Surface(row, HudWidgets.Title);
            var heading = Text(row, label, 15, 5, 0, 0, 27);
            heading.rectTransform.anchorMin = Vector2.zero;
            heading.rectTransform.offsetMin = new Vector2(5, 0);
            heading.rectTransform.offsetMax = new Vector2(-5, 0);
            y += CampaignRowLayout.Fit(row, heading, 27, 5) + 3;
        }

        private static void Line(RectTransform parent, string label, ref float y)
        {
            var row = Strip(parent, y, 30);
            var text = Text(row, label, 15, 5, 0, 0, 30);
            text.rectTransform.offsetMax = new Vector2(-5, 0);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.offsetMin = new Vector2(5, 0);
            float height = CampaignRowLayout.Fit(row, text, 30, 6);
            y += height + 2;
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
            if (w == 0) text.rectTransform.anchorMax = Vector2.one;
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
