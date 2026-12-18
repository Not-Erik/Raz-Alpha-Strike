using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyBuilderView
    {
        private enum Page { Force, Unit, Support }

        private readonly LocalUnitDatabase catalog;
        private readonly Func<ArmySetupRules> rules;
        private readonly Func<ArmyBattleSetup, bool> start;
        private readonly Action back;
        private readonly ArmyDraft[] drafts;
        private readonly ArmySlot[] selection = new ArmySlot[2];
        private readonly RectTransform parent, root, header, rosterPanel, settingsPanel, settingsContent, reviewPanel, reviewContent;
        private readonly ScrollRect settingsScroll, reviewScroll;
        private readonly BrowserList roster;
        private readonly HudText title, totals, warnings, unitInfo, supportInfo, commandInfo, allowanceInfo;
        private readonly Button close, launch, allied, enemy, add, replace, duplicate, remove, up, down;
        private readonly Button forceTab, unitTab, supportTab, mode, faction, organization, command, officer, spa, skillUp, skillDown;
        private readonly Button supportAllowance, reserveSupport, refundSupport;
        private readonly TMP_InputField year, budget;
        private readonly List<(RectTransform Rect, Page Page, int Lines)> settingRows = new();
        private UnitBrowser picker;
        private RectTransform popup;
        private Team active;
        private Page page;
        private string feedback;
        private bool invalidYear, invalidBudget;
        private float width, height, touch;

        private ArmyDraft Draft => drafts[(int)active];
        private ArmySlot Selected { get => selection[(int)active]; set => selection[(int)active] = value; }
        internal bool IsOpen => root.gameObject.activeSelf || picker?.IsOpen == true;

        internal ArmyBuilderView(RectTransform parent, LocalUnitDatabase catalog, Func<ArmySetupRules> rules,
            Func<ArmyBattleSetup, bool> start, Action back)
        {
            this.parent = parent;
            this.catalog = catalog;
            this.rules = rules;
            this.start = start;
            this.back = back;
            drafts = new[] { new ArmyDraft(catalog), new ArmyDraft(catalog) };
            root = Panel(parent, "Army Builder view", HudWidgets.Background);
            HudWidgets.Fill(root);
            header = Panel(root, "Army Builder title bar", HudWidgets.Title);
            title = HudWidgets.Label(header, "Title", "Army Builder", 23);
            close = HudWidgets.Button(header, "Close Army Builder", "Back", Close);
            launch = HudWidgets.Button(header, "Start army battle", "Start battle", Launch, HudWidgets.Amber);
            allied = HudWidgets.Button(root, "Edit Allied army", "Allied", () => SwitchSide(Team.Allied));
            enemy = HudWidgets.Button(root, "Edit Enemy army", "Enemy", () => SwitchSide(Team.Enemy));
            totals = HudWidgets.Label(root, "Army totals", "", 18);

            rosterPanel = Panel(root, "Army roster panel", HudWidgets.Graphite);
            roster = new BrowserList(rosterPanel, "Army roster", DescribeRow, Select);
            add = HudWidgets.Button(rosterPanel, "Add unit", "Add unit", () => OpenPicker(false), HudWidgets.Amber);
            replace = HudWidgets.Button(rosterPanel, "Replace unit", "Replace", () => OpenPicker(true));
            duplicate = HudWidgets.Button(rosterPanel, "Duplicate unit", "Duplicate", Duplicate);
            remove = HudWidgets.Button(rosterPanel, "Remove unit", "Remove", Remove);
            up = HudWidgets.Button(rosterPanel, "Move unit earlier", "Up", () => Move(-1));
            down = HudWidgets.Button(rosterPanel, "Move unit later", "Down", () => Move(1));

            settingsPanel = Panel(root, "Army settings", HudWidgets.Graphite);
            forceTab = HudWidgets.Button(settingsPanel, "Force settings tab", "Force", () => SwitchPage(Page.Force));
            unitTab = HudWidgets.Button(settingsPanel, "Unit settings tab", "Unit", () => SwitchPage(Page.Unit));
            supportTab = HudWidgets.Button(settingsPanel, "Support settings tab", "Support", () => SwitchPage(Page.Support));
            settingsScroll = BrowserList.CreateScroll(settingsPanel, "Army settings scroll", out settingsContent);

            year = Field(Page.Force, "Battle year", ReadYear);
            budget = Field(Page.Force, "PV budget", ReadBudget);
            mode = Setting(Page.Force, "Selection mode", "Historical", () =>
            {
                foreach (var draft in drafts) draft.Historical = !draft.Historical;
                Changed();
            });
            faction = Setting(Page.Force, "Army faction", "Choose faction", PickFaction);
            organization = Setting(Page.Force, "Organization", "Organization", PickOrganization);
            command = Setting(Page.Force, "Select command abilities", "Command abilities", PickCommand);
            commandInfo = Paragraph(Page.Force, "Command allowance", 3);

            unitInfo = Paragraph(Page.Unit, "Selected unit totals", 3);
            skillDown = Setting(Page.Unit, "Improve unit skill", "Improve Skill (−1)", () => EditSkill(-1));
            skillUp = Setting(Page.Unit, "Reduce unit skill", "Reduce Skill (+1)", () => EditSkill(1));
            spa = Setting(Page.Unit, "Select pilot abilities", "Pilot abilities", PickSpa);
            officer = Setting(Page.Unit, "Change officer assignment", "Officer", () =>
            {
                Draft.CycleOfficer(Selected);
                Changed();
            });

            supportAllowance = Setting(Page.Support, "BSP allowance", "BSP allowance", PickSupportBudget);
            allowanceInfo = Paragraph(Page.Support, "BSP totals", 1);
            reserveSupport = Setting(Page.Support, "Reserve support", "Reserve support", () => PickSupport(true));
            refundSupport = Setting(Page.Support, "Refund support", "Refund support", () => PickSupport(false));
            supportInfo = Paragraph(Page.Support, "Reserved support list", 8);

            reviewPanel = Panel(root, "Army validation", HudWidgets.Graphite);
            reviewScroll = BrowserList.CreateScroll(reviewPanel, "Validation scroll", out reviewContent);
            warnings = HudWidgets.Label(reviewContent, "Army warnings", "", 15);
            warnings.alignment = TextAlignmentOptions.TopLeft;
            warnings.textWrappingMode = TextWrappingModes.Normal;
            warnings.rectTransform.anchorMax = new Vector2(1, 1);
            root.gameObject.SetActive(false);
        }

        internal void Open(float w, float h, float t)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Layout(w, h, t);
            SyncFields();
            Refresh(false);
        }

        internal void Layout(float w, float h, float t)
        {
            width = w;
            height = h;
            touch = Mathf.Max(42, t);
            if (picker?.IsOpen == true) picker.Layout(w, h, t);
            if (popup != null) ClosePopup();
            const float gutter = 14;
            float full = width - gutter * 2, head = touch + 10, contentTop = gutter + head + touch + 15;
            float reviewHeight = Mathf.Min(108, height * .17f);
            float body = Mathf.Max(110, height - contentTop - reviewHeight - gutter - 8);
            HudWidgets.Place(header, gutter, gutter, full, head);
            HudWidgets.Place(title.rectTransform, 12, 0, full - 250, head);
            Put(close, full - 92, 5, 84);
            Put(launch, full - 225, 5, 125);
            float tabsY = gutter + head + 6;
            Put(allied, gutter, tabsY, 112);
            Put(enemy, gutter + 120, tabsY, 112);
            HudWidgets.Place(totals.rectTransform, gutter + 246, tabsY, full - 246, touch);

            float left = full * .57f, right = full - left - 8;
            HudWidgets.Place(rosterPanel, gutter, contentTop, left, body);
            float action = (left - 30) / 6;
            var buttons = new[] { add, replace, duplicate, remove, up, down };
            for (int i = 0; i < buttons.Length; i++) Put(buttons[i], 7 + i * (action + 3), 7, action);
            HudWidgets.Place(roster.Root, 7, touch + 15, left - 14, body - touch - 22);
            roster.Refresh();

            HudWidgets.Place(settingsPanel, gutter + left + 8, contentTop, right, body);
            float tabWidth = (right - 22) / 3;
            Put(forceTab, 7, 7, tabWidth);
            Put(unitTab, 7 + tabWidth + 4, 7, tabWidth);
            Put(supportTab, 7 + (tabWidth + 4) * 2, 7, tabWidth);
            HudWidgets.Place((RectTransform)settingsScroll.transform, 7, touch + 15, right - 14, body - touch - 22);
            LayoutSettings();

            HudWidgets.Place(reviewPanel, gutter, contentTop + body + 8, full, reviewHeight);
            HudWidgets.Fill((RectTransform)reviewScroll.transform, 8);
            LayoutWarnings();
        }

        internal void Tick(bool escape)
        {
            if (picker?.IsOpen == true)
            {
                picker.Tick();
                if (escape && !picker.DismissPopup()) ReturnFromPicker();
            }
            else if (escape)
            {
                if (popup != null) ClosePopup();
                else Close();
            }
        }

        private void Close()
        {
            ClosePopup();
            SetNoFocus();
            root.gameObject.SetActive(false);
            back();
        }

        private void SwitchSide(Team side)
        {
            active = side;
            feedback = null;
            page = Page.Force;
            SyncFields();
            Refresh(true);
        }

        private void SwitchPage(Page value)
        {
            page = value;
            feedback = null;
            settingsContent.anchoredPosition = Vector2.zero;
            Refresh(false);
        }

        private void SyncFields()
        {
            year.SetTextWithoutNotify(Draft.Year.ToString(CultureInfo.InvariantCulture));
            budget.SetTextWithoutNotify(Draft.Budget?.ToString(CultureInfo.InvariantCulture) ?? "");
            invalidYear = invalidBudget = false;
        }

        private void ReadYear(string input)
        {
            invalidYear = !TryNumber(input, out int parsed) || parsed <= 0;
            if (!invalidYear) foreach (var draft in drafts) draft.Year = parsed;
            Changed();
        }

        private void ReadBudget(string input)
        {
            bool empty = string.IsNullOrWhiteSpace(input);
            invalidBudget = !TryNumber(input, out int parsed) && !empty;
            if (!invalidBudget) Draft.Budget = empty ? null : parsed;
            Changed();
        }

        private static bool TryNumber(string text, out int number) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number);

        private void OpenPicker(bool replacing)
        {
            var source = Draft;
            var target = Selected;
            if (catalog == null || replacing && target == null) return;
            if (source.Historical && (invalidYear || !catalog.HasNativeFaction(source.FactionId) ||
                catalog.EraForYear(source.Year) == null))
            {
                Changed("Choose a valid battle year and faction before browsing.");
                return;
            }
            var scope = source.Historical ?
                source.Year + " · " + FactionName(source) : "Unrestricted sandbox";
            root.gameObject.SetActive(false);
            picker ??= new UnitBrowser(parent, catalog, ReturnFromPicker);
            picker.ConfigurePicker((replacing ? "Replace unit" : "Add unit") + " · " + scope,
                source.Historical ? source.Year : null, source.Historical ? source.FactionId : null,
                unit => !replacing && source.Slots.Count >= ArmyDraft.MaxUnits ?
                    "Deployment capacity reached." : source.SelectionBlock(unit.Id),
                unit =>
                {
                    string error;
                    if (replacing) error = source.TryReplace(target, unit.Id);
                    else
                    {
                        error = source.TryAdd(unit.Id, out var added);
                        if (error == null) Selected = added;
                    }
                    ReturnFromPicker();
                    Changed(error);
                });
            picker.Open(width, height, touch);
        }

        private void ReturnFromPicker()
        {
            picker.Close();
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Refresh(false);
        }

        private void Select(int index)
        {
            if ((uint)index >= Draft.Slots.Count) return;
            Selected = Draft.Slots[index];
            page = Page.Unit;
            settingsContent.anchoredPosition = Vector2.zero;
            Changed();
        }

        private void Duplicate()
        {
            string error = Draft.TryDuplicate(Selected, out var added);
            if (error == null) Selected = added;
            Changed(error);
        }

        private void Remove()
        {
            Draft.Remove(Selected);
            Selected = null;
            Changed();
        }

        private void Move(int direction)
        {
            Draft.Move(Selected, direction);
            Changed();
        }

        private void EditSkill(int change)
        {
            if (Selected != null) Changed(Draft.TrySetSkill(Selected, Selected.Skill + change));
        }

        private void PickFaction()
        {
            if (catalog == null) return;
            Pick("Native MUL faction", catalog.BrowserFactions.Prepend(((string)null, "None")), Draft.FactionId,
                key => { Draft.FactionId = key; Changed(); });
        }

        private void PickOrganization() =>
            Pick("Roster organization", Enum.GetValues(typeof(ArmyOrganization)).Cast<ArmyOrganization>()
                .Select(value => (value.ToString(), OrganizationName(value))), Draft.Organization.ToString(),
                key => { Draft.Organization = Enum.Parse<ArmyOrganization>(key); Changed(); });

        private void PickCommand() =>
            Pick("Special Command Abilities", Enum.GetValues(typeof(CommandAbility)).Cast<CommandAbility>()
                .Where(value => value != CommandAbility.RegionalSpecialization)
                .Select(value => (value.ToString(), (Draft.Commands.Contains(value) ? "Remove · " : "Add · ") + Readable(value.ToString()))),
                null, key => { Draft.ToggleCommand(Enum.Parse<CommandAbility>(key)); Changed(); });

        private void PickSpa() =>
            Pick("Special Pilot Abilities", PilotRules.SupportedAbilities.OrderBy(value => value)
                .Select(name => (name, (Selected.Training.Any(ability => ability.Code == name) ? "Remove · " : "Add · ") +
                    PilotRules.Tag(name).Code + " · " + PilotRules.Tag(name).Explanation.Split('.')[0])),
                null, key => Changed(Draft.ToggleSpa(Selected, key)));

        private void PickSupportBudget()
        {
            var options = new[] { ("0", "None"), ("5", "Extraction raid · 5"), ("12", "Objective raid · 12"),
                ("20", "Diversionary raid · 20"), ("35", "Planetary assault · 35") };
            Pick("BSP allowance", options, Draft.SupportBudget.ToString(CultureInfo.InvariantCulture),
                key => { Draft.SupportBudget = int.Parse(key, CultureInfo.InvariantCulture); Changed(); });
        }

        private void PickSupport(bool increase) =>
            Pick(increase ? "Reserve support" : "Refund support",
                Enumerable.Range(0, SupportRules.Count).Where(i => increase || Draft.Support[i] > 0)
                    .Select(i =>
                    {
                        var item = SupportRules.Profile((BattlefieldSupport)i);
                        return (i.ToString(CultureInfo.InvariantCulture), $"{item.Name} · {item.Cost:0.#} BSP");
                    }), null, key =>
                {
                    bool changed = Draft.ChangeSupport((BattlefieldSupport)int.Parse(key, CultureInfo.InvariantCulture), increase, rules());
                    Changed(changed ? null : "Insufficient BSP or support type disabled.");
                });

        private void Pick(string heading, IEnumerable<(string Key, string Label)> choices, string current, Action<string> choose)
        {
            ClosePopup();
            popup = HudChoicePopup.Open(root, width, height, touch, heading, choices, current,
                (key, _) => { ClosePopup(); choose(key); }, ClosePopup);
        }

        private void ClosePopup()
        {
            if (popup == null) return;
            popup.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(popup.gameObject);
            popup = null;
        }

        private void Launch()
        {
            if (invalidBudget || invalidYear && Draft.Historical ||
                drafts.Any(draft => draft.Blocks(rules()).Any()))
            {
                Changed("Resolve the force validation issues before starting.");
                return;
            }
            if (!start(new ArmyBattleSetup(drafts[0], drafts[1])))
            {
                Changed("Wait for the current battle animation to finish.");
                return;
            }
            SetNoFocus();
            root.gameObject.SetActive(false);
        }

        private void Changed(string message = null)
        {
            feedback = message;
            Refresh(false);
        }

        private void Refresh(bool resetRoster)
        {
            var config = rules();
            long pv = Draft.TotalPv;
            string budgetStatus = Draft.Budget is int cap ? $" / {cap} PV · {cap - pv} remaining" : " PV · unlimited";
            int count = Draft.Slots.Count;
            string unitLabel = count == 1 ? "unit" : "units";
            totals.text = $"{count} {unitLabel} · {pv}{budgetStatus} · {Draft.SupportBudget - Draft.SpentBsp:0.#} BSP remaining";
            Accent(allied, active == Team.Allied);
            Accent(enemy, active == Team.Enemy);
            Accent(forceTab, page == Page.Force);
            Accent(unitTab, page == Page.Unit);
            Accent(supportTab, page == Page.Support);
            Caption(mode, Draft.Historical ? "Selection · historical" : "Selection · unrestricted sandbox");
            Caption(faction, "Faction · " + FactionName(Draft));
            Caption(organization, "Organization · " + OrganizationName(Draft.Organization));
            Caption(supportAllowance, $"BSP allowance · {Draft.SupportBudget}");
            faction.interactable = catalog != null;
            command.interactable = config.Commands || Draft.Commands.Count != 0;
            commandInfo.text = "SCA slots " + Draft.Commands.Count + " / " + Draft.CommandLimit +
                $" · key officers {Draft.Slots.Count(slot => slot.Officer != ArmyOfficer.None)} / {BattleTurn.OfficerSlots(Draft.Slots.Count)}" +
                (Draft.Commands.Count == 0 ? "" : "\n" + string.Join(", ", Draft.Commands.Select(value => Readable(value.ToString()))));

            var chosen = Selected;
            string training = chosen == null ? "" : string.Join(", ", chosen.Training.Select(ability => ability.Code));
            unitInfo.text = chosen == null ? "Select a roster entry." :
                $"{LocalUnitDatabase.Safe(chosen.Definition.DisplayName)}\nBase {chosen.Definition.Profile.Pv} · Skill {chosen.Skill} · Combat PV {chosen.Pv}" +
                $"\nSPA {chosen.Definition.Profile.PilotTraining.Cost} / {PilotRules.TrainingLimits(chosen.Skill).Points} points" +
                (training.Length == 0 ? "" : " · " + LocalUnitDatabase.Safe(training));
            Caption(officer, "Officer · " + (chosen?.Officer.ToString() ?? "—"));
            add.interactable = catalog != null && Draft.Slots.Count < ArmyDraft.MaxUnits;
            replace.interactable = chosen != null;
            duplicate.interactable = chosen != null && Draft.Slots.Count < ArmyDraft.MaxUnits;
            remove.interactable = chosen != null;
            up.interactable = chosen != null && chosen != Draft.Slots[0];
            down.interactable = chosen != null && chosen != Draft.Slots[^1];
            skillDown.interactable = chosen?.Skill > 0;
            skillUp.interactable = chosen?.Skill < 7;
            spa.interactable = chosen != null && (config.Pilots || chosen.Training.Count > 0);
            officer.interactable = chosen != null;
            supportAllowance.interactable = config.Support || Draft.SupportBudget != 0;
            reserveSupport.interactable = config.Support && Draft.SpentBsp < Draft.SupportBudget;
            refundSupport.interactable = Draft.SpentBsp > 0;
            allowanceInfo.text = $"{Draft.SpentBsp:0.#} spent · {Draft.SupportBudget - Draft.SpentBsp:0.#} BSP available";
            supportInfo.text = string.Join("\n", Enumerable.Range(0, SupportRules.Count).Where(i => Draft.Support[i] > 0)
                .Select(i => $"{Draft.Support[i]} × {SupportRules.Profile((BattlefieldSupport)i).Name}"));
            if (supportInfo.text.Length == 0) supportInfo.text = "No support reserved.";

            var issues = drafts.SelectMany((draft, i) => draft.Blocks(config).Select(issue => (i == 0 ? "Allied" : "Enemy") + " · " + issue)).ToList();
            if (invalidBudget) issues.Insert(0, "Enter a nonnegative whole-number PV limit or leave it empty.");
            if (invalidYear && Draft.Historical) issues.Insert(0, "Enter a valid battle year.");
            launch.interactable = issues.Count == 0;
            if (catalog == null) issues.Insert(0, "Local schema v3 catalog unavailable. Launch with -unit-catalog.");
            if (Draft.Advisor() is string advice) issues.Add(advice);
            if (feedback != null) issues.Insert(0, feedback);
            warnings.text = issues.Count == 0 ? "Both forces are ready." : string.Join("\n", issues.Select(LocalUnitDatabase.Safe));
            warnings.color = launch.interactable ? HudWidgets.Ink : HudWidgets.Damage;
            roster.SetCount(Draft.Slots.Count, resetRoster);
            LayoutSettings();
            LayoutWarnings();
        }

        private (string Text, Color Ink, bool Selected) DescribeRow(int index)
        {
            var slot = Draft.Slots[index];
            string group = Draft.GroupLabel(index);
            string officerLabel = slot.Officer == ArmyOfficer.None ? "" : " · " + slot.Officer;
            bool legal = Draft.SelectionBlock(slot.Definition.Id) == null;
            return ($"{(group == null ? "" : group + " · ")}{slot.Definition.DisplayName} · Skill {slot.Skill} · {slot.Pv} PV{officerLabel}{(legal ? "" : " · Locked")}",
                legal ? HudWidgets.Ink : HudWidgets.Damage, slot == Selected);
        }

        private void LayoutSettings()
        {
            float y = 0;
            foreach (var row in settingRows)
            {
                bool visible = row.Page == page;
                row.Rect.gameObject.SetActive(visible);
                if (!visible) continue;
                float itemHeight = row.Lines == 0 ? touch : row.Lines * 23 + 8;
                row.Rect.anchoredPosition = new Vector2(0, -y);
                row.Rect.sizeDelta = new Vector2(0, itemHeight);
                y += itemHeight + 5;
            }
            settingsContent.sizeDelta = new Vector2(0, y);
        }

        private void LayoutWarnings()
        {
            float readingWidth = Mathf.Max(30, reviewScroll.viewport.rect.width - 8);
            float h = Mathf.Ceil(warnings.GetPreferredValues(warnings.text, readingWidth, 0).y) + 4;
            warnings.rectTransform.sizeDelta = new Vector2(-8, h);
            reviewContent.sizeDelta = new Vector2(0, h);
        }

        private Button Setting(Page tab, string name, string caption, Action action)
        {
            var button = HudWidgets.Button(settingsContent, name, caption, action);
            Register((RectTransform)button.transform, tab, 0);
            return button;
        }

        private TMP_InputField Field(Page tab, string name, Action<string> onChange)
        {
            var row = Panel(settingsContent, name + " row", HudWidgets.Background);
            var label = HudWidgets.Label(row, "Field label", name, 16, HudWidgets.Secondary);
            HudWidgets.Fill(label.rectTransform);
            label.rectTransform.anchorMax = new Vector2(.38f, 1);
            label.rectTransform.offsetMin = new Vector2(10, 0);
            var input = HudWidgets.Input(row, name, "", onChange);
            var rect = (RectTransform)input.transform;
            HudWidgets.Fill(rect, 2);
            rect.anchorMin = new Vector2(.38f, 0);
            input.targetGraphic.color = HudWidgets.Graphite;
            Register(row, tab, 0);
            return input;
        }

        private HudText Paragraph(Page tab, string name, int lines)
        {
            var label = HudWidgets.Label(settingsContent, name, "", 16);
            label.alignment = TextAlignmentOptions.TopLeft;
            Register(label.rectTransform, tab, lines);
            return label;
        }

        private void Register(RectTransform row, Page tab, int lines)
        {
            row.anchorMax = new Vector2(1, 1);
            settingRows.Add((row, tab, lines));
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Surface(rect, color);
            return rect;
        }

        private static void SetNoFocus() => EventSystem.current?.SetSelectedGameObject(null);
        private void Put(Button button, float x, float y, float w) => HudWidgets.Place((RectTransform)button.transform, x, y, w, touch);
        private static void Caption(Button button, string caption) => button.GetComponentInChildren<HudText>().text = caption;
        private static void Accent(Button button, bool on) => button.targetGraphic.color = on ? HudWidgets.Title : HudWidgets.Background;
        private string FactionName(ArmyDraft draft) =>
            catalog?.HasNativeFaction(draft.FactionId) == true &&
            int.TryParse(draft.FactionId.AsSpan(4), out int id) ? catalog.NativeFactionName(id) : "Choose faction";

        private static string OrganizationName(ArmyOrganization kind) => kind switch
        {
            ArmyOrganization.Lance => "Lance (4)",
            ArmyOrganization.MechStar => "’Mech Star (5)",
            ArmyOrganization.LevelII => "Level II (6)",
            _ => "Ungrouped"
        };

        private static string Readable(string text)
        {
            var output = new System.Text.StringBuilder(text.Length + 5);
            for (int i = 0; i < text.Length; i++)
            {
                if (i > 0 && char.IsUpper(text[i]) && char.IsLower(text[i - 1])) output.Append(' ');
                output.Append(text[i]);
            }
            return output.ToString();
        }
    }
}
