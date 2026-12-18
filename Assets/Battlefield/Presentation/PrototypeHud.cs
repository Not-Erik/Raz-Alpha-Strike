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
    internal sealed class PrototypeHud
    {
        internal static Color Amber => HudWidgets.Amber;
        private enum Drawer { None, Roster, Log, Objectives, Menu, Information, Explanation }

        private readonly List<RectTransform> blocking = new();
        private readonly List<CombatHistoryEntry> events = new();
        private readonly Text recentLog, floatingAttack;
        private int recentLogOffset;
        private bool logExpanded;
        private float recentLogHeight;
        private readonly Button logToggle;
        private readonly RawImage logChevron;
        private readonly HudHint logToggleHint;
        private const int CombatLogFontSize = 15;
        private const float TextLineSpacing = 1.18f;
        private const float ShotTopMargin = 10;
        private const float ShotHorizontalPadding = 8;
        private const float ShotVerticalPadding = 6;
        private const float ShotRowSpacing = 4;
        internal const float ButtonScale = 0.8f;
        private const float DockMargin = 10;
        private const float DockGap = 4;
        private readonly List<RectTransform> drawerRows = new();
        private readonly RectTransform canvasRect, turnPanel, terrain, drawer, drawerHeader, drawerScroll, drawerContent, hint;
        private readonly HudIconGraphic phaseIcon;
        private readonly HudHint passHint;
        private readonly Text turnText, inspection, drawerTitle, hintText, shotText;
        private readonly RectTransform shot, shotContent;
        private readonly ScrollRect shotScroll;
        private readonly LayoutElement shotDetailsLayout;
        private RectTransform support;
        private Text supportText;
        private Button supportTag, supportNarc, supportArtillery, supportProbe, supportHoming, supportGuide, modeEcm, modeEccm, modeSplit;
        private Button[] specialButtons, inspectionButtons;
        private RectTransform specialRow;
        private bool specialExpanded;
        private int specialCount;
        private UnitState specialOwner;
        private RectTransform overheatRow, battleEnd, weaponRow;
        private Button weaponChoice, heatChoice, flakChoice;
        private Text overheatLabel, battleEndLabel;
        private Button overheatMinus, overheatPlus;
        private HudIconGraphic overheatMinusIcon, overheatPlusIcon;
        private readonly Button closeDrawer, phaseAction, menuButton, declareShot, cancelShot;
        private BattleTurn turn;
        private BattleActionBar actions;
        private RectTransform actionBarRect;
        private Func<string> speedLabel;
        private Func<AttackMethod> nextAttackMethod;
        private Action cycleAttackMethod;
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
        private Action showGroundFixture, showAirSupportFixture;
        private float userScale, touch, width, height, drawerWidth, drawerCursor;
        private int screenWidth, screenHeight;
        private float screenDpi;
        private RectTransform flightBar;
        private Button flightDown, flightUp;
        private Text flightCaption;
        private static readonly string[] EffectiveWeaponCodes = { "REAR", "FLK", "LRM", "SRM", "TUR", "TOR", "HT", "IF", "AC" };
        private const string LegacyScaleSetting = "AlphaStrike.TacticalUiScale";
        private const string ScaleSetting = "AlphaStrike.HudScale";
        private const float ReferenceHudScale = 0.8f;
        private const float MinHudScale = 1;
        private const float MaxHudScale = 1.625f;
        private const float HudScaleStep = 0.125f;

        private PrototypeHud(Transform parent, Action<MapSize> showMap, Action<UnitPiece> select, Action<UnitPiece> focus, Action<int> showElevationTest, Action advanceTurn, Action<bool> combatAction, Action cancelTarget)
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
            turnText.horizontalOverflow = HorizontalWrapMode.Overflow;
            turnText.resizeTextForBestFit = true;
            turnText.resizeTextMinSize = 10;
            turnText.resizeTextMaxSize = 15;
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
            shot = Panel("Attack preview");
            HudWidgets.Anchor(shot, 0.5f, 1);
            shot.anchoredPosition = new Vector2(0, -ShotTopMargin);
            var stack = shot.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset((int)ShotHorizontalPadding, (int)ShotHorizontalPadding,
                (int)ShotVerticalPadding, (int)ShotVerticalPadding);
            stack.spacing = ShotRowSpacing;
            stack.childForceExpandHeight = false;
            var detailsScroll = HudWidgets.Scroll(shot, "Attack details scroll", out shotContent);
            shotScroll = detailsScroll.GetComponent<ScrollRect>();
            shotDetailsLayout = detailsScroll.gameObject.AddComponent<LayoutElement>();
            shotText = IconText(shotContent, "Shot details", "", 15, "Attack preview and modifiers");
            shotText.alignment = TextAnchor.UpperLeft;
            shotText.lineSpacing = TextLineSpacing;
            shotText.verticalOverflow = VerticalWrapMode.Overflow;
            var controls = HudWidgets.Rect(shot, "Attack controls");
            ConfigureButtonRow(controls, 24);
            declareShot = ShotButton(controls, "Declare shot", "check", Amber, "Declare (Space)", () => combatAction(false));
            cancelShot = ShotButton(controls, "Cancel target", "x", Color.white, "Cancel target selection", cancelTarget);
            shot.gameObject.SetActive(false);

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
            recentLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            recentLog.verticalOverflow = VerticalWrapMode.Truncate;
            UpdateLogExpansion();
            floatingAttack = PassiveOverlay("Floating attack preview", 0.93f);
            floatingAttack.horizontalOverflow = HorizontalWrapMode.Overflow;

            drawer = Panel("Tactical drawer");
            HudWidgets.Anchor(drawer, 1, 1);
            drawerHeader = HudWidgets.Rect(drawer, "Drawer title bar");
            HudWidgets.Surface(drawerHeader, HudWidgets.Title);
            drawerTitle = HudWidgets.Label(drawerHeader, "Drawer title", "", 17);
            closeDrawer = HudWidgets.Button(drawer, "Close drawer", "Close", () => SetDrawer(Drawer.None));
            drawerScroll = HudWidgets.Scroll(drawer, "Drawer scroll", out drawerContent);
            drawer.gameObject.SetActive(false);
            UpdateLayout();
        }

        internal static PrototypeHud Create(Transform parent, Action<MapSize> showMap, Action<UnitPiece> select,
            Action<UnitPiece> focus, Action<int> showElevationTest, Action advanceTurn, Action<bool> combatAction, Action cancelTarget) => new PrototypeHud(parent, showMap, select, focus, showElevationTest, advanceTurn, combatAction, cancelTarget);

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
            float target = 48 * ButtonScale;
            touch = Mathf.Max(target, target * Mathf.Max(1, screenDpi / 160f) / scale);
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
            LayoutShot();
            if (open != Drawer.None) DrawDrawer(keepLogScroll: true);
        }

        internal bool Contains(Vector2 position)
        {
            foreach (var rect in blocking)
                if (rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, position))
                    return true;
            return false;
        }

        internal bool IsOverShot(Vector2 position) =>
            shot.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(shot, position);

        internal void SetRoster(IReadOnlyList<UnitPiece> units)
        {
            pieces = units;
            events.Clear();
            recentLogOffset = 0;
            logExpanded = false;
            UpdateLogExpansion();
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

        internal void RecordBattleEvent(string message, AttackResult result) => RecordHistory(CombatHistoryEntry.From(message, result));

        private void RecordHistory(CombatHistoryEntry entry)
        {
            events.Add(entry);
            if (recentLogOffset > 0) recentLogOffset++;
            UpdateRecentLog();
            if (open == Drawer.Log) DrawDrawer(keepLogScroll: true);
        }

        internal void ShowTurn(BattleTurn value)
        {
            turn = value;
            if (card.State != null && !card.State.IsDestroyed) card.Bind(card.State);
            UpdatePhaseControl();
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
                turn.CanMove(unit) || turn.IsCombatAttacker(unit) || turn.DismountCarrier == unit && unit != null || HasSpecialActions, ground,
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
            phaseAction.interactable = turn.Conclusion == BattleConclusion.Ongoing &&
                (turn.Phase != TurnPhase.Movement || turn.CanMove(card.State) || turn.DismountCarrier != null);
            phaseIcon.color = phaseAction.interactable ? Amber : new Color(1, 1, 1, 0.38f);
            passHint.Explanation = turn.Phase switch
            {
                TurnPhase.Initiative => "Roll initiative",
                TurnPhase.Movement => "Hold or finish unloading",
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

        internal void ShowShot(string target, AttackPreview? preview)
        {
            shot.gameObject.SetActive(preview.HasValue);
            if (!preview.HasValue && overheatRow != null) overheatRow.gameObject.SetActive(false);
            if (!preview.HasValue && weaponRow != null) weaponRow.gameObject.SetActive(false);
            if (!preview.HasValue) return;
            var p = preview.Value;
            declareShot.interactable = p.Legal;
            var outcome = p.Outcome(turn.Method);
            string odds = turn.Method == AttackMethod.Standard ? $"{Mark(HudIcon.Hit)} {p.HitChance(turn.Method):P1}" :
                $"{Mark(HudIcon.Damage)} {outcome.DamageChance:P1} · {Mark(HudIcon.Hit)} {p.PointHitChance:P1}/pt";
            string damage = turn.Method == AttackMethod.Standard
                ? p.Damage.Minimal ? $"{p.MinimumDamageOnHit}–{p.MaximumDamage} (0*)" : p.MaximumDamage.ToString()
                : $"{outcome.MinimumDamage}–{outcome.MaximumDamage}";
            string flak = "";
            if (p.Legal && p.FlakAvailable)
            {
                damage = DamageRange(outcome.MinimumDamage, outcome.MaximumDamage);
                flak = turn.Method == AttackMethod.Standard
                    ? $"\nFLK {p.FlakRating} on near miss · {Mark(HudIcon.Damage)} {outcome.DamageChance:P1}"
                    : $"\nFLK {p.Allocation.Flak} rolls · {p.FlakPointChance:P1} per FLK point";
                flak += $" · Avg {outcome.ExpectedDamage:0.00}";
            }
            string special = p.NetworkRange is { } network ? $"\nC3 range modifier: {network}" : "";
            if (p.Mode != WeaponMode.Direct) special += $"\n{WeaponLabel(p.Mode)}";
            if (p.Spotter != null) special += $" via {p.Spotter.Definition.Profile.Variant} ({p.IndirectModifier:+0;-0;0} TN)";
            if (p.AmmunitionTolerance > 0) special += $"\nMiss by {p.AmmunitionTolerance} still hits";
            if (p.NarcBonus) special += "\nNarc +1 damage";
            if (p.MaximumHeat > 0) special += $"\n{Mark(HudIcon.Heat)} up to {p.MaximumHeat}";
            if (p.DefensiveEffects is { Length: > 0 } defenses) special += $"\nDefense {defenses}";
            SetShotText($"{target} - {p.Distance} hex{(p.Distance == 1 ? "" : "es")} - {p.Range.ToString().ToLowerInvariant()}\n" +
                $"{Mark(HudIcon.Skill)} {p.Skill}  {Mark(HudIcon.Combat)} {p.Attacker:+0;-0;0}  {Mark(HudIcon.Target)} {p.Target:+0;-0;0}{(p.AirborneTarget ? " (Airborne +1)" : "")}  {Mark(HudIcon.Range)} +{p.DistanceModifier}{(p.Stealth > 0 ? $"  (STL +{p.Stealth} in target)" : "")}\n" +
                $"{Mark(HudIcon.Woods)} +{p.Woods}  {Mark(HudIcon.Cover)} +{p.Cover}  {Mark(HudIcon.Water)} +{p.Water}\n" +
                $"{Mark(HudIcon.Dice)} {p.Number}  ·  {odds}  ·  {Mark(HudIcon.Damage)} {damage}" + flak + special +
                (p.Legal ? "" : $"\n{p.Reason}"));
        }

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

        private float dockHeight;
        internal static bool UsesTouchSlots => Application.isMobilePlatform || UnityEngine.InputSystem.Touchscreen.current != null;

        private void LayoutCard()
        {
            const float minHeight = 140;
            card.Layout(Mathf.Min(257, width * 0.28f), Mathf.Max(minHeight, height * 0.54f), touch, minHeight);
            dockHeight = card.State == null ? Mathf.Max(minHeight, 160) : card.Root.rect.height;
            float logWidth = Mathf.Clamp(width * 0.26f, 188, 320);
            HudWidgets.Place(turnPanel, -DockMargin - DockGap - touch, -DockMargin, logWidth, touch);
            HudWidgets.Place((RectTransform)phaseAction.transform, -DockMargin, -DockMargin, touch, touch);
            HudWidgets.Place((RectTransform)logToggle.transform, 0, 0, logWidth, touch);
            if (logExpanded) UpdateRecentLog();
            PositionActions();
        }
        private Text PassiveOverlay(string name, float opacity)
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
            int offset = Mathf.Clamp(recentLogOffset + (wheel > 0 ? 1 : -1), 0, Mathf.Max(0, events.Count - 1));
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
            recentLogHeight = Mathf.Max(0, dockHeight - turnPanel.rect.height - DockGap);
            HudWidgets.Place(rect, 0, -recentLogHeight - DockGap, logWidth, recentLogHeight);
            float available = recentLog.rectTransform.rect.height;
            int end = events.Count - recentLogOffset;
            string visible = "";
            for (int i = end - 1; i >= 0; i--)
            {
                string candidate = visible.Length == 0 ? events[i].Compact : events[i].Compact + "\n" + visible;
                recentLog.text = candidate;
                if (visible.Length > 0 && recentLog.preferredHeight > available) break;
                visible = candidate;
            }
            recentLog.text = visible;
        }

        private static void FormatCombatLog(Text text)
        {
            text.fontSize = CombatLogFontSize;
            text.fontStyle = FontStyle.Normal;
            text.lineSpacing = TextLineSpacing;
            text.alignment = TextAnchor.UpperLeft;
            text.resizeTextForBestFit = false;
            text.color = Color.white;
        }

        private MovementGlyphText IconText(Transform parent, string name, string value, int size, string explanation = null)
        {
            var label = HudWidgets.Label<MovementGlyphText>(parent, name, value, size);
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

        private Button ShotButton(RectTransform controls, string name, string icon, Color color, string tooltip, Action click)
        {
            var button = HudWidgets.Button(controls, name, "", click, label: false);
            var image = HudWidgets.Lucide(button.transform, icon);
            image.rectTransform.sizeDelta = Vector2.one * (22 * ButtonScale);
            image.color = color;
            SquareButton(button, controls.GetComponent<LayoutElement>().preferredHeight);
            var hint = button.gameObject.AddComponent<HudHint>();
            hint.Show = ShowHint;
            hint.Explanation = tooltip;
            return button;
        }

        private static void ConfigureButtonRow(RectTransform row, float originalHeight)
        {
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 3;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandWidth = false;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = originalHeight * ButtonScale;
        }

        private static void SquareButton(Button button, float size)
        {
            var layout = button.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = size;
            layout.minHeight = layout.preferredHeight = size;
        }

        internal void ConfigureWeaponChoices(Action cycle, Action heat, Action flak)
        {
            weaponRow = HudWidgets.Rect(shot, "Weapon choices");
            weaponRow.SetSiblingIndex(1);
            ConfigureButtonRow(weaponRow, 26);
            weaponChoice = IconButton(weaponRow, "Cycle weapon", HudIcon.Combat, cycle);
            weaponChoice.GetComponentInChildren<HudIconGraphic>().rectTransform.sizeDelta = Vector2.one * (22 * ButtonScale);
            heatChoice = CountButton(weaponRow, "Assign heat rolls", heat, HudIcon.Heat);
            flakChoice = CountButton(weaponRow, "Assign flak rolls", flak, HudIcon.Target);
            foreach (var button in new[] { weaponChoice, heatChoice, flakChoice })
                SquareButton(button, weaponRow.GetComponent<LayoutElement>().preferredHeight);
            weaponRow.gameObject.SetActive(false);
        }

        internal void ShowWeaponChoices(bool selected, bool alternate, AttackPreview preview)
        {
            if (weaponRow == null) return;
            bool points = selected && turn.Method != AttackMethod.Standard;
            bool heat = points && (preview.HeatRating.Points > 0 || preview.HeatRating.Minimal) && !preview.HeatOnly;
            bool flak = points && preview.FlakRating.Points > 0;
            weaponChoice.gameObject.SetActive(selected && alternate);
            heatChoice.gameObject.SetActive(heat);
            flakChoice.gameObject.SetActive(flak);
            if (selected && alternate) weaponChoice.GetComponent<HudHint>().Explanation = $"Cycle weapon · {WeaponLabel(preview.Mode)}";
            if (heat) heatChoice.GetComponentInChildren<Text>().text = $"{Mark(HudIcon.Heat)} {preview.Allocation.Heat}";
            if (flak) flakChoice.GetComponentInChildren<Text>().text = $"{Mark(HudIcon.Target)} {preview.Allocation.Flak}";
            bool show = selected && (alternate || heat || flak);
            bool changed = weaponRow.gameObject.activeSelf != show;
            weaponRow.gameObject.SetActive(show);
            if (changed) LayoutShot();
        }

        private Button CountButton(Transform parent, string name, Action click, HudIcon icon)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            var text = IconText(button.transform, "Value", Mark(icon), 11);
            text.alignment = TextAnchor.MiddleCenter;
            HudWidgets.Fill(text.rectTransform);
            HintControl(button, name);
            return button;
        }

        private static string WeaponLabel(WeaponMode mode) => mode switch
        {
            WeaponMode.Indirect => "Indirect fire",
            WeaponMode.Autocannon => "AC",
            WeaponMode.LongRangeMissiles => "LRM",
            WeaponMode.ShortRangeMissiles => "SRM",
            WeaponMode.Precision => "Precision AC",
            WeaponMode.LrmHeatSeeker => "Heat-seeker LRM",
            WeaponMode.SrmHeatSeeker => "Heat-seeker SRM",
            WeaponMode.SemiGuidedLrm => "Semi-guided LRM",
            WeaponMode.SemiGuidedIndirect => "Semi-guided IF",
            _ => mode.ToString()
        };

        internal void ConfigureSupport(Action tag, Action artillery, Action probe, Action narc, Action homing, Action guide, Action<ElectronicMode> mode)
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
            supportGuide = IconButton(specialRow, "Guide Arrow IV", HudIcon.Guide, guide);
            specialButtons = new[] { supportTag, supportNarc, supportArtillery, supportHoming, supportGuide, supportProbe };
            specialRow.gameObject.SetActive(false);
            modeEcm = IconButton(support, "Select ECM", HudIcon.Ecm, () => mode(ElectronicMode.Ecm));
            modeEccm = IconButton(support, "Select ECCM", HudIcon.Eccm, () => mode(ElectronicMode.Eccm));
            modeSplit = IconButton(support, "Split Angel ECM", HudIcon.Split, () => mode(ElectronicMode.Split));
            inspectionButtons = new[] { supportProbe, modeEcm, modeEccm, modeSplit };
            support.gameObject.SetActive(false);
        }

        internal void ShowSupport(string status, string details, bool tag, bool narc, bool artillery, bool probe, ElectronicMode? mode, bool angel, bool homing, bool guide, HudIcon? active)
        {
            if (support == null) return;
            var message = status == null ? details ?? "" : details == null ? status : status + "\n" + details;
            bool changed = supportText.text != message || specialOwner != card.State;
            specialOwner = card.State;
            if (changed) supportText.text = message;
            SetSupportButton(supportTag, tag, ref changed);
            SetSupportButton(supportNarc, narc, ref changed);
            SetSupportButton(supportArtillery, artillery, ref changed);
            SetSupportButton(supportProbe, probe, ref changed);
            SetSupportButton(supportHoming, homing, ref changed);
            SetSupportButton(supportGuide, guide, ref changed);
            SetSupportButton(modeEcm, mode.HasValue && mode != ElectronicMode.Ecm, ref changed);
            SetSupportButton(modeEccm, mode.HasValue && mode != ElectronicMode.Eccm, ref changed);
            SetSupportButton(modeSplit, angel && mode.HasValue && mode != ElectronicMode.Split, ref changed);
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
                icon.color = icon.Icon == active ? Amber : Color.white;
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
            float bottom = fits ? 10 : dockHeight + 18;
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

        internal void ConfigureOverheat(Action<int> change)
        {
            overheatRow = HudWidgets.Rect(shot, "Overheat");
            overheatRow.SetSiblingIndex(1);
            ConfigureButtonRow(overheatRow, 23);
            overheatMinus = IconButton(overheatRow, "Decrease overheat", HudIcon.Minus, () => change(-1));
            overheatLabel = IconText(overheatRow, "Overheat value", "", 12, "Overheat selected / available");
            overheatLabel.color = Amber;
            overheatLabel.alignment = TextAnchor.MiddleCenter;
            overheatPlus = IconButton(overheatRow, "Increase overheat", HudIcon.Plus, () => change(1));
            float size = overheatRow.GetComponent<LayoutElement>().preferredHeight;
            SquareButton(overheatMinus, size);
            SquareButton(overheatPlus, size);
            overheatLabel.gameObject.AddComponent<LayoutElement>().minWidth = 50;
            overheatMinusIcon = overheatMinus.GetComponentInChildren<HudIconGraphic>();
            overheatPlusIcon = overheatPlus.GetComponentInChildren<HudIconGraphic>();
            overheatMinusIcon.rectTransform.sizeDelta = overheatPlusIcon.rectTransform.sizeDelta = Vector2.one * 16;
            overheatRow.gameObject.SetActive(false);
        }

        internal void ShowOverheat(int value, int maximum)
        {
            bool show = maximum > 0;
            bool changed = overheatRow.gameObject.activeSelf != show;
            overheatRow.gameObject.SetActive(show);
            overheatMinus.interactable = value > 0;
            overheatPlus.interactable = value < maximum;
            overheatMinusIcon.color = overheatMinus.interactable ? Color.white : HudWidgets.Secondary;
            overheatPlusIcon.color = overheatPlus.interactable ? Color.white : HudWidgets.Secondary;
            overheatLabel.text = $"{Mark(HudIcon.Overheat)} {value} / {maximum}";
            if (changed) LayoutShot();
        }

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
            HideBattleEnd();
        }

        internal void HideBattleEnd() => battleEnd.gameObject.SetActive(false);

        internal void ShowBattleEnd(BattleConclusion conclusion)
        {
            battleEndLabel.text = conclusion == BattleConclusion.Draw ? "Draw" :
                conclusion == BattleConclusion.AlliedVictory ? "Victory" : "Defeat";
            battleEnd.gameObject.SetActive(true);
        }

        internal void ShowPhysicalShot(string target, PhysicalAttackPreview attack, bool confirm)
        {
            shot.gameObject.SetActive(true);
            ShowOverheat(0, 0);
            ShowWeaponChoices(false, false, default);
            declareShot.interactable = confirm;
            string kind = attack.Kind == PhysicalAttackIntent.AntiMech ? "Anti-Mech" : attack.Kind.ToString();
            string heat = attack.HeatOnHit > 0 ? $" · {Mark(HudIcon.Heat)} {attack.HeatOnHit}" : "";
            string self = attack.SelfOnHit > 0 || attack.SelfOnMiss > 0
                ? $"\nSelf {Mark(HudIcon.Damage)} {attack.SelfOnHit} {Mark(HudIcon.Hit)} / {attack.SelfOnMiss} {Mark(HudIcon.Miss)}" : "";
            SetShotText($"{target}\n{kind}\n{Mark(HudIcon.Dice)} {attack.Number}  ·  {Mark(HudIcon.Hit)} {attack.Hits / 36.0:P1}\n{Mark(HudIcon.Damage)} {DamageRange(attack.MinimumDamageOnHit, attack.TargetDamage)}{heat}{self}");
        }

        internal void ShowUnavailablePhysicalShot(string target)
        {
            shot.gameObject.SetActive(true);
            ShowOverheat(0, 0);
            ShowWeaponChoices(false, false, default);
            declareShot.interactable = false;
            SetShotText($"{target}\nOutside physical range or arc.");
        }

        private void SetShotText(string content)
        {
            bool changed = shotText.text != content;
            if (!changed && shot.rect.width > 0) return;
            shotText.text = content;
            LayoutShot();
            shotScroll.verticalNormalizedPosition = 1;
        }

        private void LayoutShot()
        {
            if (!shot.gameObject.activeSelf) { LayoutHint(); return; }
            var available = new Vector2(width, height);
            LayoutElement[] rows = { declareShot.transform.parent.GetComponent<LayoutElement>(),
                weaponRow != null && weaponRow.gameObject.activeSelf ? weaponRow.GetComponent<LayoutElement>() : null,
                overheatRow != null && overheatRow.gameObject.activeSelf ? overheatRow.GetComponent<LayoutElement>() : null };
            float chrome = 2 * ShotVerticalPadding;
            foreach (var row in rows)
                if (row != null) chrome += row.preferredHeight + ShotRowSpacing;
            float textWidth = AttackDetailWidth(available.x, shotText.preferredWidth, touch);
            HudWidgets.Place(shotText.rectTransform, 0, 0, textWidth, 0);
            float naturalHeight = Mathf.Ceil(shotText.preferredHeight) + 4;
            float viewHeight = AttackDetailHeight(available.y, naturalHeight, chrome);
            shotDetailsLayout.preferredHeight = viewHeight;
            shotContent.sizeDelta = new Vector2(0, naturalHeight);
            HudWidgets.Place(shotText.rectTransform, 0, 0, textWidth, naturalHeight);
            shotScroll.vertical = naturalHeight > viewHeight;
            shot.sizeDelta = new Vector2(textWidth + 2 * ShotHorizontalPadding, viewHeight + chrome);
            LayoutRebuilder.ForceRebuildLayoutImmediate(shot);
            LayoutHint();
        }

        private static float PanelTop(RectTransform panel) => panel.anchoredPosition.y + panel.rect.height;

        internal static float AttackDetailWidth(float viewportWidth, float preferred, float menuSize) =>
            Mathf.Min(Mathf.Max(242, Mathf.Ceil(preferred)), viewportWidth - 2 * (menuSize + 16 + ShotHorizontalPadding));

        internal static float AttackDetailHeight(float viewportHeight, float preferred, float chrome) =>
            Mathf.Min(preferred, Mathf.Max(36, viewportHeight * 0.50f - chrome - ShotTopMargin));

        internal void SetShotConfirm(bool canConfirm) => declareShot.interactable = canConfirm;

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
            if (overCard) occupiedHeight = Mathf.Max(occupiedHeight, dockHeight);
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
            if (shot.gameObject.activeSelf)
            {
                var panel = new Rect((width - shot.rect.width) * 0.5f, ShotTopMargin, shot.rect.width, shot.rect.height);
                if (new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(panel))
                    tipY = Mathf.Min(height - tipHeight - 4, panel.yMax + 5);
            }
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
            if (open == Drawer.None) return false;
            SetDrawer(Drawer.None);
            return true;
        }

        private void SetDrawer(Drawer target)
        {
            open = target;
            drawer.gameObject.SetActive(target != Drawer.None);
            ShowHint(null);
            if (target != Drawer.None) DrawDrawer();
        }

        internal void ShowTransportHint(string value) => ShowHint(value);

        private void ShowHint(string value)
        {
            hint.gameObject.SetActive(value != null);
            hintText.text = value ?? "";
            if (value != null) LayoutHint();
        }

        private void LayoutHint()
        {
            float y = shot.gameObject.activeSelf ? ShotTopMargin + shot.rect.height + 6 : 8;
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
                case Drawer.Roster:
                    foreach (var piece in pieces) AddRosterRow(piece);
                    break;
                case Drawer.Log:
                    if (events.Count == 0) Paragraph("No movement events yet.");
                    foreach (var entry in events) Paragraph(CombatHistoryEntry.FormatDice(entry.Full));
                    break;
                case Drawer.Objectives:
                    Paragraph("No objectives assigned to this prototype battlefield.");
                    break;
                case Drawer.Menu:
                    AddButton("Objectives", "Objectives", () => SetDrawer(Drawer.Objectives));
                    drawerCursor += touch + 4;
                    AddButton("Roster", "Roster", () => SetDrawer(Drawer.Roster));
                    drawerCursor += touch + 4;
                    AddButton("Log", "Log", () => SetDrawer(Drawer.Log));
                    drawerCursor += touch + 4;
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
                    Paragraph("Test maps");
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
            float maxHeight = Mathf.Clamp(height - recentLogHeight - 2 * touch - 36, header + 55, 415);
            float drawerHeight = Mathf.Min(maxHeight, header + Mathf.Max(42, drawerCursor) + 8);
            HudWidgets.Place(drawer, -10, touch + 15, drawerWidth, drawerHeight);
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
            var text = button.GetComponentInChildren<Text>();
            text.color = unit == card.State ? Amber : HudWidgets.Ink;
            if (unit.Carrier != null) button.interactable = false;
            else AddButton("Focus " + key, "Focus", () => { select(piece); focus(piece); }, 0.72f, 0.28f);
            drawerCursor += touch + 4;
        }

        private Button AddButton(string name, string caption, Action activate, float x = 0, float proportion = 1)
        {
            float inner = drawerWidth - 16;
            float buttonWidth = Mathf.Max(touch, inner * proportion * ButtonScale);
            var button = HudWidgets.Button(drawerContent, name, caption, activate);
            HintControl(button, caption);
            var rect = (RectTransform)button.transform;
            HudWidgets.Place(rect, Mathf.Min(inner - buttonWidth, inner * x), drawerCursor, buttonWidth, touch);
            drawerRows.Add(rect);
            return button;
        }

        private void Paragraph(string value, bool movementGlyph = false)
        {
            var label = movementGlyph || open == Drawer.Explanation
                ? IconText(drawerContent, "Entry", value, 15, "Unit details")
                : HudWidgets.Label(drawerContent, "Entry", value, 15);
            label.alignment = TextAnchor.UpperLeft;
            if (open == Drawer.Log) FormatCombatLog(label);
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var inner = drawerWidth - 20;
            HudWidgets.Place(label.rectTransform, 2, drawerCursor + 3, inner, 0);
            float lines = label.preferredHeight;
            float rowHeight = Mathf.Max(30, lines + 14);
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
            foreach (var tag in profile.Spa) text.AppendLine($"SPA {tag.Code} — {tag.Explanation}");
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
            flightCaption.alignment = TextAnchor.MiddleCenter;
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
