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
        private readonly Func<IEnumerable<(string Label, Action Toggle)>> battleRules;
        private readonly ArmyDraft[] drafts;
        private readonly ArmyLibrary library;
        private readonly ArmyLibraryView libraryView;
        private readonly ArmyLibrary.Entry?[] libraryEntries = new ArmyLibrary.Entry?[2];
        private readonly string[] armyNames = { "BLUFOR", "REDFOR" };
        private readonly ArmySlot[] selection = new ArmySlot[2];
        private readonly ArmyDraft.RandomSettings?[] generationSettings = new ArmyDraft.RandomSettings?[2];
        private (int Year, int? Budget, bool Historical, bool AllowSandboxPvOverage) battle;
        private bool invalidYear, invalidBudget;
        private ForceScale scale;
        private MapSize? mapOverride;
        private int? customCapacity;
        private bool invalidCapacity;
        private readonly RectTransform root, header, left, hintPanel, notice, dragShield;
        private readonly ArmyDragSurface dragSurface;
        private readonly ArmyForceColumn[] columns;
        private readonly HudText title, hintText, noticeText, ghostText;
        private readonly Button launch, close, mode, budgetPolicy, optional, undo, scaleButton, mapButton;
        private readonly TMP_InputField year, budget, capacity;
        private readonly PilotEditorView pilotEditor;
        private readonly ArmyRandomForceView randomForce;
        private readonly UnitBrowser browser;
        private readonly Button campaignCommander;
        private CampaignStart campaignStart;
        private readonly Func<ArmyDraft, string> foundCampaign;
        internal bool IsCampaignRoster => foundCampaign != null;
        private RectTransform popup;
        private Team librarySide;
        private float width, height, touch, noticeUntil;
        private const float Gap = 5, Gutter = 8;

        internal bool IsOpen => root.gameObject.activeSelf;
        internal static string SideName(Team side) => side == Team.Allied ? "BLUFOR" : "REDFOR";

        internal ArmyBuilderView(RectTransform parent, LocalUnitDatabase catalog, Func<ArmySetupRules> rules,
            Func<ArmyBattleSetup, bool> start, Action back, ArmyLibrary armyLibrary = null,
            Func<IEnumerable<(string Label, Action Toggle)>> battleRules = null, Func<OptionalBattleRules> mapRules = null,
            TacticalMode battleMode = TacticalMode.Legacy, MapLibrary battleMaps = null,
            string draftDirectory = null, Func<ArmyDraft, string> foundCampaign = null)
        {
            this.catalog = catalog;
            this.foundCampaign = foundCampaign;
            this.rules = rules;
            this.start = start;
            this.back = back;
            this.battleRules = battleRules;
            this.battleMode = battleMode;
            this.battleMaps = battleMaps;
            if (battleMode != TacticalMode.Legacy)
                draftPath = Path.Combine(draftDirectory ?? Path.Combine(PlayerData.Root, "BattleSetups"), battleMode + ".json");
            generationRules = mapRules ?? (() => OptionalBattleRules.All);
            drafts = new[] { NewForce(), NewForce() };
            var defaults = drafts[0];
            battle = (defaults.Year, defaults.Budget, battleMode != TacticalMode.Sandbox, defaults.AllowSandboxPvOverage);
            if (battleMode != TacticalMode.Legacy)
            {
                scale = battleMode == TacticalMode.Skirmish ? ForceScale.Scale1 : ForceScale.Custom;
                selectedMission = MissionKind.MeetingEngagement;
                automation = new ArmyAutomation(ArmyPlayback.Manual, AiDifficulty.Normal, AiDifficulty.Normal, 1, 10);
            }
            library = armyLibrary ?? new ArmyLibrary(Path.Combine(PlayerData.Root, "Armies"));
            root = Panel(parent, "Army Builder view", HudWidgets.Background);
            HudWidgets.Fill(root);
            dragSurface = root.gameObject.AddComponent<ArmyDragSurface>();
            dragSurface.Move = DragMoved;
            dragSurface.End = EndDrag;

            header = Panel(root, "Army Builder title bar", HudWidgets.Title);
            title = HudWidgets.Label(header, "Title", battleMode == TacticalMode.Legacy ? "Army Builder" : "Custom Battle", 23);
            if (IsCampaignRoster) title.text = "Campaign starting force";
            close = HudWidgets.Button(header, "Close Army Builder", "Return", Close);
            launch = HudWidgets.Button(header, IsCampaignRoster ? "Found campaign" : "Start army battle",
                IsCampaignRoster ? "Found company" : "Start battle", Launch, HudWidgets.Amber);
            if (!IsCampaignRoster)
                catalogDetails = HudWidgets.Button(header, "Catalog details", "Catalog", OpenCatalogDetails);
            if (battleMode != TacticalMode.Legacy)
                presetButton = HudWidgets.Button(header, "Battle setup preset",
                    battleMode == TacticalMode.Skirmish ? "Setup · Standard" : "Setup · Custom", PickBattlePreset);

            left = Panel(root, "Battle configuration and Unit Browser", HudWidgets.Graphite);
            year = Field("Battle year", "Year", ReadYear);
            budget = Field("PV budget", "PV cap", ReadBudget);
            capacity = Field("Force capacity", "Capacity", ReadCapacity);
            foreach (var field in new[] { year, budget, capacity })
                field.onEndEdit.AddListener(_ => RecordArmy(finishedText: true));
            scaleButton = Setting("Battle scale", "Scale · Custom", PickScale);
            mapButton = Setting("Battle map size", "Map · Auto", PickMap);
            missionButton = Setting("Mission template", "Skirmish", PickMission);
            missionSideButton = Setting("Mission roles", "Allied attacks", PickMissionSide);
            automationButton = Setting("Battle control", "Battle control · Manual", PickAutomation);
            generationButton = Setting("Map generation", "Map generation", () => { if (battleMode == TacticalMode.Legacy) PickGeneration(); else PickTacticalMap(); });
            mode = Setting("Selection mode", "Historical", () =>
            {
                if (IsSandboxSetup) PickSandboxRestrictions();
                else if (battleMode == TacticalMode.Legacy) { battle.Historical = !battle.Historical; Changed(); }
            });
            budgetPolicy = Setting("Sandbox PV limit", "PV enforced", () =>
            {
                if (battleMode == TacticalMode.Skirmish) RequestQuickBattle();
                else if (battleMode == TacticalMode.Sandbox) OpenCustomScenario();
                else
                {
                    battle.AllowSandboxPvOverage = !battle.AllowSandboxPvOverage;
                    Changed();
                }
            });
            optional = Setting("Shared battle rules", "Battle rules", PickBattleRules);
            optional.interactable = battleRules != null;
            year.SetTextWithoutNotify(battle.Year.ToString(CultureInfo.InvariantCulture));
            budget.SetTextWithoutNotify(battle.Budget?.ToString(CultureInfo.InvariantCulture) ?? "");
            if (IsCampaignRoster)
                campaignCommander = Setting("Campaign commander", "Choose commander", PickCampaignCommander);
            browser = new UnitBrowser(left, catalog, () => { });
            browser.Embed(root, dragSurface, BeginCatalogDrag, CatalogDropBlocks, ShowHint, singleForce: IsCampaignRoster);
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
            undo = HudWidgets.Button(notice, "Undo roster change", "Undo", UndoRosterChange, HudWidgets.Amber);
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
            randomForce = new ArmyRandomForceView(root);
            pilotEditor = new PilotEditorView(root, rules, Changed, ShowHint);
            libraryView = new ArmyLibraryView(root, library, () => armyNames[(int)librarySide],
                () => libraryEntries[(int)librarySide], SaveDraft, NewDraft, LoadDraft, LibraryEntryChanged);
            root.gameObject.SetActive(false);
        }

        internal void SetCampaignLocation(string planet)
        {
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.text = "Campaign starting force · " + planet;
        }

        internal void ConfigureCampaign(CampaignStart start)
        {
            campaignStart = start;
            battle = (start.Month / 100, 100, true, false);
            scale = ForceScale.Scale1;
            armyNames[0] = start.Company.Trim();
            foreach (var draft in drafts) CampaignCreation.ConfigureRoster(draft, start);
        }

        internal void DisposeCampaignRoster()
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void PickCampaignCommander()
        {
            var draft = drafts[0];
            Pick("Commander", draft.Slots.Select(slot => (slot.Id.ToString(), slot.Pilot.DisplayName + " · " + slot.DisplayName)),
                draft.Slots.FirstOrDefault(slot => slot.Officer == ArmyOfficer.Commander)?.Id.ToString(), key =>
                {
                    var selected = draft.Slots.Single(slot => slot.Id.ToString() == key);
                    foreach (var slot in draft.Slots)
                        if (slot != selected && slot.Officer == ArmyOfficer.Commander) slot.Officer = ArmyOfficer.None;
                    selected.Officer = ArmyOfficer.Commander;
                    EditPilot(Team.Allied, selected);
                });
        }

        private void AssignDefaultCampaignCommander(ArmySlot slot)
        {
            if (IsCampaignRoster && slot != null && !drafts[0].Slots.Any(unit => unit.Officer == ArmyOfficer.Commander))
                slot.Officer = ArmyOfficer.Commander;
        }

        internal void Open(float w, float h, float t)
        {
            TryRestoreTacticalDraft();
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            foreach (var draft in drafts) draft.ReprojectCatalog();
            Layout(w, h, t);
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
            HudWidgets.Place(title.rectTransform, 8, 0, usable - (presetButton != null ? 415 : 279), bar);
            Put(close, usable - 79, 4, 74, touch);
            Put(launch, usable - (IsCampaignRoster ? 220 : 189), 4, IsCampaignRoster ? 136 : 105, touch);
            if (catalogDetails != null) Put(catalogDetails, usable - 269, 4, 75, touch);
            if (presetButton != null) Put(presetButton, usable - 403, 4, 129, touch);
            if (catalogView?.IsOpen == true) catalogView.Layout(w, h, touch);
            float top = Gutter + bar + Gap;
            float body = h - top - Gutter;
            float leftWidth = (usable - 2 * Gap) * .30f;
            float forceWidth = (usable - leftWidth - 2 * Gap) * .5f;
            HudWidgets.Place(left, Gutter, top, leftWidth, body);
            float row = Mathf.Clamp(touch - 6, 28, 34);
            float half = (leftWidth - 3 * Gap) * .5f;
            var settings = new Component[] { year.transform.parent, budget.transform.parent, mode, budgetPolicy,
                scaleButton, mapButton, capacity.transform.parent, optional, missionButton, missionSideButton, automationButton, generationButton };
            if (IsCampaignRoster)
                foreach (var setting in settings) setting.gameObject.SetActive(false);
            for (int i = 0; i < settings.Length; i++)
                HudWidgets.Place((RectTransform)settings[i].transform, Gap + (i % 2) * (half + Gap),
                    Gap + (i / 2) * (row + 3), half, row);
            float browserTop = Gap + ((settings.Length + 1) / 2) * (row + 3);
            if (IsCampaignRoster)
            {
                browserTop = row + 2 * Gap;
                Put(campaignCommander, Gap, Gap, leftWidth - 2 * Gap, row);
                columns[0].Layout(Gutter + leftWidth + Gap, top, usable - leftWidth - Gap, body, touch);
                columns[1].Root.gameObject.SetActive(false);
            }
            else
                for (int i = 0; i < columns.Length; i++)
                    columns[i].Layout(Gutter + leftWidth + Gap + i * (forceWidth + Gap), top, forceWidth, body, touch);
            browser.PlaceCompact(0, browserTop, leftWidth, body - browserTop, touch, w, h);
            pilotEditor.Layout(w, h, touch);
            randomForce.Layout(w, h, touch);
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
            if (catalogView?.IsOpen == true)
            {
                catalogView.Tick();
                if (escape && !catalogView.DismissPopup()) catalogView.Close();
                return;
            }
            if (Dragging)
            {
                if (escape || Mouse.current?.rightButton.wasPressedThisFrame == true) CancelDrag(waitForRelease: true);
                else UpdateDrag(true);
                return;
            }
            if (EditorHistoryInput.TryRead(out bool redo))
            {
                StepArmy(redo);
                return;
            }
            if (notice.gameObject.activeSelf && rosterUndo == null && Time.unscaledTime >= noticeUntil)
                notice.gameObject.SetActive(false);
            if (rosterModelPicker?.IsOpen == true)
            {
                if (escape) rosterModelPicker.Close();
            }
            else if (libraryView.IsOpen)
            {
                if (escape) libraryView.Back();
            }
            else if (randomForce.IsOpen)
            {
                if (escape) randomForce.Back();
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

        private MapDocument playtestMap;

        internal void UsePlaytestMap(MapDocument document)
        {
            playtestMap = document;
            mapButton.interactable = document == null;
            generationButton.interactable = document == null || battleMode != TacticalMode.Legacy;
        }

        private void Close() => CloseSetup(returnToOrigin: true);

        private void CloseSetup(bool returnToOrigin)
        {
            SaveTacticalDraft();
            catalogView?.Close();
            ClosePopup();
            browser.DismissPopup();
            CancelDrag();
            ShowHint(null);
            SetNoFocus();
            root.gameObject.SetActive(false);
            if (returnToOrigin) back();
        }

        private void ReadYear(string input)
        {
            invalidYear = !TryNumber(input, out int parsed) || parsed <= 0 || battleMode != TacticalMode.Legacy && parsed > 9999;
            if (!invalidYear) battle.Year = parsed;
            Changed();
        }

        private void ReadBudget(string input)
        {
            bool empty = string.IsNullOrWhiteSpace(input);
            invalidBudget = !TryNumber(input, out int parsed) && !empty;
            if (!invalidBudget) battle.Budget = empty ? null : parsed;
            Changed();
        }

        private static bool TryNumber(string text, out int number) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number);

        internal void Select(Team team, ArmySlot slot)
        {
            int side = (int)team;
            if (!drafts[side].Slots.Contains(slot)) return;
            selection[side] = slot;
            Changed();
        }

        internal void EditPilot(Team team, ArmySlot slot)
        {
            Select(team, slot);
            var draft = drafts[(int)team];
            if (!draft.Slots.Contains(slot)) return;
            ShowHint(null);
            ClosePopup();
            pilotEditor.Open(draft, slot, width, height, touch);
        }

        internal void Rename(Team team, string value)
        {
            int side = (int)team;
            if (value == armyNames[side]) return;
            try { armyNames[side] = ArmyFile.CheckedName(value); Changed(); }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { Changed(error.Message); }
        }

        internal void OpenRandomForce(Team team)
        {
            if (!CanGenerateForce()) return;
            SetNoFocus();
            ShowHint(null);
            browser.DismissPopup();
            ClosePopup();
            int side = (int)team;
            var draft = drafts[side];
            randomForce.Open(SideName(team), draft, rules, generationSettings[side] ?? MissionForceDefaults(team, draft),
                settings => generationSettings[side] = settings,
                roster => ApplyGeneratedForce(team, draft, roster, quick: false), width, height, touch, SelectedMission(), team);
        }

        internal void QuickRandomForce(Team team)
        {
            if (!CanGenerateForce()) return;
            int side = (int)team;
            var draft = drafts[side];
            var settings = generationSettings[side] ?? MissionForceDefaults(team, draft);
            var error = draft.Generate(settings, rules(), PilotRandomizer.CreateRandom(), out var roster, out _,
                mission: SelectedMission(), team: team);
            if (error != null) Changed(error);
            else ApplyGeneratedForce(team, draft, roster, quick: true);
        }

        private bool CanGenerateForce()
        {
            if ((!invalidYear || !battle.Historical) && !invalidBudget && !invalidCapacity) return true;
            Changed("Correct the shared battle year, PV or capacity settings first.");
            return false;
        }

        private void ApplyGeneratedForce(Team team, ArmyDraft draft, ArmySlot[] roster, bool quick)
        {
            int side = (int)team;
            var previous = quick ? draft.Slots.ToArray() : null;
            var selected = selection[side];
            if (drafts[side] != draft || !draft.ApplyGeneratedRoster(roster))
            {
                Changed("Force restrictions changed. Generate a new force.");
                return;
            }
            selection[side] = null;
            AssignDefaultCampaignCommander(draft.Slots.FirstOrDefault());
            if (quick)
            {
                var generated = roster.Select(RosterFingerprint).ToArray();
                rosterUndo = (draft, () =>
                {
                    if (!draft.Slots.Select(RosterFingerprint).SequenceEqual(generated))
                    {
                        rosterUndo = null;
                        Notify("This roster changed after generation. Undo is unavailable.");
                        return;
                    }
                    rosterUndo = null;
                    draft.RestoreRoster(previous);
                    selection[side] = selected;
                    Refresh(team);
                    Notify("Restored " + SideName(team) + ".");
                });
                Notify($"Generated {roster.Length} units for {SideName(team)}.");
            }
            else ClearRosterUndo(draft);
            ShowHint(null);
            Refresh(team);
        }

        private static (ArmySlot Slot, BattlePilot Pilot, UnitDefinition Definition, ArmyOfficer Officer,
            SpecialMunitions Munitions, ArtilleryAmmo Artillery, Guid? Group) RosterFingerprint(ArmySlot slot) =>
            (slot, slot.Pilot, slot.Definition, slot.Officer, slot.Munitions, slot.Artillery, slot.GroupId);

        internal void SaveForce(Team team)
        {
            OpenLibraryFor(team);
            libraryView.OpenSave(SideName(team), width, height, touch);
        }

        internal void LoadForce(Team team)
        {
            OpenLibraryFor(team);
            libraryView.Open(width, height, touch);
        }

        private void OpenLibraryFor(Team team)
        {
            ShowHint(null);
            ClosePopup();
            browser.DismissPopup();
            SetNoFocus();
            librarySide = team;
        }

        private ArmyLibrary.Entry SaveDraft(string name, ArmyLibrary.Entry? overwrite)
        {
            if (invalidBudget || invalidYear || invalidCapacity)
                throw new InvalidDataException("Correct the year, PV and capacity fields before saving this draft.");
            int side = (int)librarySide;
            if (overwrite is { } confirmed && libraryEntries[side] is { } attached &&
                attached.Id == confirmed.Id && attached.Revision != confirmed.Revision)
                throw new IOException("Army changed on disk. Load the current copy before overwriting.");
            var file = drafts[side].ToFile(overwrite?.Id ?? Guid.NewGuid(), name);
            var saved = library.SaveNamed(file, overwrite);
            libraryEntries[side] = saved;
            armyNames[side] = saved.Name;
            Changed("Saved " + saved.Name + ".");
            return saved;
        }

        private ArmyDraft NewForce() => new(catalog) { FactionId = LocalUnitDatabase.MercenaryFactionKey };

        private void NewDraft(string name)
        {
            SetDraft(librarySide, NewForce(), ArmyFile.CheckedName(name), null);
            libraryView.FinishNewDraft();
        }

        private void LoadDraft(ArmyLibrary.Entry entry, ArmyFile file) =>
            SetDraft(librarySide, ArmyDraft.FromFile(catalog, file), entry.Name, entry);

        private void SetDraft(Team team, ArmyDraft draft, string name, ArmyLibrary.Entry? entry)
        {
            int side = (int)team;
            ClearRosterUndo(drafts[side]);
            drafts[side] = draft;
            libraryEntries[side] = entry;
            armyNames[side] = name;
            selection[side] = null;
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
                }
            }
            Changed();
        }

        private void PickUnitOptions(Team team)
        {
            var draft = drafts[(int)team];
            var slot = selection[(int)team];
            if (slot == null) return;
            var choices = new List<(string, string)>();
            if (browser.Selection.Id != null) choices.Add(("replace", "Replace with " + browser.Selection.Variant));
            if (draft.Slots.Count < ArmyDraft.MaxUnits) choices.Add(("duplicate", "Duplicate unit"));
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
                    string error = draft.TryDuplicate(slot, out var added);
                    if (error == null) selection[(int)team] = added;
                    Changed(error);
                }
                else if (key == "replace") Changed(draft.TryReplace(slot, browser.Selection.Id));
                else if (key == "clear") Changed(draft.SetLoadout(slot, SpecialMunitions.None, ArtilleryAmmo.Standard, rules()));
                else PickLoadout(team, key == "artillery");
            });
        }

        private void PickLoadout(Team team, bool artillery)
        {
            var draft = drafts[(int)team];
            var slot = selection[(int)team];
            if (slot?.Definition == null) return;
            if (artillery)
                Pick("Artillery ammunition", Enum.GetValues(typeof(ArtilleryAmmo)).Cast<ArtilleryAmmo>()
                    .Where(value => value == ArtilleryAmmo.Standard || !slot.Definition.Profile.IsInfantry &&
                        slot.Definition.Artillery.Any(gun => gun.SupportsAmmunition(value)))
                    .Select(value => (value.ToString(), Readable(value.ToString()))), slot.Artillery.ToString(),
                    key => Changed(draft.SetLoadout(slot, slot.Munitions, Enum.Parse<ArtilleryAmmo>(key), rules())));
            else
                Pick("Weapon ammunition", Enum.GetValues(typeof(SpecialMunitions)).Cast<SpecialMunitions>()
                    .Where(value => CombatGeometry.CanEquipAmmunition(slot.Definition.Profile, value))
                    .Select(value => (value.ToString(), Readable(value.ToString()))), slot.Munitions.ToString(),
                    key => Changed(draft.SetLoadout(slot, Enum.Parse<SpecialMunitions>(key), slot.Artillery, rules())));
        }

        private string MatchBlock()
        {
            if (drafts.Any(draft => draft.Slots.Count == 0)) return null;
            return drafts[0].Slots.Select(slot => slot.Pilot.Id).Intersect(drafts[1].Slots.Select(slot => slot.Pilot.Id)).Any() ||
                drafts[0].Slots.Select(slot => slot.Id).Intersect(drafts[1].Slots.Select(slot => slot.Id)).Any()
                ? "Both sides contain the same saved unit or pilot ID. Duplicate a saved army for the opposing side." : null;
        }

        internal void PickFaction(Team side)
        {
            if (catalog == null) return;
            var draft = drafts[(int)side];
            bool restrictToYear = draft.Historical && (!IsSandboxSetup || draft.FactionRestricted);
            if (restrictToYear && (invalidYear || catalog.EraForYear(battle.Year) == null))
            {
                Changed("Set a year covered by the MUL calendar before choosing a faction.");
                return;
            }
            var options = IsSandboxSetup && !restrictToYear ? catalog.BrowserFactions : catalog.HistoricalFactions(draft.Year);
            if (!draft.FactionRestricted) options = options.Concat(SupplementalDatabase.CustomFactions());
            Pick($"Faction · {SideName(side)} · {draft.Year}", options.Prepend(((string)null, "None")), draft.FactionId,
                key => { draft.FactionId = key; Changed(); });
        }

        internal void PickForceOptions(Team team)
        {
            var draft = drafts[(int)team];
            var config = rules();
            var choices = new List<(string, string)> { ("organization", $"Organization · {draft.Groups.Count} groups") };
            if (config.Commands || draft.Commands.Count > 0)
                choices.Add(("command", $"Command abilities · {draft.Commands.Count}/{draft.CommandLimit}"));
            if (config.Support || draft.SupportBudget > 0)
                choices.Add(("support", $"Support · {draft.SpentBsp:0.#}/{draft.SupportBudget} BSP"));
            if (IsSandboxSetup) choices.Add(("limits", "PV and capacity overrides"));
            if (selection[(int)team] != null) choices.Add(("unit", "Selected unit options"));
            Pick(SideName(team) + " force options", choices, null, key =>
            {
                switch (key)
                {
                    case "organization": PickOrganization(draft); break;
                    case "command": PickCommand(draft); break;
                    case "support": PickSupportMenu(team); break;
                    case "unit": PickUnitOptions(team); break;
                    case "limits": PickSandboxForceLimits(draft); break;
                }
            });
        }

        private void PickBattleRules()
        {
            var entries = battleRules?.Invoke().ToArray();
            if (entries == null || entries.Length == 0) return;
            Pick("Shared battle rules", entries.Select((entry, i) => (i.ToString(CultureInfo.InvariantCulture), entry.Label)),
                null, key =>
                {
                    entries[int.Parse(key, CultureInfo.InvariantCulture)].Toggle();
                    Changed();
                });
        }

        private void PickSupportMenu(Team team)
        {
            var draft = drafts[(int)team];
            var config = rules();
            var choices = new List<(string, string)> { ("budget", (draft.Scale == ForceScale.Custom ? "BSP allowance · " : "Scale BSP · ") + draft.SupportBudget) };
            if (config.Support && draft.SpentBsp < draft.SupportBudget)
                choices.Add(("reserve", "Reserve support"));
            if (draft.SpentBsp > 0) choices.Add(("refund", "Refund support"));
            foreach (int i in Enumerable.Range(0, SupportRules.Count).Where(i => draft.Support[i] > 0))
                choices.Add(("item-" + i, $"{draft.Support[i]} × {SupportRules.Profile((BattlefieldSupport)i).Name}"));
            Pick($"Battlefield support · {draft.SpentBsp:0.#}/{draft.SupportBudget} BSP", choices, null, key =>
            {
                if (key == "budget")
                {
                    if (IsSandboxSetup) EditNumber("BSP allowance", draft.SupportBudget, 0, 10000, value =>
                    { draft.SupportBudget = value; Changed(); });
                    else if (draft.Scale == ForceScale.Custom) PickSupportBudget(draft);
                }
                else if (key == "reserve" || key == "refund") PickSupport(draft, key == "reserve");
                else PickSupportMenu(team);
            });
        }

        private void PickCommand(ArmyDraft draft) =>
            Pick("Special Command Abilities", Enum.GetValues(typeof(CommandAbility)).Cast<CommandAbility>()
                .Where(value => value != CommandAbility.RegionalSpecialization)
                .Select(value => (value.ToString(), (draft.Commands.Contains(value) ? "Remove · " : "Add · ") + Readable(value.ToString()))),
                null, key => { draft.ToggleCommand(Enum.Parse<CommandAbility>(key)); Changed(); });

        private void PickSupportBudget(ArmyDraft draft)
        {
            var options = new[] { ("0", "None"), ("5", "Extraction raid · 5"), ("12", "Objective raid · 12"),
                ("20", "Diversionary raid · 20"), ("35", "Planetary assault · 35") };
            Pick("BSP allowance", options, draft.SupportBudget.ToString(CultureInfo.InvariantCulture),
                key => { draft.SupportBudget = int.Parse(key, CultureInfo.InvariantCulture); Changed(); });
        }

        private void PickSupport(ArmyDraft draft, bool increase) =>
            Pick(increase ? "Reserve support" : "Refund support",
                Enumerable.Range(0, SupportRules.Count).Where(i => increase
                    ? !SupplementalDatabase.Disabled(DatabaseOverrides.Kind.BattlefieldSupport, ((BattlefieldSupport)i).ToString())
                    : draft.Support[i] > 0)
                    .Select(i =>
                    {
                        var item = SupportRules.Profile((BattlefieldSupport)i);
                        string name = SupplementalDatabase.DisplayName(DatabaseOverrides.Kind.BattlefieldSupport, ((BattlefieldSupport)i).ToString(), item.Name);
                        return (i.ToString(CultureInfo.InvariantCulture), $"{name} · {item.Cost:0.#} BSP");
                    }).Concat(increase ? SupportPresets() : Enumerable.Empty<(string, string)>()), null, key =>
                {
                    bool changed = draft.ChangeSupport((BattlefieldSupport)int.Parse(key, CultureInfo.InvariantCulture), increase, rules());
                    Changed(changed ? null : "Insufficient BSP or support type disabled.");
                });

        private static IEnumerable<(string, string)> SupportPresets()
        {
            foreach (var (id, name) in SupplementalDatabase.SupportChoices())
                if (Enum.TryParse<BattlefieldSupport>(id, out var kind) &&
                    !SupplementalDatabase.Disabled(DatabaseOverrides.Kind.BattlefieldSupport, id))
                    yield return (((int)kind).ToString(CultureInfo.InvariantCulture),
                        $"{name} · {SupportRules.Profile(kind).Cost:0.#} BSP");
        }

        private void Pick(string heading, IEnumerable<(string Key, string Label)> choices, string current, Action<string> choose)
        {
            ShowHint(null);
            ClosePopup();
            browser.DismissPopup();
            popup = HudChoicePopup.Open(root, width, height, touch, heading, choices, current,
                (key, _) => { ClosePopup(); choose(key); RecordArmy(); }, ClosePopup);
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
            if (IsCampaignRoster)
            {
                string issue = foundCampaign(drafts[0]);
                if (issue != null) Changed(issue);
                else
                {
                    SetNoFocus();
                    ClosePopup();
                    root.gameObject.SetActive(false);
                }
                return;
            }
            if (finishScenarioForces != null) { SaveScenarioForces(); return; }
            if (!CanLaunch())
            {
                Changed("Resolve the force validation issues before starting.");
                return;
            }
            var mission = SelectedMission();
            var setup = BuildSetup(mission);
            if (PrepareMissionMap(setup, out var field, out var sites) is string mapError)
            { Notify(mapError); return; }
            if (mission != null)
            {
                foreach (var side in new[] { Team.Allied, Team.Enemy })
                for (int i = 0; i < setup.Force(side).Support.Count; i++)
                    if (setup.Force(side).Support[i] > 0 && !mission.AllowsSupport(side, (BattlefieldSupport)i))
                    {
                        Notify($"{side} must remove {SupportRules.Profile((BattlefieldSupport)i).Name} for {mission.Title}.");
                        return;
                    }
            }
            if (mission != null) { OpenMissionBriefing(setup, field, sites, confirmLaunch: true); return; }
            StartPreparedBattle(setup);
        }

        private void StartPreparedBattle(ArmyBattleSetup setup)
        {
            if (!start(setup))
            {
                Changed("Wait for the current battle animation to finish.");
                return;
            }
            SaveTacticalDraft();
            SetNoFocus();
            ClosePopup();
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
            if (invalidBudget) issues.Insert(0, "Enter a nonnegative whole-number PV limit or leave it empty.");
            if (invalidCapacity) issues.Insert(0, "Enter capacity in whole or half units, or leave it empty.");
            if (invalidYear && battle.Historical) issues.Insert(0, "Enter a valid battle year.");
            if (match != null) issues.Add(match);
            if (catalog == null) issues.Add("Local schema v3 catalog unavailable. Launch with -unit-catalog.");
            return issues;
        }

        private bool CanLaunch()
        {
            var config = rules();
            string match = MatchBlock() ?? TacticalPopulationBlock();
            return Blockers(0, config, match).Count == 0 && Blockers(1, config, match).Count == 0;
        }

        private void Refresh(Team? reset = null)
        {
            var config = rules();
            string match = IsCampaignRoster ? null : MatchBlock() ?? TacticalPopulationBlock();
            bool ready = true;
            for (int i = 0; i < columns.Length; i++)
            {
                var draft = drafts[i];
                (draft.Year, draft.Budget, draft.Historical, draft.AllowSandboxPvOverage) = battle;
                (draft.Scale, draft.CustomCapacity, draft.MapOverride, draft.ScaleSupportEnabled) =
                    (scale, customCapacity, playtestMap?.Size ?? mapOverride, config.Support);
                if (IsSandboxSetup)
                {
                    draft.CustomBudget = draft.SandboxPvOverride ?? battle.Budget;
                    draft.CustomCapacity = draft.SandboxCapacityOverride ?? customCapacity;
                    draft.FactionRestriction = sandboxRestrictions.Faction;
                    draft.PvRestriction = sandboxRestrictions.Pv;
                    draft.CapacityRestriction = sandboxRestrictions.Capacity;
                }
                else if (IsCampaignRoster)
                {
                    CampaignCreation.ConfigureRoster(draft, campaignStart);
                    if (i == 1) continue;
                }
                else
                {
                    draft.FactionRestriction = draft.PvRestriction = draft.CapacityRestriction = null;
                }
                var blockers = IsCampaignRoster ? CampaignCreation.RosterBlocks(draft).ToList() : Blockers(i, config, match);
                var notices = new List<string>();
                if (draft.PvLimitWaived && draft.PvOverage > 0)
                    notices.Add($"{draft.PvOverage} PV above target. Sandbox deployment allowed.");
                if (draft.Advisor() is string advice) notices.Add(advice);
                columns[i].Bind(draft, selection[i], config.Pilots, reset == (Team)i, armyNames[i],
                    FactionName(draft), catalog != null, blockers, notices);
                ready &= blockers.Count == 0;
            }
            launch.interactable = finishScenarioForces != null ? !invalidBudget && !invalidYear && !invalidCapacity : ready;
            browser.SetBattleScope(battle.Historical, invalidYear ? null : battle.Year, drafts[0], drafts[1]);
            if (IsCampaignRoster)
            {
                var commander = drafts[0].Slots.FirstOrDefault(slot => slot.Officer == ArmyOfficer.Commander);
                Caption(campaignCommander, commander == null ? "Choose commander" : "Commander · " + commander.Pilot.Name);
                campaignCommander.interactable = drafts[0].Slots.Count != 0;
            }
            Caption(mode, battle.Historical ? "Historical selection" : "Unrestricted sandbox");
            Caption(budgetPolicy, scale != ForceScale.Custom ? "Track PV enforced" : !battle.Budget.HasValue ? "PV unlimited" :
                !battle.Historical && battle.AllowSandboxPvOverage ? "PV planning target" : "PV limit enforced");
            budgetPolicy.interactable = scale == ForceScale.Custom && !battle.Historical && battle.Budget.HasValue;
            if (IsSandboxSetup) Caption(mode, "Restrictions");
            RefreshTacticalCaption();
            RefreshScale();
            RecordArmy();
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
            if (string.IsNullOrEmpty(draft.FactionId)) return "Choose faction";
            string name = draft.OriginLabel(draft.FactionId);
            return draft.HistorySetupBlock() != null
                ? "Unavailable · " + name : name;
        }

        private static string OrganizationName(ArmyOrganization kind) => kind switch
        {
            ArmyOrganization.Lance => "Lance (4)",
            ArmyOrganization.MechStar => "’Mech Star (5)",
            ArmyOrganization.LevelII => "Level II (6)",
            ArmyOrganization.Custom => "Custom groups",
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
