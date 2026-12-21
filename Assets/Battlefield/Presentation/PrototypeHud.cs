using TMPro;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.HudIcons;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        internal static Color Amber => HudWidgets.Amber;
        private enum Drawer { None, Main, Roster, Log, Objectives, Menu, LeaveBattle, Scenarios, Information, Explanation, BattleSaves, Editors, Settings, Display, Visual, Audio, Camera, Gameplay, Controls, SettingsReset, Credits, ExitConfirm }

        private readonly List<RectTransform> blocking = new();
        private readonly List<CombatHistoryEntry> events = new();
        private readonly HudText recentLog, floatingAttack;
        private int recentLogOffset;
        private readonly List<string> detailedDockLines = new();
        private readonly List<string> compactDockEntries = new();
        private int DockLogCount => detailedCombatLog ? detailedDockLines.Count : compactDockEntries.Count;
        private bool logExpanded;
        private float recentLogHeight;
        private readonly Button logToggle;
        private readonly RawImage logChevron;
        private readonly HudHint logToggleHint;
        private const float CombatLogFontSize = 12.75f;
        private const float TextLineSpacing = 2f;
        internal const float ButtonScale = 0.8f;
        private const float DockMargin = 10;
        private const float DockGap = 4;
        private readonly List<RectTransform> drawerRows = new();
        private readonly RectTransform canvasRect, turnPanel, terrain, drawer, drawerHeader, drawerScroll, drawerContent, hint;
        private readonly HudIconGraphic phaseIcon;
        private readonly HudHint passHint;
        private readonly HudText turnText, inspection, drawerTitle, hintText;
        private readonly AttackPreviewPanel shot;
        private RectTransform support;
        private HudText supportText;
        private Button supportTag, supportNarc, supportArtillery, supportProbe, supportHoming, supportGuide, modeEcm, modeEccm, modeSplit;
        private Button artilleryAmmoChoice, splitFireAction, linkedFireAction, deliberateHeatAction, stealthAction;
        private Button[] specialButtons, inspectionButtons;
        private RectTransform specialRow;
        private bool specialExpanded;
        private int specialCount;
        private UnitState specialOwner;
        private RectTransform battleEnd;
        private HudText battleEndLabel;
        private readonly Button closeDrawer, phaseAction, menuButton;
        private BattleTurn turn;
        private BattleActionBar actions;
        private RectTransform actionBarRect;
        private Func<string> speedLabel;
        private Func<AttackMethod> nextAttackMethod;
        private Action cycleAttackMethod;
        private Func<bool> nextAlternateAmmunition;
        private Action toggleAlternateAmmunition, showAmmunitionFixture;
        private Func<bool> nextPilotAbilities;
        private Action togglePilotAbilities, showPilotFixture;
        private Action changeSpeed;
        private readonly CanvasScaler scaler;
        private readonly Canvas canvas;
        private readonly TacticalUnitCard card;
        private readonly Action<MapSize> showMap;
        private readonly Action<int> showElevationTest;
        private readonly Action<UnitPiece> select, focus;
        private IReadOnlyList<UnitPiece> pieces = Array.Empty<UnitPiece>();
        private Drawer open;
        private string explanation, lastHover, lastSelection;
        private Action showGroundFixture, showAirSupportFixture, showOptionalFixture, showRulesFollowup, showComplianceFixture;
        private Action showHistoricalCatalog, showUnrestrictedCatalog;
        private LocalUnitDatabase browserCatalog;
        private UnitBrowser unitBrowser;
        private Func<OptionalBattleRules> nextOptionalRules;
        private Action<OptionalBattleRules> toggleOptionalRule;
        private static readonly (OptionalBattleRules Flag, string Name)[] optionalRules =
        {
            (OptionalBattleRules.HullDown, "Hull down"),
            (OptionalBattleRules.PlantedFields, "Planted fields"),
            (OptionalBattleRules.ExtremeDepth, "Extreme water depth"),
            (OptionalBattleRules.HitTheDeck, "Hit the deck"),
            (OptionalBattleRules.DiggingIn, "Digging in"),
            (OptionalBattleRules.ExpandedRanges, "Expanded ground ranges"),
            (OptionalBattleRules.Minefields, "Minefields"),
            (OptionalBattleRules.PavedBonus, "Paved route bonus"),
            (OptionalBattleRules.DeliberateHeat, "Deliberate overheating"),
            (OptionalBattleRules.ActiveStealth, "Active stealth"),
            (OptionalBattleRules.PointDefense, "Point defense"),
            (OptionalBattleRules.AdvancedTerrain, "Advanced terrain"),
            (OptionalBattleRules.Skidding, "Skidding"),
            (OptionalBattleRules.ForcedWithdrawal, "Forced withdrawal"),
            (OptionalBattleRules.Morale, "Morale"),
            (OptionalBattleRules.SpecialCommand, "Special command abilities")
        };

        internal void ConfigureComplianceFixture(Action scenario) => showComplianceFixture = scenario;
        internal void ConfigureCatalogFixtures(Action historical, Action unrestricted) =>
            (showHistoricalCatalog, showUnrestrictedCatalog) = (historical, unrestricted);
        internal void ConfigureOptionalRules(Func<OptionalBattleRules> current, Action<OptionalBattleRules> toggle, Action scenario, Action followup) =>
            (nextOptionalRules, toggleOptionalRule, showOptionalFixture, showRulesFollowup) = (current, toggle, scenario, followup);
        private float userScale, touch, width, height, drawerWidth, drawerCursor;
        private int screenWidth, screenHeight;
        private float screenDpi;
        private RectTransform flightBar;
        private Button flightDown, flightUp;
        private HudText flightCaption;
        private static readonly string[] EffectiveWeaponCodes = { "REAR", "FLK", "LRM", "SRM", "TUR", "TOR", "HT", "IF", "AC" };
        private const string LegacyScaleSetting = "AlphaStrike.TacticalUiScale";
        private const string ScaleSetting = "AlphaStrike.HudScale";
        private const float ReferenceHudScale = 0.8f;
        private const float MinHudScale = 1;
        private const float MaxHudScale = 1.625f;
        private const float HudScaleStep = 0.125f;

        private PrototypeHud(Transform parent, Action<MapSize> showMap, Action<UnitPiece> select, Action<UnitPiece> focus, Action<int> showElevationTest, Action advanceTurn, Action<bool> combatAction, Action cancelTarget, Action<int> changeOverheat, Action<int> cycleWeapon,
            Action heatRolls, Action flakRolls, Action togglePilot)
        {
            this.showMap = showMap;
            this.showElevationTest = showElevationTest;
            this.select = select;
            this.focus = focus;
            if (EventSystem.current == null)
            {
                var inputs = new GameObject("Battlefield input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                inputs.transform.SetParent(parent, false);
            }
            var obj = new GameObject("Battlefield HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            obj.transform.SetParent(parent, false);
            canvas = obj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvasRect = (RectTransform)obj.transform;
            scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            userScale = ReadHudScale();

            turnPanel = HudWidgets.Rect(canvasRect, "Battle status");
            HudWidgets.Anchor(turnPanel, 1, 0);
            logToggle = HudWidgets.Button(turnPanel, "Toggle combat log", "", ToggleCombatLog, label: false);
            logToggle.transition = Selectable.Transition.None;
            logToggle.targetGraphic.color = HudWidgets.Title;
            blocking.Add((RectTransform)logToggle.transform);
            turnText = HudWidgets.Label(logToggle.transform, "Turn and phase", "Turn 1 / Movement", 15);
            turnText.textWrappingMode = TextWrappingModes.NoWrap;
            HudWidgets.Fill(turnText.rectTransform, 5);
            turnText.rectTransform.offsetMax = new Vector2(-24, -5);
            logChevron = HudWidgets.Lucide(logToggle.transform, "chevron-right");
            HudWidgets.Anchor(logChevron.rectTransform, 1, 0.5f);
            logChevron.rectTransform.sizeDelta = new Vector2(14, 14);
            logChevron.rectTransform.anchoredPosition = new Vector2(-9, 0);
            logToggleHint = logToggle.gameObject.AddComponent<HudHint>();
            logToggleHint.Show = ShowHint;
            phaseAction = HudWidgets.Button(canvasRect, "Phase action", "", advanceTurn, label: false);
            HudWidgets.Anchor((RectTransform)phaseAction.transform, 1, 0);
            blocking.Add((RectTransform)phaseAction.transform);
            phaseIcon = HudIconGraphic.Create(phaseAction.transform, HudIcon.Movement);
            passHint = phaseAction.gameObject.AddComponent<HudHint>();
            passHint.Show = ShowHint;
            menuButton = HudWidgets.Button(canvasRect, "Menu", "", () => Toggle(Drawer.Menu), label: false);
            HudWidgets.Anchor((RectTransform)menuButton.transform, 1, 1);
            blocking.Add((RectTransform)menuButton.transform);
            BattleActionBar.CreateIcon(menuButton.transform, BattleAction.Menu).color = Color.white;
            var menuHint = menuButton.gameObject.AddComponent<HudHint>();
            menuHint.Show = ShowHint;
            menuHint.Explanation = "Menu";
            terrain = Panel("Terrain inspector");
            inspection = HudWidgets.Label(terrain, "Terrain readout", "", 14);
            HudWidgets.Fill(inspection.rectTransform, 6);
            terrain.gameObject.SetActive(false);
            shot = new AttackPreviewPanel(Panel("Attack preview"), ShowHint, () => combatAction(false),
                cancelTarget, changeOverheat, cycleWeapon, heatRolls, flakRolls, togglePilot);

            card = new TacticalUnitCard(canvasRect, () => Toggle(Drawer.Information), ShowHint, ShowExplanation);
            blocking.Add(card.Root);
            hint = HudWidgets.Rect(canvasRect, "Tooltip");
            HudWidgets.Anchor(hint, 0.5f, 1);
            HudWidgets.Surface(hint, HudWidgets.Background).raycastTarget = false;
            hintText = HudWidgets.Label(hint, "Explanation", "", 14);
            HudWidgets.Fill(hintText.rectTransform, 7);
            hint.gameObject.SetActive(false);

            recentLog = PassiveOverlay("Recent combat log", 0.78f);
            ((RectTransform)recentLog.transform.parent).SetParent(turnPanel, false);
            FormatCombatLog(recentLog);
            recentLog.textWrappingMode = TextWrappingModes.Normal;
            recentLog.overflowMode = TextOverflowModes.Truncate;
            UpdateLogExpansion();
            floatingAttack = PassiveOverlay("Floating attack preview", 0.93f);
            floatingAttack.textWrappingMode = TextWrappingModes.NoWrap;

            drawer = Panel("Tactical drawer");
            HudWidgets.Anchor(drawer, 1, 1);
            drawerHeader = HudWidgets.Rect(drawer, "Drawer title bar");
            HudWidgets.Surface(drawerHeader, HudWidgets.Title);
            drawerTitle = HudWidgets.Label(drawerHeader, "Drawer title", "", 17);
            closeDrawer = HudWidgets.Button(drawer, "Close drawer", "Close", () => CloseOpenDrawer());
            drawerScroll = HudWidgets.Scroll(drawer, "Drawer scroll", out drawerContent);
            drawer.gameObject.SetActive(false);
            UpdateLayout();
        }

        internal static PrototypeHud Create(Transform parent, Action<MapSize> showMap, Action<UnitPiece> select,
            Action<UnitPiece> focus, Action<int> showElevationTest, Action advanceTurn, Action<bool> combatAction, Action cancelTarget, Action<int> changeOverheat,
            Action<int> cycleWeapon, Action heatRolls, Action flakRolls, Action togglePilot) =>
            new PrototypeHud(parent, showMap, select, focus, showElevationTest, advanceTurn, combatAction,
                cancelTarget, changeOverheat, cycleWeapon, heatRolls, flakRolls, togglePilot);

        internal void UpdateLayout()
        {
            if (screenWidth == Screen.width && screenHeight == Screen.height && Mathf.Approximately(screenDpi, Screen.dpi))
                return;
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            screenDpi = Screen.dpi;
            float scale = Mathf.Max(0.4f, Mathf.Min(screenWidth / 1280f, screenHeight / 720f) * (ReferenceHudScale * userScale));
            // CanvasScaler applies its value on Update. Measure this layout at the new scale now.
            canvas.scaleFactor = scaler.scaleFactor = scale;
            width = screenWidth / scale;
            height = screenHeight / scale;
            LayoutMainMenu();
            float target = 48 * ButtonScale;
            touch = Mathf.Max(target, target * Mathf.Max(1, screenDpi / 160f) / scale);
            mapEditorView?.Layout(width, height, touch);
            HudWidgets.Place(terrain, 10, 8, Mathf.Min(300, width * 0.42f), 30);
            HudWidgets.Place((RectTransform)menuButton.transform, -10, 8, touch, touch);
            HudWidgets.Place(hint, 0, 8, Mathf.Min(440, width * 0.54f), 54);
            LayoutCard();

            drawerWidth = Mathf.Min(390, width * 0.57f);
            LayoutDrawer();
            HudWidgets.Place(drawerHeader, 0, 0, drawerWidth, touch + 8);
            HudWidgets.Place(drawerTitle.rectTransform, 10, 0, drawerWidth - touch - 30, touch + 8);
            HudWidgets.Place((RectTransform)closeDrawer.transform, drawerWidth - touch - 16, 4, touch + 9.6f, touch);
            actions?.Layout(touch);
            PositionActions();
            if (support != null) LayoutSupport();
            LayoutSplitDraft();
            LayoutBsp();
            LayoutReaction();
            LayoutEnvironment();
            LayoutShot();
            if (HasOpenDrawer) DrawDrawer(keepLogScroll: true);
            if (HasOpenUnitBrowser) unitBrowser.Layout(width, height, touch);
            if (HasOpenArmyBuilder) armyBuilder.Layout(width, height, touch);
        }

        internal bool HasOpenDrawer => open is not (Drawer.None or Drawer.Main);
        internal bool HasOpenUnitBrowser => unitBrowser?.IsOpen == true;
        internal void ConfigureUnitBrowser(LocalUnitDatabase database) => browserCatalog = database;

        internal void OpenUnitBrowser()
        {
            SetDrawer(Drawer.None);
            ShowHint(null);
            unitBrowser ??= new UnitBrowser(canvasRect, browserCatalog, () =>
            {
                unitBrowser.Close();
                OpenMainMenu();
            });
            unitBrowser.Open(width, height, touch);
        }

        internal void UpdateUnitBrowser(bool escape)
        {
            unitBrowser.Tick();
            if (escape && !unitBrowser.DismissPopup())
            {
                unitBrowser.Close();
                OpenMainMenu();
            }
        }

        internal bool Contains(Vector2 position)
        {
            if (HasMainMenu || HasOpenDatabaseEditor || HasOpenUnitBrowser || HasOpenArmyBuilder) return true;
            foreach (var rect in blocking)
                if (rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, position))
                    return true;
            return false;
        }

        internal bool IsOverShot(Vector2 position) =>
            shot.Root.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(shot.Root, position);

        internal void SetRoster(IReadOnlyList<UnitPiece> units, bool resetLog = true)
        {
            pieces = units;
            if (resetLog)
            {
                events.Clear();
                detailedDockLines.Clear();
                compactDockEntries.Clear();
                recentLogOffset = 0;
                logExpanded = false;
                UpdateLogExpansion();
            }
            if (open == Drawer.Information || open == Drawer.Explanation) SetDrawer(Drawer.None);
            else if (open == Drawer.Roster || open == Drawer.Log) DrawDrawer();
        }

        internal void ShowUnit(UnitState state)
        {
            ShowHint(null);
            card.Bind(state);
            UpdatePhaseControl();
            LayoutCard();
            if (state == null && open == Drawer.Information) SetDrawer(Drawer.None);
            else if (open == Drawer.Information || open == Drawer.Roster) DrawDrawer();
        }

        internal void RecordEvent(string message) => RecordBattleEvent(message, null);

        internal void RecordBattleEvent(string message, AttackResult result, string detail = null) =>
            RecordHistory(CombatHistoryEntry.From(message, result, detail));

        private void RecordHistory(CombatHistoryEntry entry)
        {
            events.Add(entry);
            var lines = entry.Detailed.Split('\n');
            detailedDockLines.AddRange(lines);
            if (entry.Compact.Length > 0) compactDockEntries.Add(entry.Compact);
            if (!detailedCombatLog && entry.Compact.Length == 0) return;
            if (recentLogOffset > 0) recentLogOffset += detailedCombatLog ? lines.Length : entry.Compact.Length > 0 ? 1 : 0;
            UpdateRecentLog();
            if (open == Drawer.Log) DrawDrawer(keepLogScroll: true);
        }

        internal void ShowTurn(BattleTurn value)
        {
            turn = value;
            if (card.State != null && !card.State.IsDestroyed) card.Bind(card.State);
            UpdatePhaseControl();
            UpdateMissionPanel();
            if (open == Drawer.Roster || open == Drawer.Information) DrawDrawer();
        }

        internal void CreateActions(Func<BattleAction, string> reason, Func<BattleAction, bool> execute,
            Func<BattleAction, bool> selectedAction, Func<string> speed, Action cycleSpeed)
        {
            actionBarRect = Panel("Battle actions");
            actions = new BattleActionBar(actionBarRect, reason, execute, selectedAction, ShowHint, ShowExplanation, ToggleSpecialActions);
            actions.Layout(touch);
            PositionActions();
            speedLabel = speed;
            changeSpeed = cycleSpeed;
        }

        internal void ConfigureAttackMethod(Func<AttackMethod> nextMethod, Action cycleMethod)
        {
            nextAttackMethod = nextMethod;
            cycleAttackMethod = cycleMethod;
        }

        internal void ConfigureAlternateAmmunition(Func<bool> enabled, Action toggle, Action testFixture)
        {
            nextAlternateAmmunition = enabled;
            toggleAlternateAmmunition = toggle;
            showAmmunitionFixture = testFixture;
        }

        internal void ConfigurePilotAbilities(Func<bool> enabled, Action toggle, Action testFixture)
        {
            nextPilotAbilities = enabled;
            togglePilotAbilities = toggle;
            showPilotFixture = testFixture;
        }

        private static string MethodLabel(AttackMethod method) => method switch
        {
            AttackMethod.MultipleAttackRolls => "MAR",
            AttackMethod.DualFactor => "Dual-Factor",
            _ => "Standard"
        };

        internal void RefreshActions()
        {
            var unit = card.State;
            var profile = unit?.Definition.Profile;
            bool antiMech = profile?.AllowsPhysical(PhysicalAttackIntent.AntiMech) == true;
            bool ground = profile?.IsInfantry != true || unit.GroundMove > 0;
            bool jump = unit?.JumpMove > 0;
            if (turn != null) actions?.Refresh(turn.Phase, jump,
                unit != null && !unit.Airborne && !unit.UsedVtolMovement &&
                (antiMech || profile?.AllowsPhysical(PhysicalAttackIntent.Standard) == true || profile?.AllowsPhysical(PhysicalAttackIntent.Mel) == true),
                turn.CanMove(unit) || turn.IsCombatAttacker(unit) || turn.Mission?.AnyScan(unit) == true ||
                    turn.DismountCarrier == unit && unit != null || HasSpecialActions, ground,
                profile?.AllowsPhysical(PhysicalAttackIntent.Charge) == true, jump && profile?.AllowsPhysical(PhysicalAttackIntent.Dfa) == true, antiMech);
            PositionActions();
        }
        internal bool PressAction(int number) => actions?.Press(number) == true;

        private void UpdatePhaseControl()
        {
            if (turn == null) return;
            string active = turn.ActiveTeam is { } side ? $" · {side}" : "";
            turnText.text = $"Turn {turn.Number} / {turn.Phase}{active}";
            phaseIcon.Icon = turn.Phase switch
            {
                TurnPhase.Initiative => HudIcon.Initiative,
                TurnPhase.Movement => HudIcon.Movement,
                TurnPhase.Combat => HudIcon.Combat,
                _ => HudIcon.End
            };
            phaseAction.interactable = turn.Conclusion == BattleConclusion.Ongoing && turn.PendingCombatReaction == null && turn.PendingCommandChoice == null &&
                !turn.SupportSetupTeam.HasValue && !turn.SupportDefender.HasValue &&
                (turn.Phase != TurnPhase.Movement || turn.CanPassMovementSide);
            phaseIcon.color = phaseAction.interactable ? Amber : new Color(1, 1, 1, 0.38f);
            passHint.Explanation = turn.Phase switch
            {
                TurnPhase.Initiative => "Roll initiative",
                TurnPhase.Movement => "Pass remaining movement for this side",
                TurnPhase.Combat => "Pass side",
                _ => turn.End switch { EndStep.CombatEffects => "Apply combat effects", EndStep.Heat => "Resolve heat", _ => "Next turn" }
            };
            if (turn.Phase != TurnPhase.Combat) specialExpanded = false;
            RefreshActions();
        }

        internal void RecordMovement(UnitState unit, Hex from, int edges, int? flightCost = null)
        {
            var (fc, fr) = from.ToOffset();
            var (tc, tr) = unit.Position.ToOffset();
            string movement = flightCost.HasValue ? $"({fc},{fr}) → ({tc},{tr})  /  {edges} horizontal  /  {flightCost}″" :
                edges == 0 ? $"held ({fc},{fr})" : $"({fc},{fr}) → ({tc},{tr})  /  {edges} hex steps";
            string level = unit.Definition.Profile?.IsVtol == true ? unit.Altitude is { } altitude ? $"  /  Level {altitude}" : "  /  Landed" : "";
            string facing = unit.Definition.Profile?.HasFacing == false ? "" : $"  /  {unit.Facing}";
            var full = $"{unit.Definition.DisplayName} · {unit.Team}\n{unit.Movement}  /  {movement}{facing}{level}";
            var compact = $"{unit.Definition.DisplayName} {Mark(unit.Movement == MovementMode.Standstill ? HudIcon.Hold : HudIcon.Movement)} {movement}{facing}{level}";
            RecordHistory(new CombatHistoryEntry(full, compact));
        }

        internal void ShowShot(string target, AttackPreview? preview, bool canConfirm = true, int overheat = 0,
            int maxOverheat = 0, int legalModes = 0, bool canCycle = false, bool canAllocate = false, bool humanTroAvailable = false)
        {
            if (preview is not { } p)
            {
                shot.Root.gameObject.SetActive(false);
                LayoutEnvironment();
                return;
            }
            var outcome = p.Outcome(turn.Method);
            bool standard = turn.Method == AttackMethod.Standard;
            bool showHitChance = standard || p.HeatOnly || p.MagneticPulse;
            string damage = standard
                ? p.Damage.Minimal ? $"{p.MinimumDamageOnHit}–{p.MaximumDamage} (0*)" : p.MaximumDamage.ToString()
                : DamageRange(outcome.MinimumDamage, outcome.MaximumDamage);
            var notes = new List<string>();
            if (!standard)
            {
                notes.Add($"{p.PointHitChance:P1} per ordinary roll");
                if (p.Allocation.SpecialAmmunition > 0)
                    notes.Add($"{p.Allocation.SpecialAmmunition} ammo {(p.Allocation.SpecialAmmunition == 1 ? "roll" : "rolls")} at {p.AmmunitionPointChance:P1}");
            }
            if (p.Legal && p.FlakAvailable)
            {
                damage = DamageRange(outcome.MinimumDamage, outcome.MaximumDamage);
                notes.Add(standard ? $"FLK {p.FlakRating} on near miss · {outcome.DamageChance:P1} damage chance"
                    : $"FLK {p.Allocation.Flak} rolls · {p.FlakPointChance:P1} per FLK point");
                notes.Add($"Avg {outcome.ExpectedDamage:0.00} damage");
            }
            if (p.UsesSwarm)
            {
                string payload = standard ? "LRM damage per redirect" : "1 point per redirect";
                if (p.SwarmTargets == 0) notes.Add("Swarm: no legal alternate targets");
                else
                {
                    string friendly = p.SwarmFriendlyTargets == 0 ? "" : $", {p.SwarmFriendlyTargets} friendly";
                    notes.Add($"Swarm: {p.SwarmHitChanceOnMiss:P1} redirect hit chance per eligible miss · " +
                        $"{p.SwarmTargets} alternate targets{friendly} · {payload}");
                }
            }
            if (p.NetworkRange is { } network) notes.Add($"C3 range modifier: {network}");
            if (p.RangeObserver is { } observer) notes.Add($"Sensor LOS: {observer.Definition.DisplayName}");
            if (p.BeforeHullDown is { } upright) notes.Add($"Hull down: {upright} → {p.Damage}");
            if (p.ExpandedRangeBase is { } longDamage) notes.Add($"{p.Range}: Long {longDamage} → {p.Damage}");
            if (p.EnvironmentModifier != 0) notes.Add($"Environment {p.EnvironmentModifier:+0;-0} TN");
            if (p.Spotter != null) notes.Add($"Spotter: {p.Spotter.Definition.Profile.Variant} ({p.IndirectModifier:+0;-0;0} TN)");
            if (p.Spotterless) notes.Add("Oblique Attacker: no spotter (+2 TN)");
            if (p.SpottingPenalty != 0) notes.Add($"Spotting {p.SpottingPenalty:+0;-0;0} TN");
            if (p.Secondary != 0) notes.Add($"Secondary target {p.Secondary:+0;-0;0} TN");
            if (p.AmmunitionTolerance > 0) notes.Add($"Miss by {p.AmmunitionTolerance} still hits");
            if (p.MagneticPulse) notes.Add("On hit: +1 weapon TN next turn");
            if (p.CommandModifier != 0) notes.Add($"Command {p.CommandModifier:+0;-0} TN");
            if (p.PilotDamageBonus > 0) notes.Add($"SPA damage +{p.PilotDamageBonus}");
            if (p.Marksman) notes.Add("Marksman: half damage, critical check at margin 3+");
            if (p.Sharpshooter) notes.Add("Sharpshooter: critical check at margin 3+");
            if (p.NarcBonus) notes.Add("Narc +1 damage");
            if (p.MaximumHeat > 0) notes.Add($"{Mark(HudIcon.Heat)} up to {p.MaximumHeat}");
            if (p.DefensiveEffects.Length > 0) notes.Add($"Defense {p.DefensiveEffects}");
            if (!p.Legal) notes.Insert(0, p.Reason);

            string targetHint = "Target modifier";
            if (p.AirborneTarget) targetHint += " · Airborne +1";
            if (p.Stealth > 0) targetHint += $" · STL +{p.Stealth}";
            shot.SetReadout(target, DistanceLabel(p.Distance, p.Range.ToString()), $"{Mark(HudIcon.Dice)} {p.Number}+",
                $"{(showHitChance ? p.HitChance(turn.Method) : outcome.DamageChance):P1}", $"{Mark(HudIcon.Damage)} {damage}",
                string.Join(" · ", notes), canConfirm && p.Legal,
                new int?[] { p.Skill, p.Attacker, p.Target, p.DistanceModifier, p.Woods, p.Cover, p.Water },
                targetHint, showHitChance ? "Chance to hit" : "Chance to deal damage");
            shot.SetOverheat(overheat, maxOverheat);
            shot.SetMode(WeaponLabel(p.Mode), legalModes, canCycle);
            bool allocation = canAllocate && !standard;
            bool inferno = canAllocate && p.InfernoConversionLimit > 0;
            shot.SetAllocations(inferno || allocation && (p.HeatRating.Points > 0 || p.HeatRating.Minimal) && !p.HeatOnly,
                inferno ? p.InfernoConversion : p.Allocation.Heat, allocation && p.FlakRating.Points > 0, p.Allocation.Flak, inferno);
            shot.SetPilotChoice(humanTroAvailable ? (p.HumanTro ? "Human TRO · armed" : "Human TRO · ready") : null, p.HumanTro,
                "Once per scenario. Declare before rolling. A hit grants an additional critical check.");
            LayoutShot();
        }

        private static string DistanceLabel(int distance, string range) =>
            $"{distance} hex{(distance == 1 ? "" : "es")} · {range}";

        internal void Inspect(string hover, string selection)
        {
            if (lastHover == hover && lastSelection == selection) return;
            lastHover = hover;
            lastSelection = selection;
            UpdateTerrain();
        }

        private void UpdateTerrain()
        {
            string label = lastHover ?? lastSelection;
            terrain.gameObject.SetActive(label != null);
            inspection.text = label ?? "";
        }

        internal static bool UsesTouchSlots => Application.isMobilePlatform || UnityEngine.InputSystem.Touchscreen.current != null;

        private void LayoutCard()
        {
            card.Layout(Mathf.Min(257, width * 0.28f), touch);
            float logWidth = Mathf.Clamp(width * 0.26f, 188, 320);
            HudWidgets.Place(turnPanel, -DockMargin - DockGap - touch, -DockMargin, logWidth, touch);
            HudWidgets.Place((RectTransform)phaseAction.transform, -DockMargin, -DockMargin, touch, touch);
            HudWidgets.Place((RectTransform)logToggle.transform, 0, 0, logWidth, touch);
            if (logExpanded) UpdateRecentLog();
            PositionActions();
        }
        private HudText PassiveOverlay(string name, float opacity)
        {
            var rect = HudWidgets.Rect(canvasRect, name);
            var color = HudWidgets.Graphite;
            color.a = opacity;
            HudWidgets.Surface(rect, color).raycastTarget = false;
            var label = IconText(rect, name + " text", "", 13, name == "Recent combat log" ? "Recent events in chronological order" : null);
            HudWidgets.Fill(label.rectTransform, 7);
            rect.gameObject.SetActive(false);
            return label;
        }

        internal bool ScrollRecentLog(Vector2 pointer, float wheel)
        {
            var rect = (RectTransform)recentLog.transform.parent;
            if (!rect.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(rect, pointer))
                return false;
            int offset = Mathf.Clamp(recentLogOffset + (wheel > 0 ? 1 : -1), 0, Mathf.Max(0, DockLogCount - 1));
            if (offset != recentLogOffset)
            {
                recentLogOffset = offset;
                UpdateRecentLog();
            }
            return true;
        }

        private void ToggleCombatLog()
        {
            logExpanded = !logExpanded;
            UpdateLogExpansion();
        }

        private void UpdateLogExpansion()
        {
            recentLog.transform.parent.gameObject.SetActive(logExpanded);
            logChevron.rectTransform.localRotation = Quaternion.Euler(0, 0, logExpanded ? -90 : 90);
            logToggleHint.Explanation = logExpanded ? "Collapse combat log" : "Expand combat log";
            if (logExpanded) UpdateRecentLog();
            else recentLogHeight = 0;
            if (open != Drawer.None) LayoutDrawer();
        }

        private void UpdateRecentLog()
        {
            if (!logExpanded) return;
            var rect = (RectTransform)recentLog.transform.parent;
            float logWidth = turnPanel.rect.width;
            recentLogHeight = Mathf.Max(0, TacticalUnitCard.Height - turnPanel.rect.height - DockGap);
            HudWidgets.Place(rect, 0, -recentLogHeight - DockGap, logWidth, recentLogHeight);
            float available = recentLog.rectTransform.rect.height;
            int end = DockLogCount - recentLogOffset;
            string visible = "";
            for (int i = end - 1; i >= 0; i--)
            {
                string entry = detailedCombatLog ? detailedDockLines[i] : compactDockEntries[i];
                string candidate = visible.Length == 0 ? entry : entry + "\n" + visible;
                recentLog.text = candidate;
                if (visible.Length > 0 && recentLog.preferredHeight > available) break;
                visible = candidate;
            }
            recentLog.text = visible;
        }

        private static void FormatCombatLog(HudText text)
        {
            text.fontSize = CombatLogFontSize;
            text.fontStyle = FontStyles.Normal;
            text.lineSpacing = TextLineSpacing;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.enableAutoSizing = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.color = Color.white;
        }

        private HudText IconText(Transform parent, string name, string value, int size, string explanation = null)
        {
            var label = HudWidgets.Label(parent, name, value, size);
            label.ShowHint = explanation == null ? null : ShowHint;
            label.DefaultHint = explanation;
            label.raycastTarget = explanation != null;
            return label;
        }

        private Button IconButton(Transform parent, string name, HudIcon icon, Action click, string explanation = null)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            HudIconGraphic.Create(button.transform, icon);
            HintControl(button, explanation ?? name);
            return button;
        }

        private void HintControl(Button button, string explanation)
        {
            var hint = button.gameObject.AddComponent<HudHint>();
            hint.Show = ShowHint;
            hint.Explanation = explanation;
        }

        private static string WeaponLabel(WeaponMode mode) => mode switch
        {
            WeaponMode.Direct => "Direct fire",
            WeaponMode.Indirect => "Indirect fire",
            WeaponMode.Autocannon => "AC",
            WeaponMode.LongRangeMissiles => "LRM",
            WeaponMode.ShortRangeMissiles => "SRM",
            WeaponMode.Precision => "Precision AC",
            WeaponMode.LrmHeatSeeker => "Heat-seeker LRM",
            WeaponMode.SrmHeatSeeker => "Heat-seeker SRM",
            WeaponMode.SemiGuidedLrm => "Semi-guided LRM",
            WeaponMode.SemiGuidedIndirect => "Semi-guided IF",
            WeaponMode.ArmorPiercing => "Armor-piercing AC",
            WeaponMode.AcFlak => "Flak AC",
            WeaponMode.AcFlechette => "Flechette AC",
            WeaponMode.AcTracer => "Tracer AC",
            WeaponMode.Tracer => "Tracer weapons",
            WeaponMode.SwarmWeapons => "Swarm weapons",
            WeaponMode.SwarmLrm => "Swarm LRM",
            WeaponMode.SwarmIWeapons => "Swarm-I weapons",
            WeaponMode.SwarmILrm => "Swarm-I LRM",
            WeaponMode.LrmDeadFire => "Dead-fire LRM",
            WeaponMode.SrmDeadFire => "Dead-fire SRM",
            WeaponMode.LrmListenKill => "Listen-kill LRM",
            WeaponMode.SrmListenKill => "Listen-kill SRM",
            WeaponMode.TandemCharge => "Tandem-charge SRM",
            WeaponMode.LrmMagneticPulse => "Magnetic-pulse LRM",
            WeaponMode.SrmMagneticPulse => "Magnetic-pulse SRM",
            _ => mode.ToString()
        };

        private Button clearWoods;

        internal void ConfigureSupport(Action tag, Action artillery, Action probe, Action narc, Action homing, Action guide,
            Action<ElectronicMode> mode, Action cycleArtilleryAmmo, Action toggleSplitFire, Action toggleLinkedFire, Action deliberateHeat, Action toggleStealth, Action woodsClearance)
        {
            support = Panel("Electronic and artillery controls");
            supportText = IconText(support, "Electronic readout", "", 14, "Electronic and support action preview");
            specialRow = Panel("Special combat actions");
            HudWidgets.Anchor(specialRow, 0.5f, 0);
            supportTag = IconButton(specialRow, "Designate TAG", HudIcon.Tag, tag, "TAG · designate a target");
            supportNarc = IconButton(specialRow, "Fire Narc", HudIcon.Narc, narc);
            supportArtillery = IconButton(specialRow, "Aim artillery", HudIcon.Artillery, artillery);
            supportProbe = IconButton(support, "Scan with probe", HudIcon.Probe, probe, "Active probe · scan a unit");
            supportHoming = IconButton(specialRow, "Aim Arrow IV homing", HudIcon.Homing, homing);
            supportGuide = IconButton(specialRow, "Guide Arrow IV", HudIcon.Guide, guide, "Guide a TAG-designated homing round");
            splitFireAction = IconButton(specialRow, "Multi-target", HudIcon.Split, toggleSplitFire,
                "Multi-target · split MAR damage between two enemies");
            linkedFireAction = IconButton(specialRow, "Rear and forward fire", HudIcon.Target, toggleLinkedFire,
                "REAR · pair a rear armament attack with forward fire");
            clearWoods = IconButton(specialRow, "Clear woods", HudIcon.Structure, woodsClearance,
                "SAW/ENG: Spend this attack to deal three automatic terrain damage, without ignition.");
            specialButtons = new[] { clearWoods, supportTag, supportNarc, supportArtillery, supportHoming, supportGuide, supportProbe, splitFireAction, linkedFireAction };
            specialRow.gameObject.SetActive(false);
            modeEcm = IconButton(support, "Select ECM", HudIcon.Ecm, () => mode(ElectronicMode.Ecm));
            modeEccm = IconButton(support, "Select ECCM", HudIcon.Eccm, () => mode(ElectronicMode.Eccm));
            modeSplit = IconButton(support, "Split Angel ECM", HudIcon.Split, () => mode(ElectronicMode.Split));
            artilleryAmmoChoice = HudWidgets.Button(support, "Cycle artillery ammunition", "", cycleArtilleryAmmo);
            HintControl(artilleryAmmoChoice, "Cycle the artillery weapon's equipped ammunition");
            artilleryAmmoChoice.gameObject.SetActive(false);
            deliberateHeatAction = IconButton(support, "Deliberate overheat", HudIcon.Overheat, deliberateHeat,
                "Deliberately add one heat after normal End Phase cooling.");
            stealthAction = IconButton(support, "Toggle stealth", HudIcon.Ecm, toggleStealth,
                "Toggle STL for this unit. Active stealth affects its own electronics.");
            inspectionButtons = new[] { supportProbe, modeEcm, modeEccm, modeSplit, deliberateHeatAction, stealthAction };
            support.gameObject.SetActive(false);
        }

        internal void ShowSupport(string status, string details, bool tag, bool narc, bool artillery, bool probe,
            ElectronicMode? mode, bool angel, bool homing, bool guide, HudIcon? active, string artilleryAmmunition, bool canSplitFire, bool splitFireSelected, bool canLinkFire, bool linkedFireSelected,
            bool canDeliberateHeat, bool canToggleStealth, bool stealthActive, bool canClearWoods)
        {
            if (support == null) return;
            var message = status == null ? details ?? "" : details == null ? status : status + "\n" + details;
            bool changed = supportText.text != message || specialOwner != card.State;
            specialOwner = card.State;
            if (changed) supportText.text = message;
            SetSupportButton(clearWoods, canClearWoods, ref changed);
            SetSupportButton(supportTag, tag, ref changed);
            SetSupportButton(supportNarc, narc, ref changed);
            SetSupportButton(supportArtillery, artillery, ref changed);
            SetSupportButton(supportProbe, probe, ref changed);
            SetSupportButton(supportHoming, homing, ref changed);
            SetSupportButton(supportGuide, guide, ref changed);
            SetSupportButton(splitFireAction, canSplitFire, ref changed);
            SetSupportButton(linkedFireAction, canLinkFire, ref changed);
            SetSupportButton(deliberateHeatAction, canDeliberateHeat, ref changed);
            SetSupportButton(stealthAction, canToggleStealth, ref changed);
            stealthAction.GetComponentInChildren<HudIconGraphic>().color = stealthActive ? Amber : Color.white;
            SetSupportButton(modeEcm, mode.HasValue && mode != ElectronicMode.Ecm, ref changed);
            SetSupportButton(modeEccm, mode.HasValue && mode != ElectronicMode.Eccm, ref changed);
            SetSupportButton(modeSplit, angel && mode.HasValue && mode != ElectronicMode.Split, ref changed);
            SetSupportButton(artilleryAmmoChoice, artilleryAmmunition != null, ref changed);
            if (artilleryAmmunition != null)
                artilleryAmmoChoice.GetComponentInChildren<HudText>().text = artilleryAmmunition;
            bool combatProbe = probe && turn?.Phase == TurnPhase.Combat && card.State != null &&
                turn.ActiveTeam == card.State.Team;
            var probeParent = combatProbe ? specialRow : support;
            if (supportProbe.transform.parent != probeParent)
            {
                supportProbe.transform.SetParent(probeParent, false);
                changed = true;
            }
            foreach (var button in specialButtons)
            {
                var icon = button.GetComponentInChildren<HudIconGraphic>(includeInactive: true);
                icon.color = icon.Icon == active || button == splitFireAction && splitFireSelected ||
                    button == linkedFireAction && linkedFireSelected ? Amber : Color.white;
            }
            if (!changed) return;
            specialCount = 0;
            foreach (var button in specialButtons)
                if (button.gameObject.activeSelf && button.transform.parent == specialRow) specialCount++;
            if (specialCount == 0) specialExpanded = false;
            LayoutSupport();
            RefreshActions();
        }

        private static void SetSupportButton(Button button, bool visible, ref bool changed)
        {
            if (button.gameObject.activeSelf == visible) return;
            button.gameObject.SetActive(visible);
            changed = true;
        }

        private void LayoutSupport()
        {
            const float panelWidth = 282;
            float rowY = 0;
            supportText.gameObject.SetActive(!string.IsNullOrEmpty(supportText.text));
            if (supportText.gameObject.activeSelf)
            {
                HudWidgets.Place(supportText.rectTransform, 6, 3, panelWidth - 12, 0);
                rowY = Mathf.Max(22, supportText.preferredHeight + 6);
                HudWidgets.Place(supportText.rectTransform, 6, 3, panelWidth - 12, rowY);
            }
            float x = 4;
            foreach (var button in inspectionButtons)
            {
                if (!button.gameObject.activeSelf || button.transform.parent != support) continue;
                if (x > panelWidth - touch - 5) { x = 4; rowY += touch + 3; }
                HudWidgets.Place((RectTransform)button.transform, x, rowY + 3, touch, touch);
                x += touch + 3;
            }
            if (artilleryAmmoChoice.gameObject.activeSelf)
            {
                float buttonWidth = Mathf.Max(92, artilleryAmmoChoice.GetComponentInChildren<HudText>().preferredWidth + 14);
                if (x > panelWidth - buttonWidth - 5) { x = 4; rowY += touch + 3; }
                HudWidgets.Place((RectTransform)artilleryAmmoChoice.transform, x, rowY + 3, buttonWidth, touch);
                x += buttonWidth + 3;
            }
            support.gameObject.SetActive(rowY > 0 || x > 4);
            HudWidgets.Place(support, 10, 43, panelWidth, rowY + (x > 4 ? touch + 6 : 3));
        }

        private void ToggleSpecialActions()
        {
            specialExpanded = !specialExpanded;
            PositionActions();
        }

        private bool HasSpecialActions => turn?.Phase == TurnPhase.Combat && specialOwner == card.State && specialCount > 0;

        private void PositionActions()
        {
            if (actions == null) return;
            bool available = HasSpecialActions;
            bool expanded = available && specialExpanded && actionBarRect.gameObject.activeSelf;
            actions.SetSpecialExpanded(expanded, available);
            if (specialRow.gameObject.activeSelf != expanded) specialRow.gameObject.SetActive(expanded);

            float rowHeight = actionBarRect.rect.height;
            float specialWidth = expanded ? Mathf.Min(width - 20, 8 + specialCount * (touch + 3)) : 0;
            float barWidth = Mathf.Max(actionBarRect.rect.width, specialWidth);
            if (flightBar != null && flightBar.gameObject.activeSelf) barWidth = Mathf.Max(barWidth, flightBar.rect.width);
            float leftEdge = card.Root.gameObject.activeSelf ? 20 + card.Root.rect.width : 10;
            float rightEdge = width + turnPanel.anchoredPosition.x - turnPanel.rect.width - 10;
            bool fits = width * 0.5f - barWidth * 0.5f >= leftEdge && width * 0.5f + barWidth * 0.5f <= rightEdge;
            float bottom = fits ? 10 : TacticalUnitCard.Height + 18;
            float top = bottom + rowHeight;
            actionBarRect.anchoredPosition = new Vector2(0, bottom);
            if (expanded)
            {
                float buttonWidth = (specialWidth - 8) / specialCount - 3;
                int column = 0;
                foreach (var button in specialButtons)
                    if (button.gameObject.activeSelf && button.transform.parent == specialRow)
                        HudWidgets.Place((RectTransform)button.transform, 4 + column++ * (buttonWidth + 3), 4, buttonWidth, touch);
                specialRow.sizeDelta = new Vector2(specialWidth, rowHeight);
                specialRow.anchoredPosition = new Vector2(0, top + 3);
            }
            LayoutFlightControls();
        }

        internal void ShowProbeScan(UnitState target) =>
            ShowExplanation($"Probe contact\n{Details(target)}");

        internal void ConfigureMixedFixtures(Action ground, Action airSupport)
        {
            showGroundFixture = ground;
            showAirSupportFixture = airSupport;
        }

        internal void ConfigureBattleEnd(Action restart)
        {
            battleEnd = Panel("Battle result");
            HudWidgets.Anchor(battleEnd, 0.5f, 0.5f);
            battleEnd.sizeDelta = new Vector2(250, 105);
            battleEndLabel = HudWidgets.Label(battleEnd, "Battle outcome", "", 24, Amber);
            HudWidgets.Place(battleEndLabel.rectTransform, 10, 6, 230, 42);
            HudWidgets.Place((RectTransform)HudWidgets.Button(battleEnd, "Return to battlefield", "Return", HideBattleEnd).transform, 32, 50, 112 * ButtonScale, 46 * ButtonScale);
            HudWidgets.Place((RectTransform)HudWidgets.Button(battleEnd, "Restart battle", "Restart", restart).transform, 128, 50, 112 * ButtonScale, 46 * ButtonScale);
            ConfigureMissionResults(restart);
            HideBattleEnd();
        }

        internal void HideBattleEnd()
        {
            battleEnd.gameObject.SetActive(false);
            missionResults?.gameObject.SetActive(false);
        }

        internal void ShowBattleEnd(BattleConclusion conclusion)
        {
            battleEndLabel.text = conclusion == BattleConclusion.Draw ? "Draw" :
                conclusion == BattleConclusion.AlliedVictory ? "Victory" : "Defeat";
            if (turn?.Mission is { } mission)
            {
                battleEnd.gameObject.SetActive(false);
                ShowMissionResults(mission, battleEndLabel.text);
            }
            else battleEnd.gameObject.SetActive(true);
        }

        internal void ShowPhysicalShot(string target, PhysicalAttackPreview attack, bool confirm)
        {
            string kind = attack.Kind == PhysicalAttackIntent.AntiMech ? "Anti-Mech" : attack.Kind.ToString();
            string details = attack.HeatOnHit > 0 ? $"{Mark(HudIcon.Heat)} {attack.HeatOnHit} on hit" : "";
            if (attack.SelfOnHit > 0 || attack.SelfOnMiss > 0)
                details += $"{(details.Length > 0 ? " · " : "")}Self {Mark(HudIcon.Damage)} {attack.SelfOnHit} {Mark(HudIcon.Hit)} / {attack.SelfOnMiss} {Mark(HudIcon.Miss)}";
            if (attack.PilotDamage > 0)
                details += $"{(details.Length > 0 ? " · " : "")}SPA damage +{attack.PilotDamage}";
            shot.SetReadout(target, DistanceLabel(1, "Physical"), $"{Mark(HudIcon.Dice)} {attack.Number}+",
                $"{attack.Hits / 36.0:P1}", $"{Mark(HudIcon.Damage)} {DamageRange(attack.MinimumDamageOnHit, attack.TargetDamage)}",
                details + (attack.EnvironmentModifier == 0 ? "" : $" · Environment {attack.EnvironmentModifier:+0;-0} TN"),
                confirm, new int?[] { attack.Skill, attack.Attacker, attack.Target, 0, attack.Woods, attack.Cover, attack.Water });
            shot.SetMode(kind);
            shot.SetOverheat(0, 0);
            shot.SetAllocations(false, 0, false, 0);
            shot.SetPilotChoice(confirm && attack.SwordsmanAvailable
                ? (attack.SwordsmanCritical ? "Swordsman · critical" : "Swordsman · +1 damage") : null,
                attack.SwordsmanCritical, "Choose extra damage or a critical check for this MEL attack.");
            LayoutShot();
        }

        internal void ShowUnavailablePhysicalShot(string target, int distance)
        {
            shot.SetReadout(target, DistanceLabel(distance, "Physical"), "—", "—", "—",
                "Outside physical range or arc.", false, null);
            shot.SetMode("Physical attack");
            shot.SetOverheat(0, 0);
            shot.SetAllocations(false, 0, false, 0);
            shot.SetPilotChoice(null);
            LayoutShot();
        }

        private void LayoutShot()
        {
            if (shot.Active) shot.Layout(width, height, touch, UsesTouchSlots);
            LayoutEnvironment();
            LayoutHint();
        }

        private static float PanelTop(RectTransform panel) => panel.anchoredPosition.y + panel.rect.height;

        internal string AttackTip(AttackPreview attack)
        {
            if (!attack.Legal) return CompactAttack(0, 0, 0);
            var outcome = attack.Outcome(turn.Method);
            if (turn.Method == AttackMethod.Standard && !attack.FlakAvailable)
                return CompactAttack(attack.HitChance(turn.Method), attack.MinimumDamageOnHit, attack.MaximumDamage) + HeatTip(attack);
            return CompactAttack(outcome.DamageChance, outcome.MinimumDamage, outcome.MaximumDamage) + HeatTip(attack);
        }

        private static string HeatTip(AttackPreview preview) => preview.MaximumHeat > 0 ? $" · {Mark(HudIcon.Heat)} {preview.MaximumHeat}" : "";

        internal static string CompactAttack(double odds, int min, int max) =>
            $"{odds * 100:F1}% · {Mark(HudIcon.Damage)} {DamageRange(min, max)}";

        private static string DamageRange(int min, int max) => min == max ? max.ToString() : $"{min}–{max}";

        internal void ShowFloatingAttack(Vector3 screen, string value, float clearancePixels = 28)
        {
            var rect = (RectTransform)floatingAttack.transform.parent;
            bool visible = value != null && screen.z > 0 && screen.x >= 0 && screen.x <= Screen.width && screen.y >= 0 && screen.y <= Screen.height;
            rect.gameObject.SetActive(visible);
            if (!visible) return;
            floatingAttack.text = value;
            float tipWidth = Mathf.Min(width - 8, floatingAttack.preferredWidth + 10);
            float tipHeight = Mathf.Max(22, floatingAttack.preferredHeight + 7);
            HudWidgets.Fill(floatingAttack.rectTransform, 3);
            float x = screen.x / canvas.scaleFactor, y = height - screen.y / canvas.scaleFactor;
            float gap = clearancePixels / canvas.scaleFactor;
            float tipX = x + gap;
            float tipY = y - tipHeight / 2;
            if (tipX + tipWidth > width - 4)
            {
                tipX = x - gap - tipWidth;
                if (tipX < 4)
                {
                    tipX = x - tipWidth / 2;
                    tipY = y - gap - tipHeight;
                    if (tipY < 4) tipY = y + gap;
                }
            }
            tipY = Mathf.Clamp(tipY, 4, height - tipHeight - 4);
            tipX = Mathf.Clamp(tipX, 4, width - tipWidth - 4);
            bool overStatus = tipX + tipWidth > width + turnPanel.anchoredPosition.x - turnPanel.rect.width;
            bool overCard = card.Root.gameObject.activeSelf && tipX < card.Root.rect.width + 10;
            float occupiedHeight = overStatus ? touch + (logExpanded ? recentLogHeight + DockGap : 0) : 0;
            if (overCard) occupiedHeight = Mathf.Max(occupiedHeight, TacticalUnitCard.Height);
            if (occupiedHeight > 0)
                tipY = Mathf.Min(tipY, Mathf.Max(4, height - occupiedHeight - DockMargin - tipHeight - 5));
            if (actionBarRect != null && actionBarRect.gameObject.activeSelf)
            {
                var bar = new Rect((width - actionBarRect.rect.width) * 0.5f,
                    height - PanelTop(actionBarRect),
                    actionBarRect.rect.width, actionBarRect.rect.height);
                if (new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(bar))
                    tipY = bar.yMin - tipHeight - 5;
            }
            if (specialRow != null && specialRow.gameObject.activeSelf)
            {
                var specials = new Rect((width - specialRow.rect.width) * 0.5f, height - PanelTop(specialRow),
                    specialRow.rect.width, specialRow.rect.height);
                if (new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(specials))
                    tipY = specials.yMin - tipHeight - 5;
            }
            if (shot.Active)
            {
                var panel = new Rect((width - shot.Root.rect.width) * 0.5f, AttackPreviewPanel.TopMargin, shot.Root.rect.width, shot.Height);
                if (new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(panel))
                    tipY = Mathf.Min(height - tipHeight - 4, panel.yMax + 5);
            }
            if (SplitDraftVisible &&
                new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(new Rect(splitDraft.anchoredPosition.x,
                    -splitDraft.anchoredPosition.y, splitDraft.rect.width, splitDraft.rect.height)))
                tipY = Mathf.Min(height - tipHeight - 4, SplitDraftBottom + 5);
            HudWidgets.Place(rect, tipX, tipY, tipWidth, tipHeight);
        }

        private RectTransform Panel(string name)
        {
            var rect = HudWidgets.Rect(canvasRect, name);
            HudWidgets.Surface(rect, HudWidgets.Graphite);
            blocking.Add(rect);
            return rect;
        }

        private void Toggle(Drawer target) => SetDrawer(open == target ? Drawer.None : target);

        internal bool CloseOpenDrawer()
        {
            if (!HasOpenDrawer) return false;
            if (open == Drawer.Display && displayPending?.Invoke() == true) confirmDisplay(false);
            SetDrawer(ParentMenu(open));
            return true;
        }

        private void SetDrawer(Drawer target)
        {
            if (target != Drawer.BattleSaves) saveConfirmation = null;
            open = target;
            if (target == Drawer.Main)
            {
                ShowMainMenu();
                mainMenu.SetAsLastSibling();
            }
            else if (HasMainMenu)
            {
                if (target == Drawer.None || target == Drawer.Menu) mainMenu.gameObject.SetActive(false);
                else mainCommands.interactable = mainCommands.blocksRaycasts = false;
            }
            closeDrawer.GetComponentInChildren<HudText>().text = ParentMenu(target) == Drawer.None ? "Close" : "Back";
            drawer.gameObject.SetActive(HasOpenDrawer);
            ShowHint(null);
            if (!HasOpenDrawer) return;
            drawer.SetAsLastSibling();
            DrawDrawer();
        }

        internal void ShowTransportHint(string value) => ShowHint(value);

        internal void ShowHint(string value)
        {
            hint.gameObject.SetActive(value != null);
            hintText.text = value ?? "";
            if (value != null) LayoutHint();
        }

        private void LayoutHint()
        {
            float y = SplitDraftVisible ? SplitDraftBottom + 6 : shot.Active ? AttackPreviewPanel.TopMargin + shot.Height + 6 : 8;
            HudWidgets.Place(hint, 0, y, Mathf.Min(440, width * 0.54f), 54);
        }

        private void ShowExplanation(string value)
        {
            explanation = value;
            SetDrawer(Drawer.Explanation);
        }

        private void DrawDrawer(bool keepLogScroll = false)
        {
            var scroll = drawerScroll.GetComponent<ScrollRect>();
            float offset = drawerContent.anchoredPosition.y;
            bool followLog = open == Drawer.Log && (!keepLogScroll ||
                offset >= drawerContent.rect.height - scroll.viewport.rect.height - 1);
            foreach (var row in drawerRows)
            {
                row.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(row.gameObject);
            }
            drawerRows.Clear();
            drawerCursor = 0;
            drawerTitle.text = open switch
            {
                Drawer.Log => "Event / combat log",
                Drawer.Information => "Unit information",
                Drawer.Explanation => "Explanation",
                _ => open.ToString()
            };
            switch (open)
            {
                case Drawer.BattleSaves:
                    DrawBattleSaves();
                    break;
                case Drawer.Roster:
                    foreach (var piece in pieces) AddRosterRow(piece);
                    break;
                case Drawer.Log:
                    if (DockLogCount == 0) Paragraph("No movement events yet.");
                    foreach (var entry in events)
                    {
                        string history = HistoryText(entry);
                        if (history.Length > 0) Paragraph(history);
                    }
                    break;
                case Drawer.Objectives:
                    DrawMissionObjectives();
                    break;
                case Drawer.Menu: DrawBattleMenu(); break;
                case Drawer.LeaveBattle:
                    Paragraph("Return to the main menu? Unsaved battle progress will be lost.");
                    SettingsRow("Confirm return to main menu", "Return to Main Menu", leaveBattleForMain);
                    break;
                case Drawer.Editors: DrawEditors(); break;
                case Drawer.Settings: DrawSettings(); break;
                case Drawer.Display: DrawDisplaySettings(); break;
                case Drawer.Visual: DrawVisualSettings(); break;
                case Drawer.Audio: DrawAudioSettings(); break;
                case Drawer.Camera: DrawCameraSettings(); break;
                case Drawer.Controls:
                    Paragraph("Camera • WASD or arrows to pan, Q/E or right drag to orbit, wheel to zoom, F to frame.");
                    Paragraph("Battle • Tab selects units, Ctrl+Tab selects targets, Space confirms, Shift+Space passes.");
                    Paragraph("Editors • Ctrl+Z undoes, Ctrl+Y redoes. Miniature editors also support Mouse 4 and Mouse 5.");
                    break;
                case Drawer.SettingsReset:
                    Paragraph("Restore tactical settings and preview the default display mode?");
                    SettingsRow("Confirm settings reset", "Restore defaults", () => { resetSettings(); SetDrawer(Drawer.Display); });
                    break;
                case Drawer.Credits:
                    Paragraph("AlphaStrike • Tactical alpha\nBattleTech and Alpha Strike • Catalyst Game Labs and their respective rights holders\nUnity • Unity Technologies\nUI icons • Lucide\nUnit data • local MekBay export\nMiniatures, terrain, portraits and audio • see the local asset attribution and license files.");
                    if (Resources.Load<TextAsset>("RazgrizMusicCredits") is { } credits) Paragraph(credits.text);
                    if (mainMenu?.Find("Main menu illustration") != null)
                        Paragraph("Main Menu illustration · supplied by the project owner for this local build.");
                    break;
                case Drawer.ExitConfirm:
                    Paragraph("Exit AlphaStrike?");
                    SettingsRow("Confirm exit", "Exit game", Application.Quit);
                    break;
                case Drawer.Gameplay:
                    AddMovementAiSettings();
                    AddButton("Decrease UI scale", "UI −", () => ChangeScale(-HudScaleStep), 0, 0.48f);
                    AddButton("Increase UI scale", $"UI +   {userScale * 100:0.#}%", () => ChangeScale(HudScaleStep), 0.5f, 0.5f);
                    drawerCursor += touch + 4;
                    if (changeSpeed != null)
                    {
                        AddButton("Animation speed", $"Animation {speedLabel()}", () => { changeSpeed(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    if (nextAttackMethod != null)
                    {
                        AddButton("Resolution method", $"New battle: {MethodLabel(nextAttackMethod())}",
                            () => { cycleAttackMethod(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                        Paragraph($"Current battle: {MethodLabel(turn.Method)}");
                    }
                    if (nextAlternateAmmunition != null)
                    {
                        string next = nextAlternateAmmunition() ? "on" : "off";
                        string current = turn.AlternateAmmunitionEnabled ? "on" : "off";
                        AddButton("Alternate ammunition", $"Next battle ammo: {next} · Current: {current}",
                            () => { toggleAlternateAmmunition(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    if (nextPilotAbilities != null)
                    {
                        string next = nextPilotAbilities() ? "on" : "off";
                        string current = turn.PilotAbilitiesEnabled ? "on" : "off";
                        AddButton("Special pilot abilities", $"Next battle SPA: {next} · Current: {current}",
                            () => { togglePilotAbilities(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    if (nextBsp != null)
                    {
                        AddButton("Battlefield support", $"Next battle BSP: {(nextBsp() ? "on" : "off")} · Current: {(turn.BattlefieldSupportEnabled ? "on" : "off")}",
                            () => { toggleBsp(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                        AddButton("BSP test budget", bspTierLabel(), () => { changeBspTier(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    foreach (var (flag, name) in optionalRules)
                    {
                        bool enabled = (nextOptionalRules() & flag) != 0;
                        AddButton(name, $"{name}: {(enabled ? "on" : "off")}", () => { toggleOptionalRule(flag); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    AddButton("Detailed combat log", $"Detailed combat log: {(detailedCombatLog ? "on" : "off")}", ToggleDetailedLog);
                    drawerCursor += touch + 4;
                    if (nextEnvironment != null)
                    {
                        AddButton("Environmental rules", $"Next battle environment: {(nextEnvironment() ? "on" : "off")} · Current: {(turn.Environment?.Enabled == true ? "on" : "off")}",
                            () => { toggleEnvironment(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                        AddButton("Fire and smoke", $"Fire scenario effects: {(nextFire() ? "on" : "off")}",
                            () => { toggleFire(); DrawDrawer(); });
                        drawerCursor += touch + 4;
                    }
                    break;
                case Drawer.Scenarios:
                    AddMovementAiScenarios();
                    if (openMissionFixture != null) DrawMissionFixtures();
                    DrawGeneratedShowcases();
                    if (showStaticTerrain != null) AddScenario("Static terrain showcase", showStaticTerrain);
                    if (showStreetShowcase != null)
                    {
                        AddScenario("Street showcase", showStreetShowcase);
                        AddScenario("Water bridge showcase", showWaterShowcase);
                        AddScenario("Urban bridge showcase", showUrbanShowcase);
                    }
                    AddScenario("MAR split-fire scenario", showSplitFixture);
                    AddScenario("Mixed HUD review scenario", showUiFixture);
                    AddScenario("Optional rules scenario", showOptionalFixture);
                    AddScenario("Combat reactions", showReactionFixture);
                    AddScenario("Pavement, heat, stealth and UMU", showRulesFollowup);
                    AddScenario("Terrain, retreat and command", showComplianceFixture);
                    AddScenario("Catalog · 3061 faction lists", showHistoricalCatalog);
                    AddScenario("Catalog · Unrestricted", showUnrestrictedCatalog);
                    if (showStreets != null) AddScenario("Street tiles scenario", showStreets);
                    if (showRiver != null)
                    {
                        AddScenario("River crossing scenario", showRiver);
                        AddScenario("Urban overpass scenario", showOverpass);
                    }
                    if (showUrban != null)
                    {
                        AddButton("Urban combat scenario", "Urban combat scenario", () => { showUrban(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                        AddButton("Urban fire scenario", "Urban fire scenario", () => { showUrbanFire(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showStormFixture != null)
                    {
                        AddButton("Storm and corrosion scenario", "Storm and corrosion scenario", () => { showStormFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                        AddButton("Low gravity and fire scenario", "Low gravity and fire scenario", () => { showLowGravityFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showBspFixture != null)
                    {
                        AddButton("BSP and pilot test scenario", "BSP and pilot test scenario", () => { showBspFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    foreach (MapSize size in new[] { MapSize.Small, MapSize.Standard, MapSize.Large })
                    {
                        AddButton(size.ToString(), $"{(int)size} × 17", () => { showMap(size); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showGroundFixture != null)
                    {
                        AddButton("Mixed ground scenario", "Mixed ground scenario", () => { showGroundFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showAirSupportFixture != null)
                    {
                        AddButton("Mixed air support scenario", "Mixed air support scenario", () => { showAirSupportFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showAmmunitionFixture != null)
                    {
                        AddButton("Ammunition test scenario", "Ammunition test scenario", () => { showAmmunitionFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    if (showPilotFixture != null)
                    {
                        AddButton("Pilot ability test scenario", "Pilot ability test scenario", () => { showPilotFixture(); SetDrawer(Drawer.None); });
                        drawerCursor += touch + 4;
                    }
                    Paragraph("Rough elevation test starts");
                    for (int level = 1; level <= 2; level++)
                    {
                        int startLevel = level;
                        AddButton($"Elevation level {level}", $"Start on level {level}",
                            () => { showElevationTest(startLevel); SetDrawer(Drawer.None); }, (level - 1) * 0.51f, 0.49f);
                    }
                    drawerCursor += touch + 4;
                    break;
                case Drawer.Information:
                    DrawPilotDetails(card.State);
                    Paragraph(Details(card.State), movementGlyph: true);
                    break;
                case Drawer.Explanation:
                    Paragraph(explanation);
                    break;
            }
            drawerContent.sizeDelta = new Vector2(0, drawerCursor);
            LayoutDrawer();
            scroll.StopMovement();
            float bottom = Mathf.Max(0, drawerContent.rect.height - scroll.viewport.rect.height);
            var position = drawerContent.anchoredPosition;
            position.y = followLog ? bottom : open == Drawer.Log && keepLogScroll ? Mathf.Clamp(offset, 0, bottom) : 0;
            drawerContent.anchoredPosition = position;
        }

        private void LayoutDrawer()
        {
            float header = touch + 8;
            float maxHeight = HasMainMenu ? Mathf.Max(header + 55, height - touch - 35) :
                Mathf.Clamp(height - recentLogHeight - 2 * touch - 36, header + 55, 415);
            float drawerHeight = Mathf.Min(maxHeight, header + Mathf.Max(42, drawerCursor) + 8);
            HudWidgets.Anchor(drawer, HasMainMenu ? 0 : 1, 1);
            HudWidgets.Place(drawer, HasMainMenu ? 14 : -10, touch + 15, drawerWidth, drawerHeight);
            HudWidgets.Place(drawerScroll, 8, header, drawerWidth - 16, drawerHeight - header - 8);
        }

        private void AddRosterRow(UnitPiece piece)
        {
            var unit = piece.State;
            string state = unit.Carrier != null ? $"Aboard {unit.Carrier.Definition.DisplayName}" : unit.Readout.Heat == HeatStage.Shutdown ? "Shutdown" : unit.HasActed ? "Acted" :
                turn?.CanMove(unit) == true ? "Ready" : turn?.IsPending(unit) == true ? "Waiting" : "—";
            var (column, row) = unit.Position.ToOffset();
            string key = piece.name == $"{unit.Team} Atlas" ? unit.Team.ToString() : piece.name;
            string caption = $"{unit.Definition.DisplayName} · {unit.Team}   {state}\nA {unit.Readout.Armor}   S {unit.Readout.Structure}   ({column},{row})";
            var button = AddButton("Select " + key, caption, () => select(piece), 0, 0.70f);
            var text = button.GetComponentInChildren<HudText>();
            text.color = unit == card.State ? Amber : HudWidgets.Ink;
            if (unit.Carrier != null) button.interactable = false;
            else AddButton("Focus " + key, "Focus", () => { select(piece); focus(piece); }, 0.72f, 0.28f);
            drawerCursor += touch + 4;
        }

        private void AddScenario(string name, Action openScenario)
        {
            AddButton(name, name, () => { openScenario(); SetDrawer(Drawer.None); });
            drawerCursor += touch + 4;
        }

        private Button AddButton(string name, string caption, Action activate, float x = 0, float proportion = 1)
        {
            float inner = drawerWidth - 16;
            float buttonWidth = Mathf.Max(touch, inner * proportion - (proportion < 1 ? 3 : 0));
            var button = HudWidgets.Button(drawerContent, name, caption, activate);
            HintControl(button, caption);
            var rect = (RectTransform)button.transform;
            HudWidgets.Place(rect, Mathf.Min(inner - buttonWidth, inner * x), drawerCursor, buttonWidth, touch);
            drawerRows.Add(rect);
            return button;
        }

        private void DrawPilotDetails(UnitState unit)
        {
            var pilot = unit?.Pilot;
            if (pilot == null && string.IsNullOrEmpty(unit?.PilotName)) return;
            var portrait = new PilotPortraitView(drawerContent);
            portrait.Bind(pilot?.Portrait, unit?.PilotName, pilot?.FactionBorn);
            const float frame = 68;
            HudWidgets.Place(portrait.Root, 2, drawerCursor + 2, frame, frame);
            var identity = HudWidgets.Label(drawerContent, "Pilot identity",
                pilot == null ? unit.PilotName :
                    (string.IsNullOrEmpty(pilot.Name) ? "Unnamed pilot" : pilot.Name) +
                    (string.IsNullOrEmpty(pilot.Callsign) ? "" : "\nCallsign · " + pilot.Callsign), 16);
            identity.richText = false;
            identity.overflowMode = TextOverflowModes.Ellipsis;
            HudWidgets.Place(identity.rectTransform, frame + 12, drawerCursor + 2, drawerWidth - frame - 32, frame);
            drawerRows.Add(portrait.Root);
            drawerRows.Add(identity.rectTransform);
            drawerCursor += frame + 6;
        }

        private void Paragraph(string value, bool movementGlyph = false)
        {
            var label = movementGlyph || open == Drawer.Explanation
                ? IconText(drawerContent, "Entry", value, 15, "Unit details")
                : HudWidgets.Label(drawerContent, "Entry", value, 15);
            label.alignment = TextAlignmentOptions.TopLeft;
            if (open == Drawer.Log) FormatCombatLog(label);
            label.overflowMode = TextOverflowModes.Overflow;
            var inner = drawerWidth - 20;
            HudWidgets.Place(label.rectTransform, 2, drawerCursor + 3, inner, 0);
            float rowHeight = label.MeasureCompactHeight(17) + 14;
            HudWidgets.Place(label.rectTransform, 2, drawerCursor + 3, inner, rowHeight);
            drawerRows.Add(label.rectTransform);
            drawerCursor += rowHeight;
        }

        private static float ReadHudScale()
        {
            if (PlayerPrefs.HasKey(ScaleSetting))
                return Mathf.Clamp(PlayerPrefs.GetFloat(ScaleSetting, MinHudScale), MinHudScale, MaxHudScale);
            if (!PlayerPrefs.HasKey(LegacyScaleSetting)) return MinHudScale;
            float migrated = Mathf.Clamp(PlayerPrefs.GetFloat(LegacyScaleSetting, ReferenceHudScale) / ReferenceHudScale,
                MinHudScale, MaxHudScale);
            PlayerPrefs.SetFloat(ScaleSetting, migrated);
            return migrated;
        }

        private void ChangeScale(float amount)
        {
            userScale = Mathf.Clamp(userScale + amount, MinHudScale, MaxHudScale);
            PlayerPrefs.SetFloat(ScaleSetting, userScale);
            screenWidth = 0;
            UpdateLayout();
        }

        private static string Details(UnitState state)
        {
            if (state == null) return "Select a unit to inspect its information.";
            var definition = state.Definition;
            var profile = definition.Profile;
            if (profile == null) return definition.DisplayName;
            var (column, row) = state.Position.ToOffset();
            var text = new StringBuilder();
            text.AppendLine($"{definition.DisplayName} · {profile.Variant}");
            text.AppendLine($"{TacticalUnitCard.UnitType(profile)} · {state.Team} · {Mark(HudIcon.Score)} {profile.Pv}");
            if (profile.IsPrototype) text.AppendLine("Prototype values. No official variant statistics are claimed.");
            text.AppendLine($"Hex ({column},{row})" + (profile.HasFacing ? $" · {state.Facing}" : ""));
            if (profile.IsVtol) text.AppendLine(state.Altitude is { } level ? $"{Mark(HudIcon.Altitude)} {level}" : "Landed");
            text.AppendLine((state.MaxArmor > 0 ? $"{Mark(HudIcon.Armor)} {state.Readout.Armor}/{state.MaxArmor} · " : "") +
                $"{Mark(HudIcon.Structure)} {state.Readout.Structure}/{state.MaxStructure}");
            if (state.NarcMarkedBy.HasValue) text.AppendLine("Narc beacon attached");
            if (!string.IsNullOrEmpty(definition.Network)) text.AppendLine($"C3 network {definition.Network}");
            int radius = ElectronicRules.CoverageRadius(state);
            if (radius > 0) text.AppendLine($"Electronic mode {state.ElectronicMode} · {radius} hexes");
            if (ElectronicRules.ProbeRadius(state) is var probe && probe > 0) text.AppendLine($"{Mark(HudIcon.Probe)} {probe} hexes");
            text.AppendLine($"{Mark(HudIcon.Skill)} {profile.Skill} · {Mark(HudIcon.Size)} {profile.Size} · {TacticalUnitCard.MovementStats(state)} · {TacticalUnitCard.TmmStats(state, includeJump: true)}");
            if (definition.Munitions != SpecialMunitions.None) text.AppendLine($"Equipped ammo: {definition.Munitions}");
            text.AppendLine(TacticalUnitCard.DamageStats(state) + (state.TracksHeat ? $" · {Mark(HudIcon.Overheat)} {state.Overheat}" : ""));
            if (profile.IsVehicle) text.AppendLine($"Motive hits {state.MotiveHits}" + (state.CrewStunned ? " · Crew stunned" : ""));
            if (state.WeaponAttackPenalty > 0)
                text.AppendLine($"{Mark(HudIcon.Critical)} <color=#F08080>+{state.WeaponAttackPenalty}</color>");
            if (profile.FireControlPenalty > 0) text.AppendLine($"Profile fire control +{profile.FireControlPenalty} TN");
            if (state.TracksHeat) text.AppendLine($"{Mark(HudIcon.Heat)} {state.Readout.Heat}");
            if (state.HasActed) text.AppendLine("Movement activation spent");
            var transport = definition.Transport;
            if (transport.Infantry > 0) text.AppendLine($"Infantry bay {state.UsedInfantryCapacity}/{transport.Infantry}");
            if (transport.Mechs > 0) text.AppendLine($"Mech bay {state.UsedMechCapacity}/{transport.Mechs} · Doors {transport.MechDoors}");
            if (transport.CargoTons > 0) text.AppendLine($"Cargo {transport.CargoTons} t");
            foreach (var passenger in state.Passengers) text.AppendLine($"{passenger.Definition.DisplayName} · {passenger.Bay}");
            text.AppendLine();
            foreach (var tag in profile.Sua)
            {
                string status = tag.Code switch
                {
                    "ARM" when state.ArmoredComponentsSpent => " (spent)",
                    "BRA" or "RCA" or "RFA" or "IRA" when !state.ArmorAbilitiesActive => " (armor lost)",
                    _ => ""
                };
                foreach (string code in EffectiveWeaponCodes)
                {
                    if (tag.Code?.StartsWith(code, StringComparison.Ordinal) != true || !profile.HasRatedAbility(code)) continue;
                    var s = state.AbilityDamage(code, WeaponRange.Short);
                    var m = state.AbilityDamage(code, WeaponRange.Medium);
                    var l = state.AbilityDamage(code, WeaponRange.Long);
                    status = code == "IF" ? $" (effective {s})" : $" (effective {s}/{m}/{l})";
                    break;
                }
                text.AppendLine($"SUA {tag.Code}{status} — {tag.Explanation}");
            }
            if (profile.Spa.Count > 0)
            {
                text.AppendLine(state.PilotAbilitiesEnabled ? $"SPA points {profile.PilotTraining.Cost}" : "SPAs disabled for this battle");
                if (profile.PilotTraining.Restriction != null) text.AppendLine(profile.PilotTraining.Restriction);
                foreach (var tag in profile.Spa) text.AppendLine($"SPA {tag.Code} — {tag.Explanation}");
                if (state.HasSpa(PilotAbility.HumanTro))
                    text.AppendLine(state.HumanTroSpent ? "Human TRO: spent" : "Human TRO: 1 use remaining");
            }
            return text.ToString();
        }

        internal void CreateFlightControls(Action<int> altitude)
        {
            flightBar = Panel("VTOL altitude controls");
            HudWidgets.Anchor(flightBar, 0.5f, 0);
            flightDown = HudWidgets.Button(flightBar, "Lower altitude", "−", () => altitude(-1));
            flightUp = HudWidgets.Button(flightBar, "Raise altitude", "+", () => altitude(1));
            HintControl(flightDown, "Lower VTOL altitude");
            HintControl(flightUp, "Raise VTOL altitude");
            flightCaption = IconText(flightBar, "Altitude readout", "", 13, "VTOL altitude and movement cost");
            flightCaption.color = Amber;
            flightCaption.alignment = TextAlignmentOptions.Midline;
            flightBar.gameObject.SetActive(false);
            LayoutFlightControls();
        }

        internal void ShowFlightPlan(MovementPlan plan, Hex? hover = null)
        {
            bool visible = plan?.IsFlight == true;
            flightBar.gameObject.SetActive(visible);
            if (!visible) return;
            bool unchangedHold = plan.VerticalOnly && plan.WaypointCount == 0 && plan.MatchesDestination(plan.Unit.Position);
            string mode = unchangedHold ? (plan.Unit.Airborne ? $"Hold level {plan.FlightLevel}" : "Hold landed") :
                plan.IsLandingDestination(hover ?? plan.Destination) ? "Land" : $"Level {plan.FlightLevel}";
            bool unsafeLanding = hover.HasValue ? plan.IsUnsafeFlightLanding(hover.Value) : plan.CrashLanding;
            int cost = hover.HasValue ? plan.FlightCost(hover.Value) : plan.LockedCost;
            flightCaption.text = $"{(unsafeLanding ? "Crash landing" : mode)} · {cost}″";
            flightCaption.color = unsafeLanding ? HudWidgets.Damage : Amber;
            flightDown.interactable = plan.NextFlightLevel(-1) != plan.FlightLevel && plan.CanSetFlightAltitude(plan.NextFlightLevel(-1));
            flightUp.interactable = plan.CanSetFlightAltitude(plan.NextFlightLevel(1));
        }

        private void LayoutFlightControls()
        {
            if (flightBar == null) return;
            const float labelWidth = 132;
            flightBar.sizeDelta = new Vector2(2 * touch + labelWidth + 16, touch + 8);
            flightBar.anchoredPosition = new Vector2(0, (actionBarRect != null ? PanelTop(actionBarRect) : 66) + 5);
            HudWidgets.Place((RectTransform)flightDown.transform, 4, 4, touch, touch);
            HudWidgets.Place(flightCaption.rectTransform, touch + 8, 4, labelWidth, touch);
            HudWidgets.Place((RectTransform)flightUp.transform, touch + labelWidth + 12, 4, touch, touch);
        }
    }
}
