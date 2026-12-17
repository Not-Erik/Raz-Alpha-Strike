using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PrototypeHud
    {
        internal static Color Amber => HudWidgets.Amber;
        private enum Drawer { None, Roster, Log, Objectives, Menu, Information, Explanation }

        private readonly List<RectTransform> blocking = new();
        private readonly List<string> events = new();
        private readonly Text recentLog, floatingAttack;
        private int recentLogOffset;
        private const int RecentLogRows = 5;
        private readonly List<RectTransform> drawerRows = new();
        private readonly RectTransform canvasRect, turnPanel, phaseColumn, phaseGroup, turnTitle, terrain, drawer, drawerHeader, drawerScroll, drawerContent, hint;
        private readonly Graphic[] phaseIcons = new Graphic[3];
        private readonly Graphic passIcon;
        private readonly HudHint passHint;
        private readonly Text turnText, inspection, drawerTitle, hintText, shotText;
        private readonly RectTransform shot;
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
        private Action showGroundFixture;
        private float userScale, touch, width, height, drawerWidth, drawerCursor;
        private int screenWidth, screenHeight;
        private float screenDpi;
        private RectTransform movementBar, flightBar;
        private Button flightDown, flightUp;
        private Text flightCaption;
        private Button undoButton;
        private static readonly string[] EffectiveWeaponCodes = { "REAR", "FLK", "LRM", "SRM", "TUR", "TOR", "HT", "IF", "AC" };
        private const string ScaleSetting = "AlphaStrike.TacticalUiScale";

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
            canvasRect = (RectTransform)obj.transform;
            scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            userScale = Mathf.Clamp(PlayerPrefs.GetFloat(ScaleSetting, 1), 0.8f, 1.3f);

            turnPanel = HudWidgets.Rect(canvasRect, "Battle status");
            HudWidgets.Anchor(turnPanel, 1, 0);
            turnTitle = HudWidgets.Rect(turnPanel, "Turn title");
            HudWidgets.Surface(turnTitle, HudWidgets.Title);
            blocking.Add(turnTitle);
            turnText = HudWidgets.Label(turnTitle, "Turn and phase", "Turn 1 / Movement", 15);
            turnText.horizontalOverflow = HorizontalWrapMode.Overflow;
            turnText.resizeTextForBestFit = true;
            turnText.resizeTextMinSize = 10;
            turnText.resizeTextMaxSize = 15;
            HudWidgets.Fill(turnText.rectTransform, 6);

            phaseColumn = Panel("Phase column");
            HudWidgets.Anchor(phaseColumn, 1, 0);
            phaseGroup = HudWidgets.Rect(phaseColumn, "Phase indicators");
            HudWidgets.Surface(phaseGroup, HudWidgets.Graphite).raycastTarget = false;
            var glyphs = new[] { BattleAction.Ground, BattleAction.Attack, BattleAction.EndPhase };
            for (int i = 0; i < phaseIcons.Length; i++)
            {
                var slot = HudWidgets.Rect(phaseGroup, ((TurnPhase)(i + 1)).ToString() + " indicator");
                phaseIcons[i] = BattleActionBar.CreateIcon(slot, glyphs[i]);
            }
            phaseAction = HudWidgets.Button(phaseColumn, "Phase action", "", advanceTurn, label: false);
            passIcon = HudWidgets.Lucide(phaseAction.transform, "skip-forward");
            passHint = phaseAction.gameObject.AddComponent<HudHint>();
            passHint.Show = ShowHint;
            menuButton = HudWidgets.Button(phaseColumn, "Menu", "", () => Toggle(Drawer.Menu), label: false);
            BattleActionBar.CreateIcon(menuButton.transform, BattleAction.Menu).color = Color.white;
            var menuHint = menuButton.gameObject.AddComponent<HudHint>();
            menuHint.Show = ShowHint;
            menuHint.Explanation = "Menu";
            terrain = Panel("Terrain inspector");
            inspection = HudWidgets.Label(terrain, "Terrain readout", "", 14);
            HudWidgets.Fill(inspection.rectTransform, 6);
            terrain.gameObject.SetActive(false);
            shot = Panel("Attack preview");
            HudWidgets.Anchor(shot, 0.5f, 0.35f);
            shot.pivot = new Vector2(0.5f, 0.5f);
            var stack = shot.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(5, 5, 3, 3);
            stack.spacing = 2;
            stack.childForceExpandHeight = false;
            var fit = shot.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            shotText = HudWidgets.Label(shot, "Shot details", "", 12);
            shotText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var measure = shotText.GetGenerationSettings(Vector2.zero);
            var textMetrics = shotText.cachedTextGeneratorForLayout;
            float headingWidth = textMetrics.GetPreferredWidth("AM-PRM-RH7 - 12 hexes - medium", measure);
            float terrainWidth = textMetrics.GetPreferredWidth("Woods +0 - cover +0 - water +0", measure);
            shotText.gameObject.AddComponent<LayoutElement>().minWidth =
                Mathf.Ceil(Mathf.Max(headingWidth, terrainWidth) / shotText.pixelsPerUnit);
            var controls = HudWidgets.Rect(shot, "Attack controls");
            var row = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 3;
            controls.gameObject.AddComponent<LayoutElement>().preferredHeight = 24;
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
            recentLog.alignment = TextAnchor.UpperLeft;
            recentLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            recentLog.verticalOverflow = VerticalWrapMode.Truncate;
            floatingAttack = PassiveOverlay("Floating attack preview", 0.93f);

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
            float scale = Mathf.Max(0.4f, Mathf.Min(screenWidth / 1280f, screenHeight / 720f) * userScale);
            scaler.scaleFactor = scale;
            width = screenWidth / scale;
            height = screenHeight / scale;
            touch = Mathf.Max(48, 48 * Mathf.Max(1, screenDpi / 160f) / scale);
            HudWidgets.Place(terrain, 10, 8, Mathf.Min(300, width * 0.42f), 30);
            HudWidgets.Place(hint, 0, 8, Mathf.Min(440, width * 0.54f), 54);
            LayoutCard();

            drawerWidth = Mathf.Min(390, width * 0.57f);
            LayoutDrawer();
            HudWidgets.Place(drawerHeader, 0, 0, drawerWidth, touch + 8);
            HudWidgets.Place(drawerTitle.rectTransform, 10, 0, drawerWidth - touch - 30, touch + 8);
            HudWidgets.Place((RectTransform)closeDrawer.transform, drawerWidth - touch - 18, 4, touch + 12, touch);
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
            UpdateRecentLog();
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

        internal void RecordEvent(string message)
        {
            events.Add(message);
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
            for (int i = 0; i < phaseIcons.Length; i++)
            {
                var phase = (TurnPhase)(i + 1);
                phaseIcons[i].color = turn.Phase == phase ? Amber : turn.Phase > phase ? HudWidgets.Secondary : Color.white;
            }
            phaseAction.interactable = turn.Conclusion == BattleConclusion.Ongoing && turn.Phase != TurnPhase.Movement;
            passIcon.color = phaseAction.interactable ? Color.white : new Color(1, 1, 1, 0.38f);
            passHint.Explanation = turn.Phase switch
            {
                TurnPhase.Initiative => "Roll initiative",
                TurnPhase.Movement => "Use Hold to pass this unit's movement",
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
            RecordEvent($"{unit.Definition.DisplayName} · {unit.Team}\n{unit.Movement}  /  {movement}{facing}{level}");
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
            string odds = turn.Method == AttackMethod.Standard ? $"{p.HitChance(turn.Method):P1} hit" :
                $"{outcome.DamageChance:P1} deal damage · {p.PointHitChance:P1} per point";
            string damage = turn.Method == AttackMethod.Standard
                ? p.Damage.Minimal ? $"{p.MinimumDamageOnHit}–{p.MaximumDamage} (0*)" : p.MaximumDamage.ToString()
                : $"{outcome.MinimumDamage}–{outcome.MaximumDamage}";
            string flak = "";
            if (p.Legal && p.FlakAvailable)
            {
                damage = DamageRange(outcome.MinimumDamage, outcome.MaximumDamage);
                flak = turn.Method == AttackMethod.Standard
                    ? $"\nFLK {p.FlakRating} on near miss · {outcome.DamageChance:P1} deal damage"
                    : $"\nFLK {p.Allocation.Flak} rolls · {p.FlakPointChance:P1} per FLK point";
                flak += $" · Avg {outcome.ExpectedDamage:0.00}";
            }
            string special = p.NetworkRange is { } network ? $"\nC3 range modifier: {network}" : "";
            if (p.Mode != WeaponMode.Direct) special += $"\n{WeaponLabel(p.Mode)}";
            if (p.Spotter != null) special += $" via {p.Spotter.Definition.Profile.Variant} ({p.IndirectModifier:+0;-0;0} TN)";
            if (p.AmmunitionTolerance > 0) special += $"\nMiss by {p.AmmunitionTolerance} still hits";
            if (p.NarcBonus) special += "\nNarc +1 damage";
            if (p.MaximumHeat > 0) special += $"\nHT up to {p.MaximumHeat}";
            if (p.DefensiveEffects is { Length: > 0 } defenses) special += $"\nDefense {defenses}";
            SetShotText($"{target} - {p.Distance} hex{(p.Distance == 1 ? "" : "es")} - {p.Range.ToString().ToLowerInvariant()}\n" +
                $"SK {p.Skill}  Att {p.Attacker:+0;-0;0}  Tgt {p.Target:+0;-0;0}{(p.AirborneTarget ? " (Airborne +1)" : "")}  Rng +{p.DistanceModifier}{(p.Stealth > 0 ? $"  (STL +{p.Stealth} in target)" : "")}\n" +
                $"Woods +{p.Woods}  Cover +{p.Cover}  Water +{p.Water}\n" +
                $"TN {p.Number}  •  {odds}  •  Damage {damage}" + flak + special +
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
            // Pointer layouts keep the original compact card. Touch layouts reserve a full target per slot.
            float minHeight = 5 * (UsesTouchSlots ? touch : 28);
            card.Layout(Mathf.Min(257, width * 0.28f), Mathf.Max(minHeight, height * 0.54f), touch, minHeight);
            dockHeight = card.State == null ? Mathf.Max(minHeight, 160) : card.Root.rect.height;
            float slotHeight = dockHeight / 5;
            float columnWidth = touch;
            float logWidth = Mathf.Clamp(width * 0.26f, 166, 320);
            HudWidgets.Place(phaseColumn, -10, -10, columnWidth, dockHeight);
            HudWidgets.Place(turnPanel, -14 - columnWidth, -10, logWidth, dockHeight);
            HudWidgets.Place(phaseGroup, 0, 0, columnWidth, slotHeight * 3);
            for (int i = 0; i < phaseIcons.Length; i++)
                HudWidgets.Place((RectTransform)phaseIcons[i].transform.parent, 0, slotHeight * i, columnWidth, slotHeight);
            HudWidgets.Place((RectTransform)phaseAction.transform, 0, slotHeight * 3, columnWidth, slotHeight);
            HudWidgets.Place((RectTransform)menuButton.transform, 0, slotHeight * 4, columnWidth, slotHeight);
            HudWidgets.Place(turnTitle, 0, 0, logWidth, 24);
            HudWidgets.Place((RectTransform)recentLog.transform.parent, 0, 24, logWidth, dockHeight - 24);
            PositionActions();
        }
        private Text PassiveOverlay(string name, float opacity)
        {
            var rect = HudWidgets.Rect(canvasRect, name);
            var color = HudWidgets.Graphite;
            color.a = opacity;
            HudWidgets.Surface(rect, color).raycastTarget = false;
            var label = HudWidgets.Label(rect, name + " text", "", 13);
            HudWidgets.Fill(label.rectTransform, 7);
            rect.gameObject.SetActive(false);
            return label;
        }

        internal bool ScrollRecentLog(Vector2 pointer, float wheel)
        {
            var rect = (RectTransform)recentLog.transform.parent;
            if (!rect.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(rect, pointer))
                return false;
            int offset = Mathf.Clamp(recentLogOffset + (wheel > 0 ? 1 : -1), 0, Mathf.Max(0, events.Count - RecentLogRows));
            if (offset != recentLogOffset)
            {
                recentLogOffset = offset;
                UpdateRecentLog();
            }
            return true;
        }

        private void UpdateRecentLog()
        {
            var entries = new System.Text.StringBuilder();
            int end = events.Count - recentLogOffset;
            for (int i = Math.Max(0, end - RecentLogRows); i < end; i++)
            {
                string line = events[i].Replace('\n', ' ');
                if (entries.Length > 0) entries.AppendLine();
                entries.Append(line.Length > 84 ? line.Substring(0, 83) + "…" : line);
            }
            recentLog.text = entries.ToString();
            recentLog.resizeTextForBestFit = true;
            recentLog.resizeTextMinSize = 9;
            recentLog.resizeTextMaxSize = 13;
            recentLog.transform.parent.gameObject.SetActive(true);
        }

        private Button ShotButton(RectTransform controls, string name, string icon, Color color, string tooltip, Action click)
        {
            var button = HudWidgets.Button(controls, name, "", click, label: false);
            var glyph = HudWidgets.Rect(button.transform, "Icon");
            HudWidgets.Anchor(glyph, 0.5f, 0.5f);
            glyph.sizeDelta = new Vector2(22, 22);
            var image = glyph.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("Lucide/" + icon);
            image.color = color;
            image.raycastTarget = false;
            var hint = button.gameObject.AddComponent<HudHint>();
            hint.Show = ShowHint;
            hint.Explanation = tooltip;
            return button;
        }

        internal void ConfigureWeaponChoices(Action cycle, Action heat, Action flak)
        {
            weaponRow = HudWidgets.Rect(shot, "Weapon choices");
            weaponRow.SetSiblingIndex(1);
            weaponRow.gameObject.AddComponent<HorizontalLayoutGroup>().spacing = 3;
            weaponRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 26;
            weaponChoice = HudWidgets.Button(weaponRow, "Cycle weapon", "", cycle);
            heatChoice = HudWidgets.Button(weaponRow, "Assign heat rolls", "", heat);
            flakChoice = HudWidgets.Button(weaponRow, "Assign flak rolls", "", flak);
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
            if (selected && alternate) weaponChoice.GetComponentInChildren<Text>().text = WeaponLabel(preview.Mode);
            if (heat) heatChoice.GetComponentInChildren<Text>().text = $"HT {preview.Allocation.Heat}";
            if (flak) flakChoice.GetComponentInChildren<Text>().text = $"FLK {preview.Allocation.Flak}";
            bool show = selected && (alternate || heat || flak);
            bool changed = weaponRow.gameObject.activeSelf != show;
            weaponRow.gameObject.SetActive(show);
            if (changed || show) LayoutShot();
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
            supportText = HudWidgets.Label(support, "Electronic readout", "", 14);
            specialRow = Panel("Special combat actions");
            HudWidgets.Anchor(specialRow, 0.5f, 0);
            supportTag = HudWidgets.Button(specialRow, "Designate TAG", "TAG", tag);
            supportNarc = HudWidgets.Button(specialRow, "Fire Narc", "Narc", narc);
            supportArtillery = HudWidgets.Button(specialRow, "Aim artillery", "Artillery", artillery);
            supportProbe = HudWidgets.Button(support, "Scan with probe", "Probe", probe);
            supportHoming = HudWidgets.Button(specialRow, "Aim Arrow IV homing", "Homing", homing);
            supportGuide = HudWidgets.Button(specialRow, "Guide Arrow IV", "Guide", guide);
            specialButtons = new[] { supportTag, supportNarc, supportArtillery, supportHoming, supportGuide, supportProbe };
            specialRow.gameObject.SetActive(false);
            modeEcm = HudWidgets.Button(support, "Select ECM", "ECM", () => mode(ElectronicMode.Ecm));
            modeEccm = HudWidgets.Button(support, "Select ECCM", "ECCM", () => mode(ElectronicMode.Eccm));
            modeSplit = HudWidgets.Button(support, "Split angel ECM", "Split", () => mode(ElectronicMode.Split));
            inspectionButtons = new[] { supportProbe, modeEcm, modeEccm, modeSplit };
            support.gameObject.SetActive(false);
        }

        internal void ShowSupport(string status, string details, bool tag, bool narc, bool artillery, bool probe, ElectronicMode? mode, bool angel, bool homing, bool guide)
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
                if (x > panelWidth - 94) { x = 4; rowY += touch + 3; }
                HudWidgets.Place((RectTransform)button.transform, x, rowY + 3, 89, touch);
                x += 92;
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
            float specialWidth = expanded ? Mathf.Min(width - 20, 8 + specialCount * (Mathf.Max(82, touch) + 3)) : 0;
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
            LayoutShot(rebuild: false);
        }

        internal void ShowProbeScan(UnitState target) =>
            ShowExplanation($"Probe contact\n{Details(target)}");

        internal void ConfigureOverheat(Action<int> change)
        {
            overheatRow = HudWidgets.Rect(shot, "Overheat");
            overheatRow.SetSiblingIndex(1);
            var row = overheatRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 3;
            overheatRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 23;
            overheatMinus = HudWidgets.Button(overheatRow, "Decrease overheat", "−", () => change(-1));
            overheatLabel = HudWidgets.Label(overheatRow, "Overheat value", "OV 0", 12, Amber);
            overheatLabel.alignment = TextAnchor.MiddleCenter;
            overheatPlus = HudWidgets.Button(overheatRow, "Increase overheat", "+", () => change(1));
            overheatRow.gameObject.SetActive(false);
        }

        internal void ShowOverheat(int value, int maximum)
        {
            bool show = maximum > 0;
            bool changed = overheatRow.gameObject.activeSelf != show;
            overheatRow.gameObject.SetActive(show);
            overheatMinus.interactable = value > 0;
            overheatPlus.interactable = value < maximum;
            overheatLabel.text = $"OV {value} / {maximum}";
            if (changed) LayoutShot();
        }

        internal void ConfigureGroundFixture(Action show) => showGroundFixture = show;

        internal void ConfigureBattleEnd(Action restart)
        {
            battleEnd = Panel("Battle result");
            HudWidgets.Anchor(battleEnd, 0.5f, 0.5f);
            battleEnd.sizeDelta = new Vector2(250, 105);
            battleEndLabel = HudWidgets.Label(battleEnd, "Battle outcome", "", 24, Amber);
            HudWidgets.Place(battleEndLabel.rectTransform, 10, 6, 230, 42);
            HudWidgets.Place((RectTransform)HudWidgets.Button(battleEnd, "Return to battlefield", "Return", HideBattleEnd).transform, 8, 50, 112, 46);
            HudWidgets.Place((RectTransform)HudWidgets.Button(battleEnd, "Restart battle", "Restart", restart).transform, 130, 50, 112, 46);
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
            string heat = attack.HeatOnHit > 0 ? $" · Heat {attack.HeatOnHit}" : "";
            string self = attack.SelfOnHit > 0 || attack.SelfOnMiss > 0
                ? $"\nSelf damage {attack.SelfOnHit} on hit / {attack.SelfOnMiss} on miss" : "";
            SetShotText($"{target}\n{kind}\nTN {attack.Number}  ·  Hit {attack.Hits / 36.0:P1}\nDamage on hit {DamageRange(attack.MinimumDamageOnHit, attack.TargetDamage)}{heat}{self}");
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
            if (changed) shotText.text = content;
            LayoutShot(changed);
        }

        private void LayoutShot(bool rebuild = true)
        {
            if (!shot.gameObject.activeSelf) return;
            if (rebuild) LayoutRebuilder.ForceRebuildLayoutImmediate(shot);
            float barsTop = actionBarRect != null && actionBarRect.gameObject.activeSelf ? PanelTop(actionBarRect) + 6 : 0;
            if (specialRow != null && specialRow.gameObject.activeSelf) barsTop = PanelTop(specialRow) + 6;
            float scale = Mathf.Min(AttackPanelScale(new Vector2(width, height), shot.rect.size, touch),
                Mathf.Max(1, height - barsTop - 6) / Mathf.Max(1, shot.rect.height));
            shot.localScale = new Vector3(scale, scale, 1);
            float center = Mathf.Max(height * 0.35f, barsTop + shot.rect.height * scale / 2);
            shot.anchoredPosition = new Vector2(0, center - height * 0.35f);
        }

        private static float PanelTop(RectTransform panel) => panel.anchoredPosition.y + panel.rect.height;

        internal static float AttackPanelScale(Vector2 viewport, Vector2 panel, float target)
        {
            float maxHeight = 2 * Mathf.Max(1, viewport.y * 0.35f - target - 24);
            return Mathf.Min(1, Mathf.Max(1, viewport.x - 20) / Mathf.Max(1, panel.x),
                maxHeight / Mathf.Max(1, panel.y));
        }

        internal void SetShotConfirm(bool canConfirm) => declareShot.interactable = canConfirm;

        internal string AttackTip(AttackPreview attack)
        {
            if (!attack.Legal) return "0.0% · 0 DMG";
            var outcome = attack.Outcome(turn.Method);
            if (turn.Method == AttackMethod.Standard && !attack.FlakAvailable)
                return CompactAttack(attack.HitChance(turn.Method), attack.MinimumDamageOnHit, attack.MaximumDamage) + HeatTip(attack);
            return CompactAttack(outcome.DamageChance, outcome.MinimumDamage, outcome.MaximumDamage) + HeatTip(attack);
        }

        private static string HeatTip(AttackPreview preview) => preview.MaximumHeat > 0 ? $" · {preview.MaximumHeat} HT" : "";

        internal static string CompactAttack(double odds, int min, int max) =>
            $"{odds * 100:F1}% · {DamageRange(min, max)} DMG";

        private static string DamageRange(int min, int max) => min == max ? max.ToString() : $"{min}–{max}";

        internal void ShowFloatingAttack(Vector3 screen, string value, float clearancePixels = 28)
        {
            var rect = (RectTransform)floatingAttack.transform.parent;
            bool visible = value != null && screen.z > 0 && screen.x >= 0 && screen.x <= Screen.width && screen.y >= 0 && screen.y <= Screen.height;
            rect.gameObject.SetActive(visible);
            if (!visible) return;
            floatingAttack.text = value;
            float tipWidth = Mathf.Min(width - 8, floatingAttack.preferredWidth + 10), tipHeight = 21;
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
            float dockTop = height - dockHeight - 10;
            bool overStatus = tipX + tipWidth > width + turnPanel.anchoredPosition.x - turnPanel.rect.width;
            bool overCard = card.Root.gameObject.activeSelf && tipX < card.Root.rect.width + 10;
            if ((overStatus || overCard) && tipY + tipHeight > dockTop) tipY = dockTop - tipHeight - 5;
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
                float panelWidth = shot.rect.width * shot.localScale.x;
                float panelHeight = shot.rect.height * shot.localScale.y;
                var panel = new Rect((width - panelWidth) * 0.5f, height * 0.65f - shot.anchoredPosition.y - panelHeight * 0.5f,
                    panelWidth, panelHeight);
                if (new Rect(tipX, tipY, tipWidth, tipHeight).Overlaps(panel))
                    tipY = Mathf.Max(4, panel.yMin - tipHeight - 5);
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
                    foreach (var entry in events) Paragraph(entry);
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
                    AddButton("Decrease UI scale", "UI −", () => ChangeScale(-0.1f), 0, 0.48f);
                    AddButton("Increase UI scale", $"UI +   {userScale:P0}", () => ChangeScale(0.1f), 0.5f, 0.5f);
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
            float maxHeight = Mathf.Clamp(height - dockHeight - 28, header + 55, 415);
            float drawerHeight = Mathf.Min(maxHeight, header + Mathf.Max(42, drawerCursor) + 8);
            HudWidgets.Place(drawer, -10, 8, drawerWidth, drawerHeight);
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
            float buttonWidth = Mathf.Max(touch, inner * proportion);
            var button = HudWidgets.Button(drawerContent, name, caption, activate);
            var rect = (RectTransform)button.transform;
            HudWidgets.Place(rect, Mathf.Min(inner - buttonWidth, inner * x), drawerCursor, buttonWidth, touch);
            drawerRows.Add(rect);
            return button;
        }

        private void Paragraph(string value, bool movementGlyph = false)
        {
            var label = movementGlyph ? HudWidgets.Label<MovementGlyphText>(drawerContent, "Entry", value, 15) :
                HudWidgets.Label(drawerContent, "Entry", value, 15);
            label.alignment = TextAnchor.UpperLeft;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var inner = drawerWidth - 20;
            HudWidgets.Place(label.rectTransform, 2, drawerCursor + 3, inner, 0);
            float lines = label.preferredHeight;
            float rowHeight = Mathf.Max(30, lines + 14);
            HudWidgets.Place(label.rectTransform, 2, drawerCursor + 3, inner, rowHeight);
            drawerRows.Add(label.rectTransform);
            drawerCursor += rowHeight;
        }

        private void ChangeScale(float amount)
        {
            userScale = Mathf.Clamp(userScale + amount, 0.8f, 1.3f);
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
            text.AppendLine($"{TacticalUnitCard.UnitType(profile)} · {state.Team} · PV {profile.Pv}");
            if (profile.IsPrototype) text.AppendLine("Prototype values. No official variant statistics are claimed.");
            text.AppendLine($"Hex ({column},{row})" + (profile.HasFacing ? $" · {state.Facing}" : ""));
            if (profile.IsVtol) text.AppendLine(state.Altitude is { } level ? $"Altitude level {level}" : "Landed");
            text.AppendLine((state.MaxArmor > 0 ? $"Armor {state.Readout.Armor}/{state.MaxArmor} · " : "") +
                $"Structure {state.Readout.Structure}/{state.MaxStructure}");
            if (state.NarcMarkedBy.HasValue) text.AppendLine("Narc beacon attached");
            if (!string.IsNullOrEmpty(definition.Network)) text.AppendLine($"C3 network {definition.Network}");
            int radius = ElectronicRules.CoverageRadius(state);
            if (radius > 0) text.AppendLine($"Electronic mode {state.ElectronicMode} · {radius} hexes");
            if (ElectronicRules.ProbeRadius(state) is var probe && probe > 0) text.AppendLine($"Probe range {probe} hexes");
            text.AppendLine($"Skill {profile.Skill} · Size {profile.Size} · {TacticalUnitCard.MovementStats(state)} · {TacticalUnitCard.TmmStats(state, includeJump: true)}");
            if (definition.Munitions != SpecialMunitions.None) text.AppendLine($"Equipped ammo: {definition.Munitions}");
            text.AppendLine(TacticalUnitCard.DamageStats(state) + (state.TracksHeat ? $" · Overheat {state.Overheat}" : ""));
            if (profile.IsVehicle) text.AppendLine($"Motive hits {state.MotiveHits}" + (state.CrewStunned ? " · Crew stunned" : ""));
            if (state.WeaponAttackPenalty > 0)
                text.AppendLine($"Weapon TN <color=#F08080>+{state.WeaponAttackPenalty}</color>");
            if (profile.FireControlPenalty > 0) text.AppendLine($"Profile fire control +{profile.FireControlPenalty} TN");
            if (state.TracksHeat) text.AppendLine($"Heat {state.Readout.Heat}");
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
            flightCaption = HudWidgets.Label(flightBar, "Altitude readout", "", 13, Amber);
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

        internal void CreateMovementBar(Action undo, Action cancel)
        {
            movementBar = Panel("Movement actions");
            HudWidgets.Anchor(movementBar, 0.5f, 0.5f);
            movementBar.pivot = new Vector2(0.5f, 1);
            undoButton = MovementButton("Undo", "←", Amber, undo);
            var button = MovementButton("Cancel", "X", HudWidgets.Damage, cancel);
            HudWidgets.Anchor((RectTransform)button.transform, 1, 1);
            HideMovementBar();
        }

        private Button MovementButton(string name, string glyph, Color color, Action actionForButton)
        {
            var button = HudWidgets.Button(movementBar, name, glyph, actionForButton, color);
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = 26;
            button.targetGraphic.color = HudWidgets.Graphite;
            return button;
        }

        internal void PlaceMovementBar(Vector3 screen, bool canUndo)
        {
            if (screen.z <= 0 || screen.x < 0 || screen.x > Screen.width || screen.y < 0 || screen.y > Screen.height)
            {
                HideMovementBar();
                return;
            }
            movementBar.gameObject.SetActive(true);
            movementBar.sizeDelta = new Vector2(touch * 2, touch);
            for (int i = 0; i < 2; i++) ((RectTransform)movementBar.GetChild(i)).sizeDelta = Vector2.one * touch;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out var local);
            Rect bounds = canvasRect.rect;
            float bottom = bounds.yMin + touch;
            if (actionBarRect != null && actionBarRect.gameObject.activeSelf &&
                Mathf.Abs(local.x) < actionBarRect.rect.width / 2 + touch)
                bottom += actionBarRect.rect.height + 13;
            if (flightBar != null && flightBar.gameObject.activeSelf && Mathf.Abs(local.x) < flightBar.rect.width / 2 + touch)
                bottom = Mathf.Max(bottom, bounds.yMin + flightBar.anchoredPosition.y + flightBar.rect.height + touch + 4);
            movementBar.anchoredPosition = new Vector2(Mathf.Clamp(local.x, bounds.xMin + touch, bounds.xMax - touch),
                Mathf.Clamp(local.y, bottom, bounds.yMax));
            if (undoButton.interactable != canUndo)
            {
                undoButton.interactable = canUndo;
                undoButton.GetComponentInChildren<Text>().color = canUndo ? Amber : HudWidgets.Secondary;
            }
        }

        internal void HideMovementBar() => movementBar.gameObject.SetActive(false);
    }
}
