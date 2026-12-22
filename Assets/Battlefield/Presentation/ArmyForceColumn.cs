using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyForceColumn
    {
        private const float Pad = 5;
        private readonly RectTransform header, budgetBar, messages, messageContent;
        private readonly Image fill, dropTint;
        private readonly TMP_InputField name;
        private readonly Button shuffle, dice, save, load, status, faction, options;
        private readonly RawImage statusMark;
        private readonly ArmyUiIcon warningMark;
        private readonly Texture check, error;
        private readonly HudText pv, tally, details;
        private readonly string side;
        private readonly bool campaign;
        private float width, height, bar;
        private bool showMessages;

        internal RectTransform Root { get; }
        internal ArmyCardGrid Roster { get; }

        internal ArmyForceColumn(RectTransform parent, ArmyBuilderView builder, Team team, LocalUnitDatabase catalog, ArmyDragSurface drag)
        {
            campaign = builder.IsCampaignRoster;
            side = ArmyBuilderView.SideName(team);
            Color teamColor = team == Team.Allied ? new Color32(0x30, 0x5B, 0x91, 255) : new Color32(0x80, 0x2E, 0x35, 255);
            Root = HudWidgets.Rect(parent, side + " column");
            HudWidgets.Surface(Root, HudWidgets.Graphite);
            header = HudWidgets.Rect(Root, side + " force header");
            HudWidgets.Surface(header, teamColor);
            name = HudWidgets.Input(header, side + " force name", side);
            name.characterLimit = 60;
            name.onEndEdit.AddListener(value => builder.Rename(team, value));
            HudIcons.Hint(name.targetGraphic, "Edit force name", builder.ShowHint);
            shuffle = ArmyUiIcon.Button(Root, side + " random force", ArmyGlyph.Shuffle, () => builder.OpenRandomForce(team));
            HudIcons.Hint(shuffle.targetGraphic, "Configure and preview a random force", builder.ShowHint);
            dice = HudWidgets.Button(Root, side + " quick random force", "", () => builder.QuickRandomForce(team), label: false);
            HudIconGraphic.Create((RectTransform)dice.transform, HudIcon.Initiative, 16).raycastTarget = false;
            HudIcons.Hint(dice.targetGraphic, "Generate and replace this force. Undo restores the previous roster.", builder.ShowHint);
            pv = HudWidgets.Label(header, side + " PV", "", 14, Color.white);
            pv.alignment = TextAlignmentOptions.Midline;
            budgetBar = HudWidgets.Rect(header, "PV progress");
            HudWidgets.Surface(budgetBar, HudWidgets.Background);
            fill = HudWidgets.Surface(HudWidgets.Rect(budgetBar, "PV fill"), HudWidgets.Amber);
            HudWidgets.Fill(fill.rectTransform);
            fill.raycastTarget = false;
            save = HudWidgets.Button(header, side + " Save", "Save", () => builder.SaveForce(team), HudWidgets.Amber);
            load = HudWidgets.Button(header, side + " Load", "Load", () => builder.LoadForce(team));
            status = HudWidgets.Button(header, side + " Validation", "", ToggleMessages, label: false);
            statusMark = HudWidgets.Lucide(status.transform, "check");
            statusMark.rectTransform.sizeDelta = Vector2.one * 15;
            check = statusMark.texture;
            error = Resources.Load<Texture2D>("Lucide/x");
            warningMark = ArmyUiIcon.Add(status.transform, ArmyGlyph.Warning, HudWidgets.Amber);
            HudIcons.Hint(status.targetGraphic, "Toggle validation messages", builder.ShowHint);

            tally = HudWidgets.Label(Root, side + " tally", "", 13, HudWidgets.Ink);
            faction = HudWidgets.Button(Root, side + " faction", "Choose faction", () => builder.PickFaction(team));
            options = HudWidgets.Button(Root, side + " force options", "Force options", () => builder.PickForceOptions(team));
            options.GetComponentInChildren<HudText>().fontSize = 13;
            var factionText = faction.GetComponentInChildren<HudText>();
            factionText.fontSize = 13;
            factionText.textWrappingMode = TextWrappingModes.NoWrap;
            factionText.overflowMode = TextOverflowModes.Ellipsis;
            Roster = new ArmyCardGrid(Root, catalog, slot => builder.Select(team, slot), slot => builder.EditPilot(team, slot),
                builder.ShowHint, builder.ShowHint, drag, (slot, data) => builder.BeginRosterDrag(team, slot, data),
                group => builder.EditGroup(team, group), (group, data) => builder.BeginGroupDrag(team, group, data),
                slot => builder.EditUnitModel(slot), slot => builder.PaintUnit(slot, team), team);

            var scroll = BrowserList.CreateScroll(Root, side + " validation messages", out messageContent);
            messages = (RectTransform)scroll.transform;
            details = HudWidgets.Label(messageContent, side + " validation text", "", 14);
            details.richText = false;
            details.alignment = TextAlignmentOptions.TopLeft;
            details.textWrappingMode = TextWrappingModes.Normal;
            details.rectTransform.anchorMax = Vector2.one;
            messages.gameObject.SetActive(false);
            var drop = HudWidgets.Rect(Root, side + " drop highlight");
            HudWidgets.Fill(drop);
            dropTint = HudWidgets.Surface(drop, Color.clear);
            dropTint.raycastTarget = false;
            if (campaign)
            {
                name.readOnly = true;
                save.gameObject.SetActive(false);
                load.gameObject.SetActive(false);
                faction.gameObject.SetActive(false);
                options.gameObject.SetActive(false);
                HudIcons.Hint(name.targetGraphic, "Company name from campaign setup", builder.ShowHint);
            }
        }

        internal void Layout(float x, float y, float w, float h, float touch)
        {
            (width, height, bar) = (w, h, Mathf.Clamp(touch, 32, 42));
            HudWidgets.Place(Root, x, y, w, h);
            HudWidgets.Place(header, 0, 0, w, bar + 8);
            float scale = Mathf.Min(1, w / 445);
            float icon = 31 * scale, button = 49 * scale, budget = Mathf.Clamp(w * .24f, 76, 170);
            float right = w - Pad;
            PlaceFromRight(status, icon);
            if (!campaign)
            {
                PlaceFromRight(load, button);
                PlaceFromRight(save, button);
            }
            right -= budget;
            HudWidgets.Place(pv.rectTransform, right - 2, 1, budget, bar - 3);
            HudWidgets.Place(budgetBar, right, bar - 2, budget - 5, 4);
            HudWidgets.Place((RectTransform)name.transform, Pad, 4, Mathf.Max(35, right - 2 * Pad), bar);

            float optionsWidth = Mathf.Min(100, w * .26f);
            float factionWidth = w * .34f;
            float factionX = w - optionsWidth - factionWidth - 2 * Pad;
            PlaceGenerationButtons();
            Put(faction, factionX, bar + 11, factionWidth, 29);
            Put(options, w - optionsWidth - Pad, bar + 11, optionsWidth, 29);
            LayoutRoster();

            void PlaceFromRight(Button control, float cell)
            {
                right -= cell;
                Put(control, right, 4, cell, bar);
                right -= Pad;
            }
        }

        private void PlaceGenerationButtons()
        {
            if (width <= 0) return;
            float icon = 31 * Mathf.Min(1, width / 445);
            float right = campaign ? width - Pad : width - Mathf.Min(100, width * .26f) - width * .34f - 3 * Pad;
            float tallyWidth = Mathf.Clamp(Mathf.Ceil(tally.GetPreferredValues().x) + Pad, 0,
                Mathf.Max(0, right - 2 * icon - 2 * Pad - 2));
            float x = Pad + 2 + tallyWidth;
            HudWidgets.Place(tally.rectTransform, Pad + 2, bar + 11, Mathf.Max(0, tallyWidth), 29);
            Put(shuffle, x, bar + 11, icon, 29);
            Put(dice, x + icon + Pad, bar + 11, icon, 29);
        }

        internal void Bind(ArmyDraft draft, ArmySlot selected, bool pilots, bool reset, string forceName, string factionLabel,
            bool catalogAvailable, IReadOnlyList<string> blockers, IReadOnlyList<string> notices)
        {
            if (!name.isFocused) name.SetTextWithoutNotify(forceName);
            int count = draft.Slots.Count;
            string capacityLimit = draft.CapacityLimit is int capHalf ? ForceScaleDefinition.DisplayCapacity(capHalf) : "∞";
            tally.text = $"{count} units · Cap {ForceScaleDefinition.DisplayCapacity(draft.UsedCapacity)}/{capacityLimit}" + (campaign ? "" : $" · {draft.SupportBudget - draft.SpentBsp:0.#} BSP");
            PlaceGenerationButtons();
            faction.GetComponentInChildren<HudText>().text = factionLabel;
            faction.interactable = catalogAvailable;
            shuffle.interactable = dice.interactable = catalogAvailable;
            long cost = draft.TotalPv;
            int? max = draft.Budget;
            pv.text = $"{cost}{(draft.HasUnpricedUnits ? "+?" : "")}/{max?.ToString() ?? "∞"} PV";
            float fraction = max is int cap ? cap > 0 ? Mathf.Clamp01((float)cost / cap) : cost > 0 ? 1 : 0 : 0;
            fill.rectTransform.anchorMax = new Vector2(fraction, 1);
            fill.rectTransform.offsetMax = Vector2.zero;
            fill.color = max is int limit && cost > limit && !draft.PvLimitWaived ? HudWidgets.Damage : HudWidgets.Amber;
            bool invalid = blockers.Count > 0, warn = !invalid && notices.Count > 0;
            bool hasMessages = invalid || warn;
            statusMark.enabled = !warn;
            statusMark.texture = invalid ? error : check;
            statusMark.color = invalid ? HudWidgets.Damage : new Color32(0x92, 0xD2, 0xA4, 255);
            warningMark.enabled = warn;
            details.color = invalid ? HudWidgets.Damage : HudWidgets.Amber;
            details.text = hasMessages ? string.Join("\n", blockers) + (invalid && notices.Count > 0 ? "\n" : "") +
                string.Join("\n", notices) : "Ready to deploy.";
            status.GetComponent<HudHint>().Explanation = invalid ? "Deployment blocked · show messages" :
                warn ? "Warnings · show messages" : "Ready to deploy";
            if (reset) showMessages = false;
            LayoutRoster();
            Roster.Bind(draft, selected, pilots, reset);
        }

        internal void ShowDrop(bool? eligible, int? insertion)
        {
            dropTint.color = eligible is bool valid ? new Color(valid ? .36f : .76f, valid ? .70f : .22f, .43f, .13f) : Color.clear;
            Roster.ShowInsertion(insertion);
        }

        private void ToggleMessages()
        {
            showMessages = !showMessages;
            LayoutRoster();
        }

        private void LayoutRoster()
        {
            if (width <= 0) return;
            float top = bar + 45;
            float readingWidth = width - 2 * Pad - 15;
            float messageHeight = Mathf.Ceil(details.GetPreferredValues(details.text, readingWidth, 0).y) + 5;
            float footer = showMessages ? Mathf.Clamp(messageHeight + 8, 32, 109) : 0;
            messages.gameObject.SetActive(showMessages);
            if (showMessages)
            {
                HudWidgets.Place(messages, Pad, height - footer, width - Pad, footer);
                details.rectTransform.sizeDelta = new Vector2(-3, messageHeight);
                messageContent.sizeDelta = new Vector2(0, messageHeight);
            }
            Roster.Layout(Pad, top, width - 2 * Pad, Mathf.Max(55, height - top - footer - Pad));
        }

        private static void Put(Button button, float x, float y, float width, float height) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, width, height);
    }
}
