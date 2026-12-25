using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignPersonnelView
    {
        private readonly RectTransform root, panel, listContent, detailContent;
        private readonly HudText summary;
        private readonly CampaignSession session;
        private readonly CampaignPersonnel personnel;
        private readonly CampaignEconomy economy;
        private CampaignCrewSpecialty? specialty;
        private bool recruiting;
        private readonly LocalUnitDatabase catalog;
        private readonly Action<CampaignState> committed;
        private readonly PilotEditorView editor;
        private RectTransform choices, confirmation;
        private Guid? selected;
        private float touchedWidth, touchedHeight;
        internal bool IsOpen => root != null && root.gameObject.activeSelf;

        internal CampaignPersonnelView(RectTransform parent, CampaignSession session, CampaignPersonnel personnel,
            LocalUnitDatabase catalog, Action<CampaignState> committed, CampaignEconomy economy)
        {
            (this.session, this.personnel, this.catalog, this.committed) = (session, personnel, catalog, committed);
            this.economy = economy;
            root = HudWidgets.Rect(parent, "Campaign personnel");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(.09f, .10f, .12f, .84f));
            panel = HudWidgets.Rect(root, "Personnel panel");
            panel.anchorMin = new Vector2(.16f, .10f);
            panel.anchorMax = new Vector2(.84f, .90f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            var title = Strip(panel, 0, 39);
            HudWidgets.Surface(title, HudWidgets.Title);
            Line(title, "Personnel", 20, 8, 0, 180, 39);
            var close = HudWidgets.Button(title, "Close campaign personnel", "Return", Back);
            HudWidgets.Anchor((RectTransform)close.transform, 1, 1);
            HudWidgets.Place((RectTransform)close.transform, -5, 4, 92, 31);
            var market = HudWidgets.Button(title, "Recruit personnel", "Recruit", () =>
            {
                recruiting = !recruiting;
                Draw();
            });
            HudWidgets.Anchor((RectTransform)market.transform, 1, 1);
            HudWidgets.Place((RectTransform)market.transform, -102, 4, 92, 31);
            summary = Line(panel, "", 14, 8, 42, 0, 40);
            summary.rectTransform.anchorMax = Vector2.one;
            summary.rectTransform.offsetMax = new Vector2(-8, -42);
            summary.textWrappingMode = TextWrappingModes.Normal;
            CampaignEquipmentList.CrewTabs(panel, 82, type => { specialty = type; recruiting = false; Draw(); });
            var list = HudWidgets.Scroll(panel, "Personnel roster", out listContent);
            SetScroll(list, 0, .37f, 118);
            var detail = HudWidgets.Scroll(panel, "Personnel service and actions", out detailContent);
            SetScroll(detail, .37f, 1, 118);
            editor = new PilotEditorView(root, () => CampaignCreation.RosterRules, _ => Draw());
            Draw();
        }

        internal void Tick()
        {
            if (!editor.IsOpen) return;
            if (root.rect.width != touchedWidth || root.rect.height != touchedHeight)
            {
                (touchedWidth, touchedHeight) = (root.rect.width, root.rect.height);
                editor.Layout(touchedWidth, touchedHeight, 38);
            }
            if (EditorHistoryInput.TryRead(out bool redo)) editor.StepHistory(redo);
        }

        internal void Back()
        {
            if (editor.IsOpen) { editor.Back(); return; }
            if (choices != null) { Remove(ref choices); return; }
            if (confirmation != null) { Remove(ref confirmation); return; }
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void Draw()
        {
            Reset(listContent); Reset(detailContent);
            try
            {
                var state = session.Snapshot();
                var ledger = CampaignPersonnel.Read(state);
                if (recruiting) { DrawRecruits(state); return; }
                var roster = state.Pilots.Where(pilot => !specialty.HasValue ||
                    personnel.Record(state, ledger, pilot).Specialty == specialty).OrderByDescending(pilot => pilot.Id == state.CommanderId)
                    .ThenBy(pilot => ledger.Find(pilot.Id)?.Dead == true || ledger.Find(pilot.Id)?.Departed == true)
                    .ThenBy(pilot => pilot.Name, StringComparer.OrdinalIgnoreCase).ThenBy(pilot => pilot.Id).ToArray();
                if (!roster.Any(pilot => pilot.Id == selected)) selected = roster.FirstOrDefault().Id;
                summary.text = ledger.Ended ? "Commander killed · Campaign ended" :
                    $"{state.CompanyName} · {roster.Count(p => ledger.Find(p.Id) is not { Dead: true } and not { Departed: true })} personnel";
                float y = 0;
                foreach (var pilot in roster)
                {
                    var career = ledger.Find(pilot.Id);
                    string duty = career?.Dead == true ? "Killed" : career?.Departed == true ? "Released" :
                        state.Units.Any(unit => unit.PilotId == pilot.Id) ? "Assigned" : "Reserve";
                    if (career?.Temporary == true) duty += " · Temporary";
                    var button = Row(listContent, pilot.Name + " · " + duty, () => { selected = pilot.Id; Draw(); }, ref y);
                    if (selected == pilot.Id) button.GetComponentInChildren<HudText>().color = HudWidgets.Amber;
                }
                listContent.sizeDelta = new Vector2(0, y);
                var current = roster.FirstOrDefault(pilot => pilot.Id == selected);
                if (current.Id != Guid.Empty) Details(state, ledger, current);
                else summary.text = specialty.HasValue ? "No personnel in this specialty. Choose All to view the roster." : "No personnel on the roster.";
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { summary.text = error.Message; }
        }

        private void DrawRecruits(CampaignState state)
        {
            var market = economy.Market(state);
            summary.text = $"Recruitment · {state.Treasury:N0} C-Bills";
            float y = 0;
            foreach (var entry in market.Stock.Where(item => item.Source == CampaignStockSource.Recruitment && !item.Sold))
            {
                var pilot = economy.PreviewRecruit(state, market, entry);
                long price = economy.OfferPrice(state, market, entry);
                var button = Row(listContent, $"{pilot.Name} · Skill {entry.Skill} · {price:N0}", () =>
                    Preview("Confirm recruitment", economy.Action(new(CampaignEconomyAction.Recruit, entry.Id))), ref y);
                if (price > state.Treasury) button.GetComponentInChildren<HudText>().color = HudWidgets.Damage;
            }
            if (y == 0) summary.text = "No permanent recruits available this month.";
            listContent.sizeDelta = new Vector2(0, y);
            y = 0;
            Row(detailContent, "Return to personnel", () => { recruiting = false; Draw(); }, ref y);
            detailContent.sizeDelta = new Vector2(0, y);
        }

        private void Details(CampaignState state, CampaignPersonnelLedger ledger, CampaignPilot pilot)
        {
            var data = personnel.Record(state, ledger, pilot);
            var identity = personnel.Identity(state, pilot);
            var assigned = state.Units.FirstOrDefault(unit => unit.PilotId == pilot.Id);
            float y = 0;
            var top = Strip(detailContent, 0, 104);
            var portrait = new PilotPortraitView(top);
            HudWidgets.Place(portrait.Root, 2, 2, 96, 96);
            portrait.Bind(identity.Portrait, factionBorn: identity.FactionBorn);
            TextRow(top, identity.DisplayName, 19, 108, 4, 25);
            TextRow(top, $"Skill {pilot.Skill} · {CampaignPricing.PilotEpv(pilot.Skill)} pilot EPV · " +
                $"Edge {CampaignPersonnelRules.EdgeRating(data.EdgeCredit, data.IsBattleArmor)}", 15, 108, 30, 23);
            TextRow(top, $"{data.Wounds} wound(s) · " + (pilot.Id == state.CommanderId ? "Commander" : "Personnel"), 15, 108, 55, 23);
            if (assigned.Id != Guid.Empty && personnel.Definition(assigned, pilot.Skill, out var definition))
                TextRow(top, $"{definition.DisplayName} · {CombatPointValue.Adjust(definition.Profile.Pv, pilot.Skill)} Combat PV", 14, 108, 76, 24);
            y = 106;
            Info("Crew specialization · " + (data.Specialty.HasValue ? ArmyBuilderView.Readable(data.Specialty.Value.ToString()) : "Unassigned"));
            var lookup = new ArmyDraft(catalog) { FactionId = state.AllegianceFactionId, Year = state.Month / 100 };
            Info("Birth faction · " + (lookup.OriginLabel(pilot.FactionBornId) ?? "Unknown") +
                "   /   Allegiance · " + (lookup.OriginLabel(pilot.AllegianceFactionId) ?? "Unknown"));
            if (!ledger.Ended && !data.Dead && !data.Departed)
            {
                if (!data.Temporary)
                {
                    Button("Edit campaign pilot identity", () =>
                    {
                        var slot = new ArmySlot(pilot.Id, assigned.VariantId, pilot.Name, identity);
                        (touchedWidth, touchedHeight) = (root.rect.width, root.rect.height);
                        editor.Open(lookup, slot, touchedWidth, touchedHeight, 38, edited => ApplyIdentity(pilot.Id, edited));
                    });
                    Button(assigned.Id == Guid.Empty ? "Assign equipment" : "Change equipment or reserve", () =>
                        Choose("Personnel assignment",
                            (assigned.Id == Guid.Empty ? Array.Empty<(string, string)>() : new[] { ("reserve", "Send to reserve") })
                            .Concat(state.Units.Where(unit => !unit.PilotId.HasValue && !ledger.Records.Any(row => row.Temporary && row.HireUnit == unit.Id))
                                .Select(unit => (unit.Id.ToString(), catalog.EconomyUnitName(unit.VariantId)))),
                            key => Preview("Confirm assignment", personnel.Assign(pilot.Id, key == "reserve" ? null : Guid.Parse(key)))));
                    if (!data.Specialty.HasValue)
                        Button("Choose crew specialization", () => Choose("Crew specialization", Enum.GetNames(typeof(CampaignCrewSpecialty))
                            .Select(key => (key, ArmyBuilderView.Readable(key))), key => Preview("Confirm specialization",
                                personnel.ChooseSpecialty(pilot.Id, Enum.Parse<CampaignCrewSpecialty>(key)))));
                    Heading("Training and abilities");
                    foreach (var category in Enum.GetValues(typeof(CampaignTraining)).Cast<CampaignTraining>())
                        if (data.Specialty.HasValue && personnel.NextTrainingCost(pilot, data, category) is long cost && cost > 0)
                            Button($"Train {ArmyBuilderView.Readable(category.ToString())} · {cost:N0} C-Bills", () => Preview("Confirm training", personnel.Train(pilot.Id, category)));
                    int slots = CampaignPersonnelRules.AbilitySlots(data.AbilityCredit, data.IsBattleArmor);
                    if (slots > data.EdgeAbilities.Length)
                        Button("Choose earned Edge ability", () => Choose("Edge ability", Enum.GetValues(typeof(CampaignEdgeUse))
                            .Cast<CampaignEdgeUse>().Where(use => use > CampaignEdgeUse.CriticalReroll && !data.EdgeAbilities.Contains(use))
                            .Select(use => (use.ToString(), ArmyBuilderView.Readable(use.ToString()))),
                            key => Preview("Confirm Edge ability", personnel.LearnEdge(pilot.Id, Enum.Parse<CampaignEdgeUse>(key)))));
                    if (assigned.Id != Guid.Empty || data.Spa.Length != 0)
                        Button("Special Pilot Abilities", () => Choose("Special Pilot Abilities",
                            data.Spa.Select(code => ("-" + code, "Remove · " + code)).Concat(PilotRules.SupportedAbilities
                                .Where(code => !data.Spa.Contains(code, StringComparer.OrdinalIgnoreCase) && assigned.Id != Guid.Empty &&
                                    personnel.ValidateAbilities(assigned, pilot.Skill, data.Spa.Append(code).ToArray(), pilot.Id == state.CommanderId) == null)
                                .OrderBy(code => code, StringComparer.OrdinalIgnoreCase).Select(code => ("+" + code, "Train · " + code))),
                            key => Preview("Confirm pilot ability", personnel.SetSpa(pilot.Id, key[1..], key[0] == '-'))));
                    if (pilot.Id == state.CommanderId)
                    {
                        Button("Train Special Command Ability", () => Choose("Command training", Enum.GetValues(typeof(CommandAbility))
                            .Cast<CommandAbility>().Where(command => command != CommandAbility.RegionalSpecialization && !data.Commands.Contains(command))
                            .Select(command => (command.ToString(), ArmyBuilderView.Readable(command.ToString()))),
                            key => Preview("Confirm command training", personnel.LearnCommand(pilot.Id, Enum.Parse<CommandAbility>(key)))));
                        if (data.Commands.Length != 0)
                            Button("Active command · " + (ledger.ActiveCommand?.ToString() ?? "None"), () => Choose("Active command",
                                data.Commands.Select(command => (command.ToString(), ArmyBuilderView.Readable(command.ToString()))).Prepend(("", "None")),
                                key => Preview("Confirm active command", personnel.SelectCommand(pilot.Id,
                                    key == "" ? null : Enum.Parse<CommandAbility>(key)))));
                    }
                }
                Button(data.AutoEdge ? "Automated Edge · On" : "Automated Edge · Off",
                    () => Preview("Confirm Edge preference", personnel.ToggleAutoEdge(pilot.Id)));
                Button(data.MonthlyRecovery ? "Monthly treatment · On" : "Monthly treatment · Off",
                    () => Preview("Confirm treatment plan", personnel.ChangeRecovery(pilot.Id)));
                if (data.Wounds > 0)
                {
                    var last = data.Service.LastOrDefault(entry => entry.Month == state.Month && entry.Event.StartsWith("Track · ", StringComparison.Ordinal));
                    if (last != null) Button("Treat one wound after track",
                        () => Preview("Confirm treatment", personnel.HealBetweenTracks(pilot.Id, last.Reference)));
                }
            }
            if (data.Spa.Length != 0) Info("SPA · " + string.Join(", ", data.Spa));
            if (data.EdgeAbilities.Length != 0) Info("Edge abilities · " + string.Join(", ", data.EdgeAbilities));
            Info($"Skill credit {data.SkillCredit + data.PrepCredit:N0} · Edge credit {data.EdgeCredit:N0} · Ability credit {data.AbilityCredit:N0}");
            Info($"Lifetime combat training {data.CombatEarnings:N0} C-Bills");
            Heading("Service history");
            foreach (var entry in data.Service.Reverse())
                Info($"{entry.Month / 100:0000}-{entry.Month % 100:00} · {entry.Event}");
            if (data.Service.Length == 0) Info("No dated service entries.");
            detailContent.sizeDelta = new Vector2(0, y + 4);

            void Button(string caption, Action click) => Row(detailContent, caption, click, ref y);
            void Heading(string value)
            {
                var row = Strip(detailContent, y, 28);
                HudWidgets.Surface(row, HudWidgets.Title);
                TextRow(row, value, 15, 6, 0, 28);
                y += 31;
            }
            void Info(string value)
            {
                var item = Strip(detailContent, y, 32);
                TextRow(item, value, 14, 4, 0, 30);
                var text = item.GetComponentInChildren<HudText>();
                text.textWrappingMode = TextWrappingModes.Normal;
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.offsetMin = new Vector2(4, 0);
                y += CampaignRowLayout.Fit(item, text, 32, 6) + 1;
            }
        }

        private string ApplyIdentity(Guid pilot, BattlePilot edited)
        {
            try
            {
                var proposal = session.PreviewAction(personnel.EditIdentity(pilot, edited));
                if (!proposal.CanConfirm) return string.Join("\n", proposal.Blockers);
                return Commit(proposal) ? null : "The save changed. Reopen the profile before editing.";
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { return error.Message; }
        }

        private void Choose(string title, System.Collections.Generic.IEnumerable<(string Key, string Label)> options, Action<string> apply)
        {
            Remove(ref choices);
            choices = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 36, title, options, null,
                (key, _) => { Remove(ref choices); apply(key); }, () => Remove(ref choices));
        }

        private void Preview(string title, ICampaignMonthlyRule action)
        {
            Remove(ref confirmation);
            try
            {
                var proposal = session.PreviewAction(action);
                confirmation = HudWidgets.Rect(root, "Personnel confirmation");
                HudWidgets.Fill(confirmation);
                HudWidgets.Surface(confirmation, new Color(0, 0, 0, .65f));
                var card = HudWidgets.Rect(confirmation, title);
                HudWidgets.Anchor(card, .5f, .5f);
                float w = Mathf.Min(490, root.rect.width - 22);
                HudWidgets.Place(card, 0, 0, w, 234);
                HudWidgets.Surface(card, HudWidgets.Graphite);
                var header = Strip(card, 0, 38);
                HudWidgets.Surface(header, HudWidgets.Title);
                TextRow(header, title, 19, 6, 0, 38);
                string text = proposal.CanConfirm ? string.Join("\n", proposal.Events.Select(entry =>
                    entry.Label + (entry.Amount != 0 ? $" · {entry.Amount:N0} C-Bills" : ""))) : string.Join("\n", proposal.Blockers);
                var value = Line(card, text, 16, 9, 43, w - 18, 122);
                value.textWrappingMode = TextWrappingModes.Normal;
                var yes = HudWidgets.Button(card, "Confirm personnel transaction", "Confirm", () =>
                {
                    try { if (!Commit(proposal)) summary.text = "The save changed. Review a new transaction."; }
                    catch (Exception error) when (ArmyLibrary.FileError(error)) { summary.text = error.Message; }
                    Remove(ref confirmation);
                }, HudWidgets.Amber);
                yes.interactable = proposal.CanConfirm;
                HudWidgets.Place((RectTransform)yes.transform, w - 117, 185, 111, 33);
                var cancel = HudWidgets.Button(card, "Cancel personnel transaction", "Cancel", () => Remove(ref confirmation));
                HudWidgets.Place((RectTransform)cancel.transform, w - 233, 185, 111, 33);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException) { summary.text = error.Message; }
        }

        private bool Commit(CampaignTransition proposal)
        {
            bool accepted = session.Confirm(proposal);
            if (!accepted) session.Reload();
            committed(session.Snapshot());
            Draw();
            return accepted;
        }

        private static void Remove(ref RectTransform item)
        {
            if (item == null) return;
            item.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(item.gameObject);
            item = null;
        }

        private static void Reset(RectTransform content)
        {
            content.GetComponent<CampaignRowLayout>()?.Clear();
            foreach (Transform child in content) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
        }

        private static void SetScroll(RectTransform rect, float left, float right, float top)
        {
            rect.anchorMin = new Vector2(left, 0);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(6, 6);
            rect.offsetMax = new Vector2(-6, -top);
        }

        private static RectTransform Strip(RectTransform parent, float y, float h)
        {
            var rect = HudWidgets.Rect(parent, "Personnel row");
            rect.anchorMax = Vector2.one;
            HudWidgets.Place(rect, 0, y, 0, h);
            return rect;
        }

        private static Button Row(RectTransform parent, string caption, Action click, ref float y)
        {
            var row = Strip(parent, y, 31);
            var button = HudWidgets.Button(row, caption, caption, click);
            HudWidgets.Fill((RectTransform)button.transform, 1);
            var text = button.GetComponentInChildren<HudText>();
            text.richText = false;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.overflowMode = TextOverflowModes.Ellipsis;
            y += 33;
            return button;
        }

        private static HudText Line(RectTransform parent, string label, int font, float x, float y, float w, float h)
        {
            var text = HudWidgets.Label(parent, label, label, font);
            text.richText = false;
            HudWidgets.Place(text.rectTransform, x, y, w, h);
            return text;
        }

        private static void TextRow(RectTransform parent, string label, int font, float x, float y, float h)
        {
            var text = Line(parent, label, font, x, y, 0, h);
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMax = new Vector2(-4, -y);
            text.overflowMode = TextOverflowModes.Ellipsis;
        }
    }
}
