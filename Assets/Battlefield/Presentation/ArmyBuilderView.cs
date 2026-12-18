using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private readonly LocalUnitDatabase catalog;
        private readonly Func<ArmySetupRules> rules;
        private readonly Func<ArmyBattleSetup, bool> start;
        private readonly Action back;
        private readonly ArmyDraft[] drafts;
        private readonly ArmyLibrary library;
        private readonly ArmyLibraryView libraryView;
        private readonly ArmyLibrary.Entry?[] libraryEntries = new ArmyLibrary.Entry?[2];
        private readonly Guid[] armyIds = { Guid.NewGuid(), Guid.NewGuid() };
        private readonly string[] armyNames = { "BLUFOR", "REDFOR" };
        private readonly ArmySlot[] selection = new ArmySlot[2];
        private readonly string[] yearInput = new string[2], budgetInput = new string[2];
        private readonly bool[] invalidYear = new bool[2], invalidBudget = new bool[2];
        private readonly RectTransform root, header, left, hintPanel, notice, dragShield;
        private readonly ArmyDragSurface dragSurface;
        private readonly ArmyForceColumn[] columns;
        private readonly HudText title, hintText, noticeText, ghostText;
        private readonly Button launch, close, allied, enemy, mode, budgetPolicy, organization, command, support, options, undo;
        private readonly TMP_InputField year, budget;
        private readonly PilotEditorView pilotEditor;
        private readonly UnitBrowser browser;
        private RectTransform popup;
        private Team active, librarySide;
        private float width, height, touch, noticeUntil;
        private const float Gap = 5, Gutter = 8;

        private ArmyDraft Draft => drafts[(int)active];
        private ArmySlot Selected { get => selection[(int)active]; set => selection[(int)active] = value; }
        internal bool IsOpen => root.gameObject.activeSelf;
        internal static string SideName(Team side) => side == Team.Allied ? "BLUFOR" : "REDFOR";

        internal ArmyBuilderView(RectTransform parent, LocalUnitDatabase catalog, Func<ArmySetupRules> rules,
            Func<ArmyBattleSetup, bool> start, Action back, ArmyLibrary armyLibrary = null)
        {
            this.catalog = catalog;
            this.rules = rules;
            this.start = start;
            this.back = back;
            drafts = new[] { new ArmyDraft(catalog), new ArmyDraft(catalog) };
            library = armyLibrary ?? new ArmyLibrary(Path.Combine(Application.persistentDataPath, "Armies"));
            root = Panel(parent, "Army Builder view", HudWidgets.Background);
            HudWidgets.Fill(root);
            dragSurface = root.gameObject.AddComponent<ArmyDragSurface>();
            dragSurface.Move = DragMoved;
            dragSurface.End = EndDrag;

            header = Panel(root, "Army Builder title bar", HudWidgets.Title);
            title = HudWidgets.Label(header, "Title", "Army Builder", 23);
            close = HudWidgets.Button(header, "Close Army Builder", "Return", Close);
            launch = HudWidgets.Button(header, "Start army battle", "Start battle", Launch, HudWidgets.Amber);

            left = Panel(root, "Battle configuration and Unit Browser", HudWidgets.Graphite);
            allied = Setting("Configure BLUFOR", "Configure BLUFOR", () => SwitchSide(Team.Allied));
            enemy = Setting("Configure REDFOR", "Configure REDFOR", () => SwitchSide(Team.Enemy));
            year = Field("Battle year", "Year", ReadYear);
            budget = Field("PV budget", "PV cap", ReadBudget);
            mode = Setting("Selection mode", "Historical", () => { Draft.Historical = !Draft.Historical; Changed(); });
            budgetPolicy = Setting("Sandbox PV limit", "PV enforced", () =>
            {
                Draft.AllowSandboxPvOverage = !Draft.AllowSandboxPvOverage;
                Changed();
            });
            organization = Setting("Organization", "Organization", PickOrganization);
            command = Setting("Select command abilities", "Command", PickCommand);
            support = Setting("Manage support", "Support", PickSupportMenu);
            options = Setting("Selected unit options", "Unit options", PickUnitOptions);
            browser = new UnitBrowser(left, catalog, () => { });
            browser.Embed(root, dragSurface, BeginCatalogDrag);
            columns = new[]
            {
                new ArmyForceColumn(root, this, Team.Allied, catalog, dragSurface),
                new ArmyForceColumn(root, this, Team.Enemy, catalog, dragSurface)
            };

            hintPanel = Panel(root, "Army details hint", HudWidgets.Background);
            hintPanel.GetComponent<Image>().raycastTarget = false;
            hintText = HudWidgets.Label(hintPanel, "Army details hint text", "", 14);
            hintText.richText = false;
            hintText.textWrappingMode = TextWrappingModes.Normal;
            HudWidgets.Fill(hintText.rectTransform, 6);
            hintPanel.gameObject.SetActive(false);
            notice = Panel(root, "Army notification", HudWidgets.Background);
            notice.GetComponent<Image>().raycastTarget = false;
            noticeText = HudWidgets.Label(notice, "Message", "", 14);
            noticeText.richText = false;
            noticeText.textWrappingMode = TextWrappingModes.Normal;
            undo = HudWidgets.Button(notice, "Undo unit removal", "Undo", UndoRemoval, HudWidgets.Amber);
            notice.gameObject.SetActive(false);
            dragShield = Panel(root, "Army drag input shield", Color.clear);
            HudWidgets.Fill(dragShield);
            dragShield.gameObject.SetActive(false);
            var ghost = Panel(root, "Army drag preview", HudWidgets.Graphite);
            ghost.GetComponent<Image>().raycastTarget = false;
            ghostText = HudWidgets.Label(ghost, "Drag description", "", 14);
            ghostText.richText = false;
            ghostText.textWrappingMode = TextWrappingModes.NoWrap;
            ghostText.overflowMode = TextOverflowModes.Ellipsis;
            HudWidgets.Fill(ghostText.rectTransform, 5);
            ghost.gameObject.SetActive(false);
            pilotEditor = new PilotEditorView(root, rules, Changed, ShowHint);
            libraryView = new ArmyLibraryView(root, library, () => armyNames[(int)librarySide],
                name => SaveDraft(librarySide, name), NewDraft, LoadDraft, LibraryEntryChanged);
            root.gameObject.SetActive(false);
        }

        internal void Open(float w, float h, float t)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Layout(w, h, t);
            SyncFields();
            Refresh();
        }

        internal void Layout(float w, float h, float t)
        {
            (width, height, touch) = (w, h, Mathf.Clamp(t, 32, 42));
            ClosePopup();
            browser.DismissPopup();
            float usable = w - 2 * Gutter;
            float bar = touch + 8;
            HudWidgets.Place(header, Gutter, Gutter, usable, bar);
            HudWidgets.Place(title.rectTransform, 8, 0, usable - 220, bar);
            Put(close, usable - 79, 4, 74, touch);
            Put(launch, usable - 189, 4, 105, touch);
            float top = Gutter + bar + Gap;
            float body = h - top - Gutter;
            float leftWidth = (usable - 2 * Gap) * .30f;
            float forceWidth = (usable - leftWidth - 2 * Gap) * .5f;
            HudWidgets.Place(left, Gutter, top, leftWidth, body);
            float row = Mathf.Clamp(touch - 6, 28, 34);
            float half = (leftWidth - 3 * Gap) * .5f;
            var settings = new Component[] { allied, enemy, year.transform.parent, budget.transform.parent,
                mode, budgetPolicy, organization, command, support, options };
            for (int i = 0; i < settings.Length; i++)
                HudWidgets.Place((RectTransform)settings[i].transform, Gap + (i % 2) * (half + Gap),
                    Gap + (i / 2) * (row + 3), half, row);
            float browserTop = Gap + 5 * (row + 3);
            browser.PlaceCompact(0, browserTop, leftWidth, body - browserTop, touch, w, h);
            for (int i = 0; i < columns.Length; i++)
                columns[i].Layout(Gutter + leftWidth + Gap + i * (forceWidth + Gap), top, forceWidth, body, touch);
            pilotEditor.Layout(w, h, touch);
            libraryView.Layout(w, h, touch);
            LayoutNotice();
        }

        internal void ShowHint(string value)
        {
            hintPanel.gameObject.SetActive(!Dragging && !string.IsNullOrEmpty(value));
            if (!hintPanel.gameObject.activeSelf) return;
            hintText.text = value;
            float w = Mathf.Min(450, width * .44f);
            float h = Mathf.Clamp(hintText.GetPreferredValues(value, w - 12, 0).y + 12, 27, 156);
            HudWidgets.Place(hintPanel, (width - w) * .5f, height - Gutter - h - 47, w, h);
            hintPanel.SetAsLastSibling();
        }

        internal void Tick(bool escape)
        {
            if (Dragging)
            {
                if (escape || Mouse.current?.rightButton.wasPressedThisFrame == true) CancelDrag(waitForRelease: true);
                else UpdateDrag(true);
                return;
            }
            if (notice.gameObject.activeSelf && removal == null && Time.unscaledTime >= noticeUntil)
                notice.gameObject.SetActive(false);
            if (libraryView.IsOpen)
            {
                if (escape) libraryView.Back();
            }
            else if (pilotEditor.IsOpen)
            {
                if (escape) pilotEditor.Back();
            }
            else
            {
                browser.Tick();
                if (!escape) return;
                if (popup != null) ClosePopup();
                else if (!browser.DismissPopup()) Close();
            }
        }

        private void Close()
        {
            ClosePopup();
            browser.DismissPopup();
            CancelDrag();
            ShowHint(null);
            SetNoFocus();
            root.gameObject.SetActive(false);
            back();
        }

        private void SwitchSide(Team side)
        {
            if (active == side) return;
            active = side;
            SyncFields();
            Refresh();
        }

        private void SyncFields()
        {
            year.SetTextWithoutNotify(yearInput[(int)active] ?? Draft.Year.ToString(CultureInfo.InvariantCulture));
            budget.SetTextWithoutNotify(budgetInput[(int)active] ?? Draft.Budget?.ToString(CultureInfo.InvariantCulture) ?? "");
        }

        private void ReadYear(string input)
        {
            bool invalid = !TryNumber(input, out int parsed) || parsed <= 0;
            invalidYear[(int)active] = invalid;
            yearInput[(int)active] = invalid ? input : null;
            if (!invalid) Draft.Year = parsed;
            Changed();
        }

        private void ReadBudget(string input)
        {
            bool empty = string.IsNullOrWhiteSpace(input);
            bool invalid = !TryNumber(input, out int parsed) && !empty;
            invalidBudget[(int)active] = invalid;
            budgetInput[(int)active] = invalid ? input : null;
            if (!invalid) Draft.Budget = empty ? null : parsed;
            Changed();
        }

        private static bool TryNumber(string text, out int number) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number);

        internal void Select(Team team, ArmySlot slot)
        {
            int side = (int)team;
            if (!drafts[side].Slots.Contains(slot)) return;
            bool switched = active != team;
            active = team;
            selection[side] = slot;
            if (switched) SyncFields();
            Changed();
        }

        internal void EditPilot(Team team, ArmySlot slot)
        {
            Select(team, slot);
            if (active != team || Selected != slot) return;
            ShowHint(null);
            ClosePopup();
            pilotEditor.Open(Draft, slot, width, height, touch);
        }

        internal void Rename(Team team, string value)
        {
            int side = (int)team;
            if (value == armyNames[side]) return;
            try { armyNames[side] = ArmyFile.CheckedName(value); Changed(); }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { Changed(error.Message); }
        }

        internal void SaveForce(Team team)
        {
            SetNoFocus();
            try
            {
                var saved = Save(team, armyNames[(int)team]);
                Changed("Saved " + saved.Name + ".");
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { Changed(error.Message); }
        }

        internal void LoadForce(Team team)
        {
            ShowHint(null);
            ClosePopup();
            browser.DismissPopup();
            SetNoFocus();
            librarySide = team;
            libraryView.Open(width, height, touch);
        }

        private ArmyLibrary.Entry Save(Team team, string name)
        {
            int side = (int)team;
            if (invalidBudget[side] || invalidYear[side])
                throw new InvalidDataException("Correct the year and PV fields before saving this draft.");
            var file = drafts[side].ToFile(armyIds[side], name);
            var saved = library.Save(file, libraryEntries[side]?.Revision);
            libraryEntries[side] = saved;
            armyNames[side] = saved.Name;
            return saved;
        }

        private void SaveDraft(Team team, string name)
        {
            var saved = Save(team, name);
            Changed();
            libraryView.RefreshAfterSave(saved);
        }

        private void NewDraft(string name)
        {
            SetDraft(librarySide, new ArmyDraft(catalog), Guid.NewGuid(), ArmyFile.CheckedName(name), null);
            libraryView.FinishNewDraft();
        }

        private void LoadDraft(ArmyLibrary.Entry entry, ArmyFile file) =>
            SetDraft(librarySide, ArmyDraft.FromFile(catalog, file), entry.Id, entry.Name, entry);

        private void SetDraft(Team team, ArmyDraft draft, Guid id, string name, ArmyLibrary.Entry? entry)
        {
            int side = (int)team;
            if (removal is { } removed && removed.Draft == drafts[side])
            {
                removal = null;
                notice.gameObject.SetActive(false);
            }
            drafts[side] = draft;
            libraryEntries[side] = entry;
            armyIds[side] = id;
            armyNames[side] = name;
            selection[side] = null;
            invalidYear[side] = invalidBudget[side] = false;
            yearInput[side] = budgetInput[side] = null;
            if (active == team) SyncFields();
            Refresh(team);
        }

        private void LibraryEntryChanged(ArmyLibrary.Entry before, ArmyLibrary.Entry? after)
        {
            for (int side = 0; side < drafts.Length; side++)
            {
                if (libraryEntries[side] is not { } attached || attached.Id != before.Id) continue;
                if (after is { } renamed)
                {
                    if (attached.Revision != before.Revision) continue;
                    libraryEntries[side] = renamed;
                    armyNames[side] = renamed.Name;
                }
                else
                {
                    libraryEntries[side] = null;
                    armyIds[side] = Guid.NewGuid();
                }
            }
            Changed();
        }

        private void PickUnitOptions()
        {
            var slot = Selected;
            if (slot == null) return;
            var choices = new List<(string, string)>();
            if (browser.Selection.Id != null) choices.Add(("replace", "Replace with " + browser.Selection.Variant));
            if (Draft.Slots.Count < ArmyDraft.MaxUnits) choices.Add(("duplicate", "Duplicate unit"));
            if (rules().Ammunition && slot.Definition != null)
            {
                choices.Add(("weapon", "Weapon ammunition · " + Readable(slot.Munitions.ToString())));
                if (slot.Definition.Artillery.Count > 0)
                    choices.Add(("artillery", "Artillery ammunition · " + Readable(slot.Artillery.ToString())));
            }
            if (slot.Munitions != SpecialMunitions.None || slot.Artillery != ArtilleryAmmo.Standard)
                choices.Add(("clear", "Clear alternate ammunition"));
            Pick("Selected unit options", choices, null, key =>
            {
                if (key == "duplicate")
                {
                    string error = Draft.TryDuplicate(slot, out var added);
                    if (error == null) Selected = added;
                    Changed(error);
                }
                else if (key == "replace") Changed(Draft.TryReplace(slot, browser.Selection.Id));
                else if (key == "clear") Changed(Draft.SetLoadout(slot, SpecialMunitions.None, ArtilleryAmmo.Standard, rules()));
                else PickLoadout(key == "artillery");
            });
        }

        private void PickLoadout(bool artillery)
        {
            var slot = Selected;
            if (slot?.Definition == null) return;
            if (artillery)
                Pick("Artillery ammunition", Enum.GetValues(typeof(ArtilleryAmmo)).Cast<ArtilleryAmmo>()
                    .Where(value => value == ArtilleryAmmo.Standard || !slot.Definition.Profile.IsInfantry &&
                        slot.Definition.Artillery.Any(gun => gun.SupportsAmmunition(value)))
                    .Select(value => (value.ToString(), Readable(value.ToString()))), slot.Artillery.ToString(),
                    key => Changed(Draft.SetLoadout(slot, slot.Munitions, Enum.Parse<ArtilleryAmmo>(key), rules())));
            else
                Pick("Weapon ammunition", Enum.GetValues(typeof(SpecialMunitions)).Cast<SpecialMunitions>()
                    .Where(value => CombatGeometry.CanEquipAmmunition(slot.Definition.Profile, value))
                    .Select(value => (value.ToString(), Readable(value.ToString()))), slot.Munitions.ToString(),
                    key => Changed(Draft.SetLoadout(slot, Enum.Parse<SpecialMunitions>(key), slot.Artillery, rules())));
        }

        private string MatchBlock()
        {
            if (drafts.Any(draft => draft.Slots.Count == 0)) return null;
            if (drafts[0].Historical != drafts[1].Historical)
                return "Both sides must use the same selection mode for deployment.";
            if (drafts[0].Historical && drafts[0].Year != drafts[1].Year)
                return "Both historical armies must use the same battle year.";
            return drafts[0].Slots.Select(slot => slot.Pilot.Id).Intersect(drafts[1].Slots.Select(slot => slot.Pilot.Id)).Any() ||
                drafts[0].Slots.Select(slot => slot.Id).Intersect(drafts[1].Slots.Select(slot => slot.Id)).Any()
                ? "Both sides contain the same saved unit or pilot ID. Duplicate a saved army for the opposing side." : null;
        }

        internal void PickFaction(Team side)
        {
            if (catalog == null) return;
            var draft = drafts[(int)side];
            if (invalidYear[(int)side] || catalog.EraForYear(draft.Year) == null)
            {
                Changed("Set a year covered by the MUL calendar before choosing a faction.");
                return;
            }
            Pick($"Native MUL faction · {SideName(side)} · {draft.Year}",
                catalog.HistoricalFactions(draft.Year).Prepend(((string)null, "None")), draft.FactionId,
                key => { draft.FactionId = key; Changed(); });
        }

        private void PickSupportMenu()
        {
            var config = rules();
            var choices = new List<(string, string)> { ("budget", "BSP allowance · " + Draft.SupportBudget) };
            if (config.Support && Draft.SpentBsp < Draft.SupportBudget)
                choices.Add(("reserve", "Reserve support"));
            if (Draft.SpentBsp > 0) choices.Add(("refund", "Refund support"));
            foreach (int i in Enumerable.Range(0, SupportRules.Count).Where(i => Draft.Support[i] > 0))
                choices.Add(("item-" + i, $"{Draft.Support[i]} × {SupportRules.Profile((BattlefieldSupport)i).Name}"));
            Pick($"Battlefield support · {Draft.SpentBsp:0.#}/{Draft.SupportBudget} BSP", choices, null, key =>
            {
                if (key == "budget") PickSupportBudget();
                else if (key == "reserve" || key == "refund") PickSupport(key == "reserve");
                else PickSupportMenu();
            });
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
            ShowHint(null);
            ClosePopup();
            browser.DismissPopup();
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
            if (!CanLaunch())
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
            ShowHint(null);
            if (message != null) Notify(message);
            Refresh();
        }

        private List<string> Blockers(int side, ArmySetupRules config, string match)
        {
            var draft = drafts[side];
            var issues = draft.Blocks(config).ToList();
            if (invalidBudget[side]) issues.Insert(0, "Enter a nonnegative whole-number PV limit or leave it empty.");
            if (invalidYear[side] && draft.Historical) issues.Insert(0, "Enter a valid battle year.");
            if (match != null) issues.Add(match);
            if (catalog == null) issues.Add("Local schema v3 catalog unavailable. Launch with -unit-catalog.");
            return issues;
        }

        private bool CanLaunch()
        {
            var config = rules();
            string match = MatchBlock();
            return Blockers(0, config, match).Count == 0 && Blockers(1, config, match).Count == 0;
        }

        private void Refresh(Team? reset = null)
        {
            var config = rules();
            string match = MatchBlock();
            bool ready = true;
            for (int i = 0; i < columns.Length; i++)
            {
                var draft = drafts[i];
                var blockers = Blockers(i, config, match);
                var notices = new List<string>();
                if (draft.PvLimitWaived && draft.PvOverage > 0)
                    notices.Add($"{draft.PvOverage} PV above target. Sandbox deployment allowed.");
                if (draft.Advisor() is string advice) notices.Add(advice);
                columns[i].Bind(draft, selection[i], config.Pilots, reset == (Team)i, armyNames[i],
                    FactionName(draft), catalog != null, blockers, notices);
                ready &= blockers.Count == 0;
            }
            launch.interactable = ready;
            browser.SetForceScope(active, Draft.Historical, invalidYear[(int)active] ? null : Draft.Year, Draft.FactionId);
            allied.targetGraphic.color = active == Team.Allied ? new Color32(0x30, 0x5B, 0x91, 255) : HudWidgets.Background;
            enemy.targetGraphic.color = active == Team.Enemy ? new Color32(0x80, 0x2E, 0x35, 255) : HudWidgets.Background;
            Caption(mode, Draft.Historical ? "Historical selection" : "Unrestricted sandbox");
            Caption(budgetPolicy, !Draft.Budget.HasValue ? "PV unlimited" : Draft.PvLimitWaived ? "PV planning target" : "PV limit enforced");
            budgetPolicy.interactable = !Draft.Historical && Draft.Budget.HasValue;
            Caption(organization, OrganizationName(Draft.Organization));
            Caption(command, $"Command · {Draft.Commands.Count}/{Draft.CommandLimit}");
            command.interactable = config.Commands || Draft.Commands.Count != 0;
            Caption(support, $"Support · {Draft.SpentBsp:0.#}/{Draft.SupportBudget} BSP");
            support.interactable = config.Support || Draft.SupportBudget != 0 || Draft.SpentBsp > 0;
            options.interactable = Selected != null;
        }

        private Button Setting(string name, string caption, Action action)
        {
            var button = HudWidgets.Button(left, name, caption, action);
            var label = button.GetComponentInChildren<HudText>();
            label.fontSize = 14;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            HudIcons.Hint(button.targetGraphic, caption, ShowHint);
            return button;
        }

        private TMP_InputField Field(string name, string caption, Action<string> onChange)
        {
            var row = Panel(left, name + " row", HudWidgets.Background);
            var label = HudWidgets.Label(row, "Field label", caption, 14, HudWidgets.Secondary);
            HudWidgets.Fill(label.rectTransform);
            label.rectTransform.anchorMax = new Vector2(.43f, 1);
            label.rectTransform.offsetMin = new Vector2(7, 0);
            var input = HudWidgets.Input(row, name, "", onChange);
            HudWidgets.Fill((RectTransform)input.transform, 2);
            ((RectTransform)input.transform).anchorMin = new Vector2(.43f, 0);
            return input;
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Surface(rect, color);
            return rect;
        }

        private static void SetNoFocus() => EventSystem.current?.SetSelectedGameObject(null);
        private static void Put(Button button, float x, float y, float w, float h) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, h);

        private static void Caption(Button button, string caption)
        {
            button.GetComponentInChildren<HudText>().text = caption;
            if (button.TryGetComponent<HudHint>(out var hint)) hint.Explanation = caption;
        }
        private string FactionName(ArmyDraft draft)
        {
            if (catalog?.HasNativeFaction(draft.FactionId) != true) return "Choose faction";
            string name = catalog.NativeFactionLabel(draft.FactionId);
            return draft.Historical && catalog.FactionSetupBlock(draft.Year, draft.FactionId) != null
                ? "Unavailable · " + name : name;
        }

        private static string OrganizationName(ArmyOrganization kind) => kind switch
        {
            ArmyOrganization.Lance => "Lance (4)",
            ArmyOrganization.MechStar => "’Mech Star (5)",
            ArmyOrganization.LevelII => "Level II (6)",
            _ => "Ungrouped"
        };

        internal static string Readable(string text)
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
