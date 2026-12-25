using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContractsView
    {
        private readonly RectTransform root, panel;
        private readonly CampaignSession session;
        private readonly CampaignContracts rules;
        private readonly CampaignEconomy economy;
        private readonly StrategicAtlas atlas;
        private readonly StrategicJumpGraph graph;
        private readonly Action<CampaignState> changed;
        private readonly HashSet<Guid> roster = new();
        private readonly Dictionary<Guid, int> barracksExtras = new();
        private RectTransform body, modal;
        private bool choosingForce;
        private int scale = 1, selectionScale = 1, displayMonth;
        private string selected, selectionKey, message;
        private int[] terms;
        private enum Tab { Available, Active, History }
        private Tab tab;
        private bool hire;
        private string historyId;
        private float scrollOffset;
        private ScrollRect detailScroll;
        private RectTransform cardList;
        private float row;

        internal CampaignContractsView(RectTransform parent, CampaignSession session, CampaignContracts rules, CampaignEconomy economy,
            StrategicAtlas atlas, StrategicJumpGraph graph, Action<CampaignState> changed,
            CampaignFileStore store = null, LocalUnitDatabase units = null, CampaignPersonnel personnel = null,
            Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launch = null, Func<ArmyBuilderView.RuleState> battleRules = null)
        {
            (this.session, this.rules, this.economy, this.atlas, this.graph, this.changed) = (session, rules, economy, atlas, graph, changed);
            (this.store, this.units, this.personnel, this.launch, this.battleRules) = (store, units, personnel, launch, battleRules);
            root = HudWidgets.Rect(parent, "Campaign contracts");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(.08f, .09f, .11f, .85f));
            panel = HudWidgets.Rect(root, "Contract management panel");
            panel.anchorMin = new Vector2(.09f, .07f);
            panel.anchorMax = new Vector2(.91f, .93f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            var state = session.Snapshot();
            scale = state.Scale;
            try
            {
                var ledger = CampaignContracts.Read(state);
                if (ledger.Active != null) tab = Tab.Active;
                else if (CampaignContracts.BoardBlock(state, ledger) == null && !CampaignContracts.CurrentBoard(state, ledger))
                {
                    var board = session.PreviewAction(rules.RefreshOffers());
                    if (!board.CanConfirm) message = string.Join(" ", board.Blockers);
                    else
                    {
                        if (!session.Confirm(board)) session.Reload();
                        changed(session.Snapshot());
                    }
                }
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                message = error.Message;
            }
            Draw();
        }

        internal bool IsOpen => root != null && root.gameObject.activeSelf;
        internal void Back()
        {
            if (modal != null)
            {
                Clear(ref modal);
                if (choosingForce)
                {
                    choosingForce = false;
                    Draw();
                }
                return;
            }
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void Draw()
        {
            if (detailScroll != null) scrollOffset = detailScroll.content.anchoredPosition.y;
            Clear(ref body);
            body = HudWidgets.Rect(panel, "Contract contents");
            HudWidgets.Fill(body);
            var title = Row(body, 0, 40);
            HudWidgets.Surface(title, HudWidgets.Title);
            var state = session.Snapshot();
            displayMonth = state.Month;
            bool military = state.Career == CampaignCareer.Military;
            var heading = Text(title, military ? "Orders" : "Contracts", 20);
            heading.rectTransform.offsetMax = new Vector2(-108, 0);
            var back = HudWidgets.Button(title, "Close contracts", "Return", Back);
            var close = (RectTransform)back.transform;
            HudWidgets.Anchor(close, 1, 1);
            HudWidgets.Place(close, -6, 3, 94, 34);
            foreach (Tab page in Enum.GetValues(typeof(Tab)))
            {
                var button = HudWidgets.Button(body, "Contract " + page, page.ToString(), () =>
                {
                    tab = page;
                    ResetScroll();
                    Draw();
                });
                var rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2((int)page / 3f, 1);
                rect.anchorMax = new Vector2(((int)page + 1) / 3f, 1);
                rect.offsetMin = new Vector2(6, -80);
                rect.offsetMax = new Vector2(-6, -44);
                if (page == tab) button.targetGraphic.color = HudWidgets.Title;
            }
            Text(Row(body, 83, 31), $"{World(state.LocationSystemId, state)} · {CampaignWorkshop.MonthText(state.Month)}   ·   " +
                $"General reputation {state.GeneralReputation:+#;-#;0}   ·   {state.Treasury:N0} C-Bills", 15);
            Column("Contract cards", 0, .46f, out var list);
            cardList = list;
            detailScroll = Column("Contract details", .46f, 1, out var content);
            row = 0;
            try
            {
                var ledger = CampaignContracts.Read(state);
                if (message != null) Line(content, message);
                if (tab == Tab.Active)
                {
                    if (ledger.Active == null)
                        Line(list, military ? "No active assignment. Request orders under Available." :
                            "No active contract. Choose an offer under Available.");
                    else
                    {
                        var active = ledger.Active;
                        Card(list, state, active.Offer, active.Terms, active.Scale, true, null,
                            $"{active.PaidMonths}/{active.Schedule.Length} months served");
                        Manage(content, state, active);
                    }
                }
                else if (tab == Tab.History)
                    History(list, content, state, ledger);
                else if (ledger.Active != null || state.Travel.HasValue || CampaignPersonnel.Read(state).Ended)
                    Line(list, military ? rules.AssignmentBlock(state, ledger, out _, out _, out _) :
                        CampaignContracts.BoardBlock(state, ledger));
                else
                {
                    if (military) Military(list, content, state, ledger);
                    else Board(list, content, state, ledger);
                    CareerActions(content, state);
                }
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                Line(content, error.Message);
            }
            content.sizeDelta = new Vector2(0, row + 4);
            Canvas.ForceUpdateCanvases();
            detailScroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(scrollOffset, 0,
                Mathf.Max(0, content.sizeDelta.y - detailScroll.viewport.rect.height)));

            ScrollRect Column(string name, float left, float right, out RectTransform rows)
            {
                var scroll = HudWidgets.Scroll(body, name, out rows);
                scroll.anchorMin = new Vector2(left, 0);
                scroll.anchorMax = new Vector2(right, 1);
                scroll.offsetMin = new Vector2(6, 6);
                scroll.offsetMax = new Vector2(-6, -117);
                return scroll.GetComponent<ScrollRect>();
            }
        }

        private void ResetScroll()
        {
            scrollOffset = 0;
            if (detailScroll != null) detailScroll.content.anchoredPosition = Vector2.zero;
        }

        private void Card(RectTransform list, CampaignState state, ContractOffer offer, int[] steps, int contractScale,
            bool chosen, Action choose, string status = null)
        {
            var card = Row(list, list.sizeDelta.y, 168);
            card.name = "Contract card " + offer.Id;
            HudWidgets.Surface(card, HudWidgets.Background);
            if (choose != null)
            {
                var selector = HudWidgets.Button(card, "Select contract " + offer.Id, "", choose, label: false);
                HudWidgets.Fill((RectTransform)selector.transform);
            }
            string type = offer.Focus == offer.Kind.ToString() || offer.Focus == "Assigned " + offer.Kind
                ? offer.Focus : $"{offer.Kind} · {offer.Focus}";
            float y = 0;
            var title = Detail($"{type} · {ContractRules.Duration(offer.Kind)} months", 17, 34);
            HudWidgets.Surface(title, chosen ? HudWidgets.Title : HudWidgets.Graphite).raycastTarget = false;
            Detail($"{Faction(offer.Employer)} · {offer.EmployerType}", 15);
            Detail("Destination · " + World(offer.System, state) + (status == null ? "" : " · " + status), 15);
            Detail($"{ContractRules.MonthlyPay(contractScale, steps[0]):N0} C-Bills/month · Scale {contractScale}", 15);
            Detail($"{Term(ContractTerm.Transport, steps[1])} · {Term(ContractTerm.Support, steps[2])}", 14);
            Detail($"{Term(ContractTerm.Salvage, steps[3])} · {Term(ContractTerm.Command, steps[4])}", 14);
            card.sizeDelta = new Vector2(0, y + 5);
            list.sizeDelta = new Vector2(0, list.sizeDelta.y + y + 11);

            RectTransform Detail(string value, int size, float minimum = 25)
            {
                var strip = Row(card, y, minimum);
                var text = Text(strip, value, size);
                text.textWrappingMode = TextWrappingModes.Normal;
                float height = Mathf.Max(minimum, Mathf.Ceil(text.GetPreferredValues(value, list.rect.width - 12, 0).y) + 4);
                strip.sizeDelta = new Vector2(0, height);
                y += height;
                return strip;
            }
        }

        private void Board(RectTransform list, RectTransform content, CampaignState state, ContractLedger ledger)
        {
            if (!CampaignContracts.CurrentBoard(state, ledger))
            {
                Line(list, "The local board could not be loaded. Reopen Contracts to retry.");
                return;
            }
            if (ledger.Offers.Length == 0)
            {
                var board = ledger.Boards.FirstOrDefault(item => item.Month == state.Month && item.System == state.LocationSystemId);
                Line(list, board?.EmptyReason ?? (board?.Offers.Length > 0 ?
                    "All local offers have been used this month." : "No eligible regional offers this month."));
                return;
            }
            var current = ledger.Offers.FirstOrDefault(offer => offer.Id == selected);
            if (current == null)
            {
                current = ledger.Offers.FirstOrDefault(offer => rules.OfferBlock(state, offer) == null) ?? ledger.Offers[0];
                ChooseOffer(current, state.Scale);
            }
            foreach (var offer in ledger.Offers)
                Card(list, state, offer, offer.Terms, scale, offer == current, () =>
                {
                    if (offer != current) ChooseOffer(offer, state.Scale);
                    Draw();
                });
            Line(content, $"Employer {Faction(current.Employer)} · Standing {CampaignPricing.Standing(state, current.Employer):+#;-#;0}");
            Line(content, $"Opposition · {Faction(current.Enemy)}");
            if (rules.OfferBlock(state, current) is string issue)
            {
                Line(content, issue);
                return;
            }
            Line(content, $"Offered · {ContractRules.MonthlyPay(scale, current.Terms[0]):N0} C-Bills/month");
            Line(content, $"Negotiated · {ContractRules.MonthlyPay(scale, terms[0]):N0} C-Bills/month");
            string blocked = ContractRules.NegotiationBlock(current.Terms, terms, scale, state.GeneralReputation, out int remaining, out int total);
            var points = Row(content, row, 32);
            row += 35;
            points.name = "Negotiation points";
            var counter = Text(points, $"Negotiation points   {remaining}/{total}", 17);
            counter.color = HudWidgets.Amber;
            HudIcons.Hint(HudWidgets.Surface(points, HudWidgets.Background),
                $"Remaining / total. General reputation {state.GeneralReputation:+#;-#;0} gives {ContractRules.NegotiationAllowance(scale, state.GeneralReputation)} points (0 to twice Scale). " +
                "Each two steps conceded on one term give one extra point, up to two extra. Each step gained costs one point, including skipped steps. " +
                "Each term can improve by at most Scale steps. Reputation is reusable.", ShowNegotiationHint);
            Button(content, $"Contract Scale {scale}", () =>
            {
                var next = scale % 3 + 1;
                message = ContractRules.NegotiationBlock(current.Terms, terms, next, state.GeneralReputation);
                if (message == null) scale = next;
                else message += " Reset terms before reducing Scale.";
                Draw();
            });
            for (int i = 0; i < terms.Length; i++)
            {
                int index = i;
                var term = (ContractTerm)i;
                var strip = Row(content, row, 31);
                row += 33;
                var label = Text(strip, Term(term, terms[i]) + $"   (step {terms[i]})", 15);
                label.rectTransform.offsetMin = new Vector2(45, 0);
                label.rectTransform.offsetMax = new Vector2(-45, 0);
                Adjust(strip, "−", -1);
                Adjust(strip, "+", 1);

                void Adjust(RectTransform parent, string symbol, int direction)
                {
                    int next = ContractRules.Adjacent(term, terms[index], direction);
                    var proposed = (int[])terms.Clone();
                    proposed[index] = next;
                    string reason = next == terms[index] ? "This term is at its limit." :
                        ContractRules.NegotiationBlock(current.Terms, proposed, scale, state.GeneralReputation);
                    var button = HudWidgets.Button(parent, symbol, symbol, () =>
                    {
                        if (reason != null) return;
                        terms = proposed;
                        message = null;
                        Draw();
                    });
                    button.interactable = reason == null;
                    var rect = (RectTransform)button.transform;
                    HudWidgets.Anchor(rect, direction > 0 ? 1 : 0, 1);
                    HudWidgets.Place(rect, direction > 0 ? -2 : 2, 0, 38, 30);
                    if (reason != null) HudIcons.Hint(button.targetGraphic, reason, ShowNegotiationHint);
                }
            }
            Button(content, "Reset offered terms", () => { terms = (int[])current.Terms.Clone(); message = null; Draw(); });
            if (blocked != null) Line(content, blocked);
            bool ready = Roster(content, state, null, scale) && blocked == null;
            Button(content, "Review contract acceptance", () =>
            {
                if (ready) Review(rules.Accept(current.Id, scale, terms, roster.ToArray()));
            }).interactable = ready;
        }

        private void ChooseOffer(ContractOffer offer, int currentScale)
        {
            selected = offer.Id;
            message = null;
            terms = (int[])offer.Terms.Clone();
            ResetSelection(offer.Id, currentScale);
            ResetScroll();
        }

        private void Manage(RectTransform content, CampaignState state, CampaignContract contract)
        {
            Line(content, $"Employer {Faction(contract.Offer.Employer)} · Opposition {Faction(contract.Offer.Enemy)}");
            Line(content, $"Duty · {contract.PaidMonths}/{contract.Schedule.Length} paid months · {contract.Tracks.Length} {(contract.Tracks.Length == 1 ? "track" : "tracks")}");
            if (state.Travel.HasValue) { Line(content, "Travel arrival · " + CampaignWorkshop.MonthText(state.Travel.Value.ArrivalMonth)); return; }
            if (state.LocationSystemId != contract.Offer.System)
                Button(content, "Review transportation to work site", () => Preview(session.PreviewTravel(graph, contract.Offer.System, contract.Scale)));
            else if (contract.StartMonth == 0)
                Button(content, "Open first contract month", () => Review(rules.BeginDuty()));
            else if (CampaignContracts.Next(contract) is { } track)
            {
                ResetSelection(track.Id, contract.Scale);
                Line(content, $"Track · {track.Mission} · {(track.Attacker ? "Attacker" : "Defender")} · {CampaignWorkshop.MonthText(track.Month)}");
                if (track.Deployment == null)
                {
                    Button(content, $"Track Scale {selectionScale}", () => { selectionScale = selectionScale % contract.Scale + 1; Draw(); });
                    Roster(content, state, contract, selectionScale);
                    if (track.QuoteTrack == null) Button(content, "Generate temporary-hire quote", () => Review(rules.QuoteHire(track.Id)));
                    else if (track.Quote == null) Line(content, "No eligible temporary hire for the generated profile.");
                    else
                    {
                        var quote = track.Quote;
                        Button(content, $"{(hire ? "✓ " : "")}{quote.Pilot.Name} · {economy.UnitName(quote.Unit.VariantId)} · " +
                            $"Skill {quote.Pilot.Skill} · {quote.TrackHirePrice:N0} C-Bills/track", () => { hire = !hire; Draw(); });
                    }
                    Button(content, "Review deployment", () => Review(rules.Prepare(track.Id, selectionScale, roster.ToArray(), hire,
                        new Dictionary<Guid, int>(barracksExtras))));
                    if (CampaignEconomy.Read(state).Debt > 0)
                        Button(content, "Review Warchest Debt track skip", () => Review(rules.SkipInDebt()));
                }
                else
                {
                    Line(content, $"{track.Deployment.Length} units · {track.Bsp} BSP · {track.Command}");
                    Line(content, CampaignContracts.Complication(track.CommandRoll));
                    BattleActions(content, state, contract, track);
                }
            }
            else Line(content, "No unresolved tracks this month. Use Advance Month at headquarters.");
            Claims(content, state, contract);
            Salvage(content, contract);
            Followup(content, state, contract);
            if (CampaignContracts.Next(contract)?.Deployment == null)
            {
                Button(content, "Review emergency termination", () => Review(rules.End(true)));
                Button(content, "Review breach", () => Review(rules.End(false)));
            }
        }

        private void History(RectTransform list, RectTransform content, CampaignState state, ContractLedger ledger)
        {
            if (ledger.Archive.Length == 0)
                Line(list, state.Career == CampaignCareer.Military ? "No completed assignments yet." : "No concluded contracts yet.");
            var contract = ledger.Archive.FirstOrDefault(row => row.Offer.Id == historyId) ?? ledger.Archive.LastOrDefault();
            foreach (var past in ledger.Archive.Reverse())
                Card(list, state, past.Offer, past.Terms, past.Scale, past == contract, () =>
                {
                    historyId = past.Offer.Id;
                    ResetScroll();
                    Draw();
                }, past.Outcome.ToString());
            if (contract != null)
            {
                Line(content, $"{contract.Outcome} · {contract.PaidMonths}/{contract.Schedule.Length} paid months");
                Line(content, $"Employer {Faction(contract.Offer.Employer)} · Opposition {Faction(contract.Offer.Enemy)}");
                foreach (var track in contract.Tracks.Where(track => track.Outcome != TrackOutcome.Pending))
                    Line(content, $"{track.Mission} · {track.Outcome} · {track.Vp}/{track.EnemyVp} VP · {track.Pay + track.CargoBonus:N0} C-Bills");
                Claims(content, state, contract);
                Salvage(content, contract);
                Followup(content, state, contract);
                if (ledger.Active == null && CampaignContracts.CanReturn(state, contract))
                    Button(content, "Review employer-covered return", () => Preview(session.PreviewTravel(graph, contract.Offer.Origin, contract.Scale)));
                foreach (var record in CampaignPersonnel.Read(state).Records.Where(x => x.HireContract == contract.Offer.Id && x.Temporary && !x.Departed))
                {
                    string name = state.Pilots.FirstOrDefault(p => p.Id == record.PilotId).Name;
                    if (record.SuccessfulHireTrack && !record.Dead)
                        Button(content, "Review permanent offer · " + name, () => Review(rules.HireDisposition(contract.Offer.Id, record.PilotId, true)));
                    Button(content, "Review release · " + name, () => Review(rules.HireDisposition(contract.Offer.Id, record.PilotId, false)));
                }
            }
            foreach (var faction in state.FactionReputation.OrderBy(x => Faction(x.FactionId), StringComparer.Ordinal))
                Line(content, $"{Faction(faction.FactionId)} · {faction.Reputation:+#;-#;0}");
        }

        private void Claims(RectTransform content, CampaignState state, CampaignContract contract)
        {
            foreach (var item in CampaignWorkshop.Read(state).Expenses.Where(x => !x.Settled && x.Contract == contract.Offer.Id))
                Button(content, $"Review support claim · {item.Kind} · {item.BaseAmount:N0} C-Bills", () => Review(rules.Claim(contract.Offer.Id, item.Id)));
        }

        private void Salvage(RectTransform content, CampaignContract contract)
        {
            foreach (var track in contract.Tracks.Where(track => track.SalvageShare > 0 || track.SalvageLots.Length > 0))
            {
                Line(content, $"{track.Mission} · salvage share {track.SalvageShare:N0} C-Bills");
                foreach (var lot in track.SalvageLots)
                {
                    var condition = lot.Item.Condition;
                    var repair = rules.SalvageRepairQuote(lot);
                    Line(content, $"{lot.Item.Name} · {lot.Item.Departure} · armor damage {condition.Armor} · structure damage {condition.Structure}" +
                        (repair.HasValue ? $" · repair {repair:N0} C-Bills" : " · repair quote unavailable"));
                    if (lot.Claimed) Line(content, "Recovery complete");
                    else if (lot.Ransom && contract.Outcome == ContractOutcome.Open) Line(content, "Ransom opens after the contract");
                    else Button(content, $"Review {(lot.Ransom ? "ransom" : "acquisition")} · {lot.Price:N0} C-Bills",
                        () => Review(rules.ClaimSalvage(contract.Offer.Id, track.Id, lot.Id)));
                    if (units != null)
                        Button(content, "Preview miniature", () => PreviewSalvageModel(lot));
                }
            }
        }

        private void PreviewSalvageModel(CampaignSalvageLot lot)
        {
            if (!units.TryCreateDefinition(lot.Item.Variant, 4, out var definition, out var issue, applyCutoff: false))
            {
                message = issue;
                Draw();
                return;
            }
            Clear(ref modal);
            modal = HudWidgets.Rect(root, "Salvage model preview");
            HudWidgets.Fill(modal);
            HudWidgets.Surface(modal, new Color(0, 0, 0, .76f));
            var modelPanel = HudWidgets.Rect(modal, "Recovered equipment");
            modelPanel.anchorMin = new Vector2(.32f, .20f);
            modelPanel.anchorMax = new Vector2(.68f, .80f);
            HudWidgets.Surface(modelPanel, HudWidgets.Graphite);
            var miniature = new GameObject("Salvage miniature", typeof(RectTransform), typeof(RawImage), typeof(CatalogModelPreview));
            miniature.transform.SetParent(modelPanel, false);
            var frame = (RectTransform)miniature.transform;
            HudWidgets.Fill(frame);
            frame.offsetMin = new Vector2(6, 6);
            frame.offsetMax = new Vector2(-6, -43);
            var preview = miniature.GetComponent<CatalogModelPreview>();
            preview.Initialize(miniature.GetComponent<RawImage>(), orbit: true);
            preview.Show(definition.Profile.Kind.ToString(), null, lot.Item.Variant,
                  lot.Item.Name, definition.Profile.Size, MechGameplayVisuals.AssetIdFor(definition), definition.VisualPaint);
            var title = Text(modelPanel, lot.Item.Name, 17);
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.anchorMax = new Vector2(1, 1);
            title.rectTransform.offsetMin = new Vector2(8, -34);
            title.rectTransform.offsetMax = new Vector2(-98, -6);
            var returnButton = (RectTransform)HudWidgets.Button(modelPanel, "Close salvage model", "Return", () => Clear(ref modal)).transform;
            HudWidgets.Anchor(returnButton, 1, 1);
            HudWidgets.Place(returnButton, -5, 4, 86, 30);
        }

        private void ShowNegotiationHint(string value)
        {
            const string name = "Negotiation tooltip";
            var tooltip = (RectTransform)body.Find(name);
            if (value == null)
            {
                if (tooltip != null) tooltip.gameObject.SetActive(false);
                return;
            }
            if (tooltip == null)
            {
                tooltip = Row(body, 116, 32);
                tooltip.name = name;
                tooltip.anchorMin = new Vector2(.46f, 1);
                HudWidgets.Surface(tooltip, HudWidgets.Background).raycastTarget = false;
                var label = Text(tooltip, "", 15);
                label.textWrappingMode = TextWrappingModes.Normal;
                label.rectTransform.offsetMin = new Vector2(10, 6);
                label.rectTransform.offsetMax = new Vector2(-10, -6);
            }
            tooltip.gameObject.SetActive(true);
            var text = tooltip.GetComponentInChildren<HudText>();
            text.text = value;
            tooltip.sizeDelta = new Vector2(0, Mathf.Ceil(text.GetPreferredValues(value, tooltip.rect.width - 20, 0).y) + 12);
        }

        private string ForceSummary(CampaignState state, CampaignContract contract, int forceScale, out string issue,
            out int pv, out int capacity)
        {
            var limits = ForceScaleDefinition.For((ForceScale)forceScale).Value;
            var ids = roster.ToArray();
            issue = contract == null ? rules.SigningBlock(state, ids, forceScale, out pv, out capacity) :
                rules.RosterBlock(state, ids, forceScale, false, contract, out pv, out capacity);
            return $"{roster.Count} selected · {pv}/{(contract == null ? limits.ContractPv : limits.TrackPv)} Combat PV · " +
                $"{ForceScaleDefinition.DisplayCapacity(capacity)}/{ForceScaleDefinition.DisplayCapacity(limits.CapacityHalfUnits)} capacity";
        }

        private bool Roster(RectTransform content, CampaignState state, CampaignContract contract, int forceScale)
        {
            Button(content, "Select Force", () => OpenForce(state, contract, forceScale));
            Line(content, ForceSummary(state, contract, forceScale, out var issue, out _, out _));
            if (issue != null) Line(content, issue);
            if (contract != null)
            {
                foreach (var unit in state.Units.Where(u => roster.Contains(u.Id) && rules.IsBarracks(state, u)))
                {
                    int current = barracksExtras.GetValueOrDefault(unit.Id);
                    Button(content, $"{economy.UnitName(unit.VariantId)} · Barracks detachments · {current + 1}", () =>
                    {
                        if (current == 2) barracksExtras.Remove(unit.Id);
                        else barracksExtras[unit.Id] = current + 1;
                        Draw();
                    });
                }
            }
            return issue == null;
        }

        private void OpenForce(CampaignState state, CampaignContract contract, int forceScale)
        {
            var workshop = CampaignWorkshop.Read(state);
            var cards = state.Units.OrderBy(unit => unit.VariantId, StringComparer.Ordinal).ThenBy(unit => unit.Id)
                .Select(unit => CampaignCard.Owned(state, unit, personnel, workshop, units)).ToArray();
            var eligibility = new Dictionary<Guid, (string Issue, int Pv, int Capacity)>();
            foreach (var card in cards)
            {
                var id = card.Slot.Id;
                string equipmentIssue = card.Slot.Definition == null ? "This profile is missing or incompatible." :
                    units.GetHistoricalAvailability(card.Slot.VariantId, state.Month / 100) != HistoricalAvailability.ListedInEra
                        ? "Unavailable in this era." : card.Block;
                string reason = rules.RosterBlock(state, new[] { id }, forceScale, contract == null, contract,
                    out int pv, out int capacity, equipmentIssue: equipmentIssue);
                eligibility[id] = (reason, pv, capacity);
            }

            choosingForce = true;
            body.gameObject.SetActive(false);
            modal = HudWidgets.Rect(panel, "Contract force selection");
            HudWidgets.Fill(modal);
            var banner = Row(modal, 0, 38);
            HudWidgets.Surface(banner, HudWidgets.Title);
            var title = Text(banner, $"Select Force · {(contract == null ? "Contract" : "Track")} Scale {forceScale}", 19);
            title.rectTransform.offsetMax = new Vector2(-106, 0);
            var totals = Text(banner, "", 16);
            totals.name = "Force totals";
            totals.rectTransform.offsetMin = new Vector2(270, 0);
            totals.rectTransform.offsetMax = new Vector2(-106, 0);
            totals.alignment = TextAlignmentOptions.MidlineRight;
            var back = (RectTransform)HudWidgets.Button(banner, "Return from force selection", "Return", Back).transform;
            HudWidgets.Anchor(back, 1, 1);
            HudWidgets.Place(back, -5, 3, 94, 32);
            var scroll = HudWidgets.Scroll(modal, "Force details", out var details);
            scroll.anchorMin = new Vector2(.65f, 0);
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(6, 6);
            scroll.offsetMax = new Vector2(-6, -143);
            var list = new CampaignEquipmentList(modal, units, Toggle, multiple: true);
            Refresh();
            list.Bind(cards, Guid.Empty, true);

            void Toggle(CampaignCard card)
            {
                var id = card.Slot.Id;
                if (!roster.Add(id))
                {
                    roster.Remove(id);
                    barracksExtras.Remove(id);
                }
                Refresh();
            }

            void Refresh()
            {
                details.GetComponent<CampaignRowLayout>()?.Clear();
                foreach (Transform child in details)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
                row = 0;
                totals.text = ForceSummary(state, contract, forceScale, out var issue, out int pv, out int capacity);
                if (issue != null) Line(details, issue);
                Line(details, contract == null
                    ? "Select owned equipment for this contract. Reserves can be assigned a pilot or repaired before deployment."
                    : "Only ready units on the signed roster and eligible hires may deploy.");
                foreach (var card in cards)
                {
                    var id = card.Slot.Id;
                    card.InForce = roster.Contains(id);
                    card.SelectionBlock = null;
                    if (card.InForce == true)
                    {
                        Line(details, card.Slot.DisplayName + " · " + (card.Slot.Pilot?.DisplayName ?? "Unassigned"));
                        continue;
                    }
                    var cost = eligibility[id];
                    card.SelectionBlock = cost.Issue ?? CampaignContracts.RosterLimitBlock(forceScale, contract == null,
                        pv + cost.Pv, capacity + cost.Capacity);
                }
                foreach (var card in cards.Where(c => c.SelectionBlock != null))
                    Line(details, card.Slot.DisplayName + " · " + card.SelectionBlock);
                details.sizeDelta = new Vector2(0, row + 4);
            }
        }

        private void ResetSelection(string key, int currentScale)
        {
            if (selectionKey == key) return;
            selectionKey = key;
            roster.Clear();
            barracksExtras.Clear();
            selectionScale = currentScale;
            hire = false;
        }

        private string World(string id, CampaignState state) => atlas.Systems.TryGetValue(id, out var system)
            ? system.NameAt(CampaignCalendar.FirstDay(state.Month)) : id;
        private string Faction(string id) => CampaignCreation.FactionName(units, atlas, id, displayMonth);

        private static string Term(ContractTerm term, int step)
        {
            int value = ContractRules.Value(term, step);
            return term switch
            {
                ContractTerm.Command => "Command " + (ContractCommand)value,
                ContractTerm.Support => $"Repair {(step >= 9 ? 100 : value)}% · Loss {(step >= 9 ? value : 0)}%",
                ContractTerm.Salvage => value == -2 ? "Exchange salvage" : $"Salvage {value}%",
                _ => $"{term} {value}%"
            };
        }

        private void Review(ICampaignMonthlyRule rule, bool conceal = false)
        {
            try { Preview(session.PreviewAction(rule), conceal); }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            { message = error.Message; Draw(); }
        }

        private void Preview(CampaignTransition proposal, bool conceal = false)
        {
            Clear(ref modal);
            modal = HudWidgets.Rect(root, "Contract transaction confirmation");
            HudWidgets.Fill(modal);
            HudWidgets.Surface(modal, new Color(0, 0, 0, .7f));
            var dialog = HudWidgets.Rect(modal, "Review contract transaction");
            dialog.anchorMin = new Vector2(.24f, .22f);
            dialog.anchorMax = new Vector2(.76f, .78f);
            dialog.offsetMin = dialog.offsetMax = Vector2.zero;
            HudWidgets.Surface(dialog, HudWidgets.Graphite);
            var banner = Row(dialog, 0, 36);
            HudWidgets.Surface(banner, HudWidgets.Title);
            Text(banner, session.Snapshot().Career == CampaignCareer.Military ? "Review orders" : "Review contract transaction", 20);
            var scroll = HudWidgets.Scroll(dialog, "Contract effects", out var content);
            HudWidgets.Fill(scroll);
            scroll.offsetMin = new Vector2(5, 46);
            scroll.offsetMax = new Vector2(-5, -40);
            float oldRow = row;
            row = 0;
            if (proposal.CanConfirm)
            {
                var before = session.Snapshot();
                var active = CampaignContracts.Current(proposal.Snapshot());
                if (active != null && CampaignContracts.Current(before) == null)
                {
                    var offer = active.Offer;
                    Line(content, $"{offer.Focus} · {Faction(offer.Employer)} · {World(offer.System, before)}");
                    Line(content, $"{active.Schedule.Length} months · Scale {active.Scale} · {ContractRules.MonthlyPay(active.Scale, active.Terms[0]):N0} C-Bills/month");
                    Line(content, $"{Term(ContractTerm.Transport, active.Terms[1])} · {Term(ContractTerm.Support, active.Terms[2])}");
                    Line(content, $"{Term(ContractTerm.Salvage, active.Terms[3])} · {Term(ContractTerm.Command, active.Terms[4])}");
                }
                if (conceal) Line(content, "Confirm to roll and reveal this track’s employer purchase options.");
                foreach (var entry in proposal.Events.Where(entry => !conceal && entry.Kind != CampaignEventKind.Roll))
                    Line(content, entry.Label + (entry.Amount == 0 ? "" : $" · {entry.Amount:+#,0;-#,0} C-Bills"));
                Line(content, $"Projected treasury · {proposal.ProjectedBalance:N0} C-Bills");
            }
            else foreach (var block in proposal.Blockers) Line(content, block);
            content.sizeDelta = new Vector2(0, row + 4);
            row = oldRow;
            var approve = HudWidgets.Button(dialog, "Confirm contract transaction", "Confirm", () =>
            {
                try { message = session.Confirm(proposal) ? null : "Save changed. Review the order again."; }
                catch (Exception error) when (ArmyLibrary.FileError(error))
                {
                    message = error.Message;
                    Clear(ref modal);
                    Draw();
                    return;
                }
                if (message != null) session.Reload();
                var updated = session.Snapshot();
                changed(updated);
                var ledger = CampaignContracts.Read(updated);
                if (ledger.Active != null) tab = Tab.Active;
                else if (tab == Tab.Active) tab = Tab.History;
                ResetScroll();
                Clear(ref modal);
                Draw();
            }, HudWidgets.Amber);
            approve.interactable = proposal.CanConfirm;
            PlaceBottom((RectTransform)approve.transform, 8);
            PlaceBottom((RectTransform)HudWidgets.Button(dialog, "Cancel contract transaction", "Cancel",
                () => Clear(ref modal)).transform, 126);
        }

        private static void PlaceBottom(RectTransform item, float x)
        { HudWidgets.Anchor(item, 0, 0); HudWidgets.Place(item, x, -6, 112, 33); }

        private void Line(RectTransform parent, string value)
        {
            var strip = Row(parent, parent == cardList ? parent.sizeDelta.y : row, 30);
            var text = Text(strip, value, 15);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            float height = CampaignRowLayout.Fit(strip, text, 30, 5);
            if (parent == cardList) parent.sizeDelta = new Vector2(0, parent.sizeDelta.y + height + 3);
            else row += height + 3;
        }

        private Button Button(RectTransform parent, string label, Action action)
        {
            var strip = Row(parent, row, 30);
            var button = HudWidgets.Button(strip, label, label, action);
            HudWidgets.Fill((RectTransform)button.transform);
            var caption = button.GetComponentInChildren<HudText>();
            caption.richText = false;
            caption.textWrappingMode = TextWrappingModes.Normal;
            float height = CampaignRowLayout.Fit(strip, caption, 30, 6);
            row += height + 3;
            return button;
        }

        private static RectTransform Row(RectTransform parent, float y, float h)
        {
            var strip = HudWidgets.Rect(parent, "Contract row");
            strip.anchorMax = Vector2.one;
            HudWidgets.Place(strip, 0, y, 0, h);
            return strip;
        }

        private static HudText Text(RectTransform strip, string label, int size)
        {
            var text = HudWidgets.Label(strip, "Contract label", label, size);
            HudWidgets.Fill(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(6, 0);
            text.rectTransform.offsetMax = new Vector2(-6, 0);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.richText = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static void Clear(ref RectTransform target)
        {
            if (target == null) return;
            target.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(target.gameObject);
            target = null;
        }
    }
}
