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
        private int scale = 1, selectionScale = 1;
        private string selected, selectionKey, message;
        private int[] terms;
        private bool hire, archive;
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
            panel.anchorMin = new Vector2(.19f, .08f);
            panel.anchorMax = new Vector2(.81f, .92f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            scale = session.Snapshot().Scale;
            Draw();
        }

        internal bool IsOpen => root != null && root.gameObject.activeSelf;
        internal void Back()
        {
            if (modal != null) { Clear(ref modal); return; }
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void Draw()
        {
            Clear(ref body);
            body = HudWidgets.Rect(panel, "Contract contents");
            HudWidgets.Fill(body);
            var title = Row(body, 0, 38);
            HudWidgets.Surface(title, HudWidgets.Title);
            Text(title, "Contracts", 20);
            var back = HudWidgets.Button(title, "Close contracts", "Return", Back);
            var close = (RectTransform)back.transform;
            HudWidgets.Anchor(close, 1, 1);
            HudWidgets.Place(close, -6, 3, 94, 32);
            var log = HudWidgets.Button(title, "Contract archive", archive ? "Current" : "History", () => { archive = !archive; Draw(); });
            var logRect = (RectTransform)log.transform;
            HudWidgets.Anchor(logRect, 1, 1);
            HudWidgets.Place(logRect, -105, 3, 94, 32);
            var scroll = HudWidgets.Scroll(body, "Contract details", out var content);
            scroll.anchorMin = Vector2.zero;
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(6, 6);
            scroll.offsetMax = new Vector2(-6, -42);
            row = 0;
            try
            {
                var state = session.Snapshot();
                var ledger = CampaignContracts.Read(state);
                Line(content, $"General reputation {state.GeneralReputation:+#;-#;0}   ·   {state.Treasury:N0} C-Bills   ·   {CampaignWorkshop.MonthText(state.Month)}");
                if (message != null) Line(content, message);
                if (archive) History(content, state, ledger);
                else if (ledger.Active != null) Manage(content, state, ledger.Active);
                else if (state.Career == CampaignCareer.Military) Military(content, state);
                else if (state.Travel.HasValue) Line(content, "The company is in transit.");
                else Board(content, state, ledger);
                if (!archive && ledger.Active == null && !state.Travel.HasValue) CareerActions(content, state);
                content.sizeDelta = new Vector2(0, row + 4);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException)
            {
                Line(content, error.Message);
                content.sizeDelta = new Vector2(0, row + 4);
            }
        }

        private void Board(RectTransform content, CampaignState state, ContractLedger ledger)
        {
            if (ledger.OfferMonth != state.Month || ledger.OfferSystem != state.LocationSystemId)
            { Button(content, "Generate local offers", () => Review(rules.RefreshOffers())); return; }
            if (ledger.Offers.Length == 0) Line(content, "No eligible regional offers this month.");
            foreach (var offer in ledger.Offers)
                Button(content, $"{offer.Focus} · {World(offer.System, state)} · {Faction(offer.Employer)}", () =>
                { selected = offer.Id; terms = (int[])offer.Terms.Clone(); ResetSelection(offer.Id, state.Scale); Draw(); });
            var current = ledger.Offers.FirstOrDefault(offer => offer.Id == selected);
            if (current == null) return;
            Line(content, $"{current.EmployerType} · Employer {Faction(current.Employer)} ({CampaignPricing.Standing(state, current.Employer):+#;-#;0})" +
                $" · Opponent {Faction(current.Enemy)} · {ContractRules.Duration(current.Kind)} months");
            Button(content, $"Contract Scale {scale}", () => { scale = scale % 3 + 1; Draw(); });
            for (int i = 0; i < terms.Length; i++)
            {
                int index = i;
                var term = (ContractTerm)i;
                var strip = Row(content, row, 31);
                row += 33;
                var label = Text(strip, Term(term, terms[i]) + $"   (step {terms[i]})", 15);
                label.rectTransform.offsetMin = new Vector2(45, 0);
                label.rectTransform.offsetMax = new Vector2(-45, 0);
                Adjust(strip, "−", false, () => { terms[index] = ContractRules.Adjacent(term, terms[index], -1); Draw(); });
                Adjust(strip, "+", true, () => { terms[index] = ContractRules.Adjacent(term, terms[index], 1); Draw(); });
            }
            Button(content, "Reset offered terms", () => { terms = (int[])current.Terms.Clone(); Draw(); });
            Roster(content, state, null, scale);
            Button(content, "Review contract acceptance", () => Review(rules.Accept(current.Id, scale, terms, roster.ToArray())));
        }

        private void Manage(RectTransform content, CampaignState state, CampaignContract contract)
        {
            Line(content, $"{contract.Offer.Focus} · {World(contract.Offer.System, state)} · Scale {contract.Scale} · {contract.PaidMonths}/{contract.Schedule.Length} months");
            Line(content, $"Employer {Faction(contract.Offer.Employer)} · Opposition {Faction(contract.Offer.Enemy)}");
            Line(content, string.Join("  ·  ", contract.Terms.Select((value, index) => Term((ContractTerm)index, value))));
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
            else Line(content, "No unresolved tracks this month. Advance through Finances.");
            Claims(content, state, contract);
            Salvage(content, contract);
            Followup(content, state, contract);
            if (CampaignContracts.Next(contract)?.Deployment == null)
            {
                Button(content, "Review emergency termination", () => Review(rules.End(true)));
                Button(content, "Review breach", () => Review(rules.End(false)));
            }
        }

        private void History(RectTransform content, CampaignState state, ContractLedger ledger)
        {
            if (ledger.Archive.Length == 0) Line(content, "No concluded contracts.");
            foreach (var contract in ledger.Archive.Reverse())
            {
                Line(content, $"{contract.Offer.Focus} · {Faction(contract.Offer.Employer)} · {contract.Outcome}");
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
            preview.Show(definition.Profile.IsMech ? "BattleMech" : definition.Profile.Kind.ToString(), null, lot.Item.Variant,
                lot.Item.Name, definition.Profile.Size, definition.VisualAsset, definition.VisualPaint);
            var title = Text(modelPanel, lot.Item.Name, 17);
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.anchorMax = new Vector2(1, 1);
            title.rectTransform.offsetMin = new Vector2(8, -34);
            title.rectTransform.offsetMax = new Vector2(-98, -6);
            var returnButton = (RectTransform)HudWidgets.Button(modelPanel, "Close salvage model", "Return", () => Clear(ref modal)).transform;
            HudWidgets.Anchor(returnButton, 1, 1);
            HudWidgets.Place(returnButton, -5, 4, 86, 30);
        }

        private void Roster(RectTransform content, CampaignState state, CampaignContract contract, int forceScale)
        {
            var limit = ForceScaleDefinition.For((ForceScale)forceScale).Value;
            var issue = rules.RosterBlock(state, roster.ToArray(), forceScale, contract == null, contract, out int pv, out int capacity);
            Line(content, $"{pv}/{(contract == null ? limit.ContractPv : limit.TrackPv)} Combat PV · " +
                $"{ForceScaleDefinition.DisplayCapacity(capacity)}/{ForceScaleDefinition.DisplayCapacity(limit.CapacityHalfUnits)} capacity" +
                (issue == null ? "" : " · " + issue));
            var candidates = contract == null ? state.Units : state.Units.Where(unit => contract.Roster.Contains(unit.Id) ||
                unit.PilotId.HasValue && CampaignPersonnel.Read(state).Find(unit.PilotId.Value)?.HireContract == contract.Offer.Id);
            foreach (var unit in candidates)
            {
                Button(content, (roster.Contains(unit.Id) ? "✓ " : "＋ ") + economy.UnitName(unit.VariantId), () =>
                { if (!roster.Add(unit.Id)) { roster.Remove(unit.Id); barracksExtras.Remove(unit.Id); } Draw(); });
                if (contract != null && roster.Contains(unit.Id) && rules.IsBarracks(state, unit))
                {
                    int current = barracksExtras.GetValueOrDefault(unit.Id);
                    Button(content, $"Barracks detachments · {current + 1}", () =>
                    {
                        if (current == 2) barracksExtras.Remove(unit.Id);
                        else barracksExtras[unit.Id] = current + 1;
                        Draw();
                    });
                }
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
        private string Faction(string id) => atlas.Factions.Values.FirstOrDefault(f => f.ExistingId == id || f.MulIds.Contains(id))?.Name ?? id;

        private static string Term(ContractTerm term, int step)
        {
            int value = ContractRules.Value(term, step);
            return term switch
            {
                ContractTerm.Command => ((ContractCommand)value).ToString(),
                ContractTerm.Support => value == 0 ? "No support" : (step >= 9 ? "Battle " : "Straight ") + value + "%",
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
            Text(banner, "Review contract transaction", 20);
            var scroll = HudWidgets.Scroll(dialog, "Contract effects", out var content);
            HudWidgets.Fill(scroll);
            scroll.offsetMin = new Vector2(5, 46);
            scroll.offsetMax = new Vector2(-5, -40);
            float oldRow = row;
            row = 0;
            if (proposal.CanConfirm)
            {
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
                message = session.Confirm(proposal) ? null : "Save changed. Review the order again.";
                if (message != null) session.Reload();
                changed(session.Snapshot());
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

        private static void Adjust(RectTransform strip, string label, bool right, Action action)
        {
            var button = (RectTransform)HudWidgets.Button(strip, label, label, action).transform;
            HudWidgets.Anchor(button, right ? 1 : 0, 1);
            HudWidgets.Place(button, right ? -2 : 2, 0, 38, 30);
        }

        private void Line(RectTransform parent, string value)
        { Text(Row(parent, row, 30), value, 15); row += 32; }
        private void Button(RectTransform parent, string label, Action action)
        {
            HudWidgets.Fill((RectTransform)HudWidgets.Button(Row(parent, row, 30), label, label, action).transform);
            row += 33;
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
            HudWidgets.Fill(text.rectTransform, 6);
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
