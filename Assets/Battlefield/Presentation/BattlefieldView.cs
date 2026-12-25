using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView : MonoBehaviour
    {
        [SerializeField] private TextAsset terrainCatalog;
        [SerializeField] private Shader terrainShader;
        [SerializeField] private Camera viewCamera;

        [Serializable] private sealed class Catalog { public Terrain[] terrains; }
        [Serializable] private sealed class Terrain
        {
            public string id;
            public string label;
            public float[] color;
        }

        private readonly Dictionary<string, Terrain> terrains = new();
        private readonly Dictionary<string, Material> materials = new();
        private Mesh mesh, terrainMesh;
        private Texture2D border;
        private Material highlight;
        private BattlefieldMap map;
        private MapSize currentSize;
        private BattlefieldFixture fixture;
        private TransportBay? loadingBay;
        private UnitState unloadingPassenger;
        private readonly List<Hex> transportTiles = new();
        private AttackMethod nextAttackMethod = AttackMethod.Standard;
        private bool nextAlternateAmmunition = true;
        private bool nextPilotAbilities = true;
        private BattlefieldUnits units;
        private MovementInteraction movement;
        private Pointer facingPointer;
        private Hex? previousHover, previousTerrainSelection;
        private float lastUnitClick = float.NegativeInfinity;
        private Vector2 rightPress;
        private bool rightCaptured, rightDragged;
        private float rightPressedAt;
        private const float RightClickSeconds = 0.35f;
        private const float RightDragThresholdSquared = 16f;
        private bool rightStartedOverUi, middleStartedOverUi;
        private const int UnitPickingLayer = 2; // Ignore Raycast unless the unit mask is explicit.
        private GameObject terrainRoot;
        private PrototypeHud hud;
        private LineRenderer sightLine;
        private Material sightInk;
        private UnitPiece shotTarget, clickedMeleeTarget;
        private MovementPlan highlightedPlan;
        private bool highlightedContact;
        private readonly System.Collections.Generic.List<UnitPiece> contactHighlights = new();
        private bool physicalSelected, shotLegal, selectionPending, originNeedsClick;
        private readonly MovementAnimation animation = new();
        internal MovementAnimation Animation => animation;
        private Hex? shotBuilding;
        private AttackPreview? buildingPreview;
        private int overheat;
        private WeaponMode weaponMode;
        private bool humanTroSelected, swordsmanCritical;
        private int? heatRolls, flakRolls;
        private readonly List<WeaponMode> legalWeaponModes = new();
        private Material explosionInk;
        private CombatFeedback combatFeedback;
        private UnitPiece tipTarget;
        private UnitState tipAttacker;
        private bool tipPhysical;
        private UnitState weaponAvailabilityActor;
        private bool weaponAvailable;
        private string tipText;
        private Bounds bounds;
        private Vector3 focus;
        private float yaw, tilt = 55f, zoom;
        private float? targetingZoom, zoomGoal;
        private Vector3? focusGoal;
        private float zoomStart, zoomElapsed, focusElapsed;
        private Vector3 focusStart;
        private const float TargetCameraSeconds = 0.28f;
        private Hex? selected;
        private MeshRenderer selectedRenderer;
        internal const float ElevationStep = 0.775f;
        private const int TerrainLayer = 0;

        private OptionalBattleRules nextOptionalRules = OptionalBattleRules.All;
        private static bool AcceptsPlayerInput => Application.isEditor || Application.isFocused;

        private void Awake()
        {
            if (AutomatedBattleCommandLine.Active) { enabled = false; return; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (Application.isFocused) RememberPlayerWindow();
#endif
            DatabaseOverrides.Initialize();
            parallaxLibrary = Resources.Load<ParallaxTerrainLibrary>(ParallaxTerrainLibrary.ResourceKey);
            mesh = HexGeometry.CreateMesh();
            terrainMesh = StaticTerrainInstalled ? HexGeometry.CreateMesh(separateWalls: true) : mesh;
            border = HexGeometry.BakeBorder();
            foreach (var entry in JsonUtility.FromJson<Catalog>(terrainCatalog.text).terrains)
            {
                terrains.Add(entry.id, entry);
                materials.Add(entry.id, CreateMaterial(new Color(entry.color[0], entry.color[1], entry.color[2])));
            }
            highlight = CreateMaterial(PrototypeHud.Amber);
            hud = PrototypeHud.Create(transform, ShowMap,
                piece => SelectUnit(piece, Time.unscaledTime), FocusUnit,
                level => ShowMap(currentSize, 0, level), AdvanceTurnControl, skip => CombatShortcut(skip), CancelTarget,
                ChangeOverheat, CycleWeaponMode, () => CycleDesignation(true), () => CycleDesignation(false), TogglePilotChoice);
            hud.ConfigureArmyBuilder(CurrentArmyRules, StartArmyBattle);
            ConfigureTacticalBattles();
            ConfigureBattleSaves();
            ConfigureTutorials();
            ConfigureTacticalSettings();
            hud.ConfigureMissions(ShowMissionFixture);
            ConfigureSupport();
            hud.ConfigureReactions(RespondToReaction, () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.Reactions));
            hud.ConfigureSplitFire(FocusSplitTarget, EditSplitPoints, RemoveSplitTarget,
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.SplitFire),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.UiReview));
            ConfigureBsp();
            ConfigureEnvironment();
            hud.ConfigureOptionalRules(() => nextOptionalRules, flag => nextOptionalRules ^= flag,
                () => ShowMap(MapSize.Large, 0, scenario: BattlefieldFixture.OptionalRules),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.RulesFollowup));
            hud.ConfigureComplianceFixture(() => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.Compliance));
            ConfigureUrban();
            ConfigureBridges();
            hud.ConfigureStreets(ShowStreetFixture);
            hud.ConfigureShowcases(
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.StreetShowcase),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.WaterBridgeShowcase),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.UrbanBridgeShowcase));
            if (Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/VehicleMappings") != null)
                hud.ConfigureVehicleShowcase(ShowVehicleShowcase);
            ConfigureRazgriz();
            ConfigureStaticTerrain();
            hud.ConfigureBattleEnd(() => ShowMap(currentSize, 0, scenario: fixture));
            ConfigureMovementAi();
            hud.ConfigureMixedFixtures(ShowGroundFixture, () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AirSupport));
            hud.ConfigureAlternateAmmunition(() => nextAlternateAmmunition,
                () => nextAlternateAmmunition = !nextAlternateAmmunition,
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.Ammunition));
            hud.ConfigurePilotAbilities(() => nextPilotAbilities, () => nextPilotAbilities = !nextPilotAbilities,
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.PilotAbilities));
            units = new BattlefieldUnits(mesh, terrainShader);
            movement = new MovementInteraction(units, hud, transform, viewCamera, ElevationStep, animation, EnsureActingSelection, BridgeDeckRenderer, RampRestHeight);
            animation.RampRestHeight = RampRestHeight;
            animation.RampTransitHeight = RampTransitHeight;
            animation.Speed = (PlaybackSpeed)Mathf.Clamp(PlayerData.GetInt("AlphaStrike.Animation", 1), 0, 3);
            hud.ConfigureAutomation(AutomationMenu, ToggleAutomationPause, TerminateAutomation);
            hud.ConfigureGeneratedShowcases(ShowGeneratedShowcase);
            hud.ConfigureMapEditor(OpenMapEditor);
            hud.ConfigureDatabaseEditor(OpenDatabaseEditor, OpenPaintEditor);
            hud.ConfigureScenarioEditor(OpenScenarioEditor, () => scenarioPlaytest);
            ConfigureScenarioBrowser();
            Application.wantsToQuit += ConfirmMapQuit;
            hud.CreateActions(ActionReason, ExecuteAction, IsActionSelected, () => SpeedLabel(animation.Speed), CycleSpeed);
            hud.ConfigureAttackMethod(() => nextAttackMethod, () =>
            {
                nextAttackMethod = (AttackMethod)(((int)nextAttackMethod + 1) % 3);
            });
            var line = new GameObject("Combat sight line", typeof(LineRenderer));
            line.transform.SetParent(transform, false);
            sightLine = line.GetComponent<LineRenderer>();
            sightInk = new Material(Resources.Load<Shader>("MovementInk"));
            explosionInk = new Material(sightInk);
            combatFeedback = gameObject.AddComponent<CombatFeedback>();
            combatFeedback.ParticlesEnabled = settings?.particles ?? true;
            combatFeedback.Initialize(explosionInk);
            animation.Feedback = combatFeedback;
            sightLine.sharedMaterial = sightInk;
            sightLine.positionCount = 2;
            sightLine.textureMode = LineTextureMode.Stretch;
            sightLine.widthMultiplier = 0.065f;
            sightLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ClearShot();
            ShowMap(MapSize.Small);
            ConfigureCatalogFixtures();
            var args = Environment.GetCommandLineArgs();
            bool showcase = Array.IndexOf(args, "-vehicle-showcase") >= 0;
            bool benchmark = AtlasBenchmark.Requested(args);
            if (showcase &&
                Resources.Load<TextAsset>($"{MechCelPreview.ResourceRoot}/VehicleMappings") != null)
                ShowVehicleShowcase();
            bool mechScaleShowcase = Array.IndexOf(args, "-mech-scale-showcase") >= 0;
            if (mechScaleShowcase) ShowMechScaleShowcase();
            StartStaticTerrainCommand();
            hud.ConfigureMainMenu(ReturnTacticalMenu);
            if (!Application.isEditor && benchmark)
                StartCoroutine(gameObject.AddComponent<AtlasBenchmark>().Measure(this));
            else if (!Application.isEditor && !showcase && !mechScaleShowcase && Array.IndexOf(args, StaticTerrainBenchmarkFlag) < 0 &&
                     Array.IndexOf(args, StaticTerrainShowcaseFlag) < 0)
                hud.OpenMainMenu();
        }

        private Material CreateMaterial(Color color)
        {
            var material = new Material(terrainShader) { enableInstancing = true };
            material.SetTexture("_BaseMap", border);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.08f);
            return material;
        }

        private void ShowMap(MapSize size) => ShowMap(size, 0);

        internal bool HasPrivateModels => units.HasModels;

        internal void ShowGroundFixture() => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.MixedGround);

        internal void ShowBenchmark(int count) => ShowMap(MapSize.Large, count);

        internal int CountVisibleUnits()
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(viewCamera);
            int visible = 0;
            foreach (var unit in units.Visuals)
                if (GeometryUtility.TestPlanesAABB(planes, unit.GetComponent<BoxCollider>().bounds)) visible++;
            return visible;
        }

        private void ShowMap(MapSize size, int benchmarkCount, int elevationTestStart = 0, BattlefieldFixture scenario = BattlefieldFixture.Regular,
            MapDocument editPreview = null, BattleResume resumed = null)
        {
            if (animation.Busy) return;
            foreach (var terrain in terrains.Values)
            {
                var color = new Color(terrain.color[0], terrain.color[1], terrain.color[2]);
                materials[terrain.id].SetColor("_BaseColor", SupplementalDatabase.TerrainColor(terrain.id, color));
            }
            RecoverScenarioDifficulty(scenario);
            StopAutomation();
            movement.Cancel();
            ResetTransportChoice();
            missionScanAim = false;
            ClearShot();
            previousHover = previousTerrainSelection = null;
            DetachMapVisualEvents();
            if (terrainRoot != null)
            {
                terrainRoot.SetActive(false);
                Destroy(terrainRoot);
            }
            ClearRazgrizPlacements();
            currentSize = size;
            fixture = scenario;
            var scenarioSetup = scenario == BattlefieldFixture.ConstructedArmy ? constructedBattle?.Scenario : null;
            var rules = scenario == BattlefieldFixture.ConstructedArmy ? constructedBattle?.Rules : null;
            var normal = new BattlefieldEnvironment(scenarioSetup?.Environment ?? rules?.Environment ?? nextEnvironmentEnabled,
                fireRules: scenarioSetup?.Fire ?? rules?.Fire ?? true);
            var army = scenario == BattlefieldFixture.ConstructedArmy ? constructedBattle :
                scenario == BattlefieldFixture.Mission ? missionFixture : null;
            if (army?.CampaignWeather is { } weather) normal = weather.Create(rules?.Environment ?? true, rules?.Fire ?? true);
            generatedBoard = army?.Generated;
            editedBoard = editPreview ?? resumed?.VisualMap ?? army?.Edited ??
                (scenario == BattlefieldFixture.VehicleShowcase ? VehicleShowcaseMap() : null);
            editingPreview = editPreview != null;
            IReadOnlyList<MissionSite> missionSites = null;
            var boardFixture = MovementAiBoard(scenario);
            map = resumed?.Turn.CheckpointMap ?? (editedBoard != null ? editedBoard.Create(editingPreview ? null : army?.Mission, normal, out missionSites,
                editingPreview ? OptionalBattleRules.All : constructedRules.Item5) :
                generatedBoard != null ? generatedBoard.Create(army.Mission, normal, out missionSites,
                scenario == BattlefieldFixture.ConstructedArmy ? constructedRules.Item5 : nextOptionalRules) : boardFixture switch
            {
                BattlefieldFixture.Tutorial => BattlefieldMap.Create(size, hex => hex.ToOffset() == (4, 7)
                    ? new Tile("woods", 0) : new Tile("clear", 0), normal),
                BattlefieldFixture.AiOpen or BattlefieldFixture.MechScaleShowcase => BattlefieldMap.Create(size, _ => new Tile("clear", 0), normal),
                BattlefieldFixture.AiCombatPriority => BattlefieldMap.Create(size, _ => new Tile("clear", 0), normal),
                BattlefieldFixture.AiCombinedArms => BattlefieldMap.Create(size, hex => hex.ToOffset() switch
                {
                    (9, 7) or (9, 8) or (10, 8) or (11, 7) => new Tile("clear", 3),
                    (8, 9) or (9, 9) or (10, 11) or (12, 12) => new Tile("woods", 0),
                    (15, 12) or (16, 12) or (16, 13) => new Tile("water", -1),
                    _ => new Tile("clear", 0)
                }, normal),
                BattlefieldFixture.AiHeatFinishing => BattlefieldMap.Create(size, _ => new Tile("clear", 0), normal),
                BattlefieldFixture.AiHeatCooling => BattlefieldMap.Create(size, hex => hex.ToOffset() switch
                {
                    (5, 9) or (5, 10) or (6, 10) or (6, 11) => new Tile("water", -1),
                    (7, 10) or (7, 11) or (8, 11) => new Tile("woods", 0),
                    _ => new Tile("clear", 0)
                }, normal),
                BattlefieldFixture.AiCombatMixed => BattlefieldMap.Create(size, hex => hex.ToOffset() switch
                {
                    (8, 8) => new Tile("woods", 0),
                    (9, 8) or (9, 9) => new Tile("clear", 2),
                    _ => new Tile("clear", 0)
                }, normal),
                BattlefieldFixture.StaticTerrainShowcase => StaticTerrainFixture(normal),
                BattlefieldFixture.Regular => BattlefieldMap.CreateFixture(size, normal),
                BattlefieldFixture.Compliance => CreateComplianceMap(size, normal),
                BattlefieldFixture.Reactions or BattlefieldFixture.CatalogHistorical or BattlefieldFixture.CatalogUnrestricted
                    or BattlefieldFixture.ConstructedArmy =>
                    BattlefieldMap.Create(size, _ => new Tile("clear", 0), normal),
                BattlefieldFixture.RulesFollowup => BattlefieldMap.Create(size, hex =>
                {
                    var (col, row) = hex.ToOffset();
                    if (col == 3 && row is >= 4 and <= 10) return new Tile("paved", 0);
                    if (col is >= 8 and <= 11 && row is >= 3 and <= 6)
                        return new Tile("water", col == 9 ? -4 : -2);
                    return new Tile("clear", 0);
                }, normal),
                BattlefieldFixture.OptionalRules => BattlefieldMap.Create(size, hex =>
                    new Tile(hex.ToOffset() is (4, 6) or (5, 6) ? "woods" :
                        hex.ToOffset() is (5, 8) or (6, 8) or (7, 8) ? "planted-fields" : "clear", 0), normal),
                BattlefieldFixture.Ammunition => BattlefieldMap.Create(size, _ => new Tile("clear", 0),
                    new BattlefieldEnvironment(nextEnvironmentEnabled, light: BattlefieldLight.Dusk)),
                BattlefieldFixture.SplitFire => BattlefieldMap.Create(size, _ => new Tile("clear", 0), normal),
                BattlefieldFixture.Storm or BattlefieldFixture.LowGravity => EnvironmentalFixture(scenario),
                BattlefieldFixture.Urban or BattlefieldFixture.UrbanFire => UrbanFixture(scenario == BattlefieldFixture.UrbanFire),
                BattlefieldFixture.RiverBridges or BattlefieldFixture.AiAirlift => BridgeFixture(),
                BattlefieldFixture.Streets or BattlefieldFixture.StreetShowcase => StreetFixture(normal),
                BattlefieldFixture.WaterBridgeShowcase => WaterBridgeShowcase(normal),
                BattlefieldFixture.UrbanBridgeShowcase => UrbanFixture(false, overpass: true, showcase: true),
                BattlefieldFixture.RazgrizShowcase => RazgrizFixture(normal),
                BattlefieldFixture.UrbanOverpass => UrbanFixture(false, overpass: true),
                _ => BattlefieldMap.CreateGroundFixture(normal)
            });
            SetManualAiDifficulty(scenarioSetup?.AlliedAi == true && !scenarioSetup.EnemyAi ? scenarioSetup.AlliedDifficulty :
                army == null ? AiDifficulty.Normal : TacticalAiAllied ? army.Automation.Allied : army.Automation.Enemy);
            if (editedBoard == null && generatedBoard == null && army?.Mission is { } mission)
                map = MissionBoard.Create(size, mission, normal, out missionSites,
                    optional: scenario == BattlefieldFixture.ConstructedArmy ? constructedRules.Item5 : nextOptionalRules);
            var settings = scenario == BattlefieldFixture.ConstructedArmy ? constructedRules :
                (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled, nextOptionalRules);
            var optionalRules = settings.Item5;
            if (scenario is BattlefieldFixture.AiCombatPriority or BattlefieldFixture.AiCombatMixed or BattlefieldFixture.AiHeatFinishing)
                optionalRules &= ~(OptionalBattleRules.ForcedWithdrawal | OptionalBattleRules.Morale);
            units.Reset(transform, map, ElevationStep, benchmarkCount, UnitPickingLayer, elevationTestStart,
                scenario == BattlefieldFixture.SplitFire ? AttackMethod.MultipleAttackRolls : settings.Item1,
                boardFixture, settings.Item2, settings.Item3, settings.Item4, bspBudgets[bspTier], optionalRules,
                scenario == BattlefieldFixture.CatalogHistorical ? historicalLineup :
                scenario == BattlefieldFixture.CatalogUnrestricted ? unrestrictedLineup :
                scenario == BattlefieldFixture.VehicleShowcase ? VehicleShowcaseLineup() : null,
                army, missionSites, empty: editingPreview, resumed: resumed?.Turn);
            selected = null;
            selectedRenderer = null;
            hud.Inspect(null, null);
            terrainRoot = new GameObject("Terrain");
            urbanTerrain.Clear();
            evolvingTerrain.Clear();
            waterColliders.Clear();
            waterViews.Clear();
            terrainRoot.transform.SetParent(transform, false);
            PrepareEditedSurface();
            int lowestElevation = 0;
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
                lowestElevation = Mathf.Min(lowestElevation, map[Hex.FromOffset(column, row)].Elevation);
            // The shared mesh extends down one local unit. Positive scaling preserves its face winding.
            terrainBaseHeight = lowestElevation * ElevationStep - TerrainFoundation;
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                var tile = map[hex];
                var (x, z) = hex.ToPlane();
                var cell = new GameObject($"Hex {column},{row}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                cell.layer = TerrainLayer;
                cell.transform.SetParent(terrainRoot.transform, false);
                var top = new Vector3((float)x, tile.Elevation * ElevationStep, (float)z);
                cell.transform.localPosition = top;
                cell.transform.localScale = new Vector3(1, top.y - terrainBaseHeight, 1);
                var geometry = RenderMeshFor(hex);
                cell.GetComponent<MeshFilter>().sharedMesh = EditedSurfaceMesh(hex, geometry == mesh ? terrainMesh : geometry);
                var renderer = cell.GetComponent<MeshRenderer>();
                SetTerrainMaterials(renderer, hex, tile);
                evolvingTerrain.Add(hex, renderer);
                if (map.BuildingAt(hex) != null) urbanTerrain.Add(hex, renderer);
                cell.GetComponent<MeshCollider>().sharedMesh = mesh;
                if (row == 0 && column == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                if (tile.TerrainId == "water") RefreshWater(hex, tile);
            }
            CreateUrbanVolumes();
            CreateProceduralStructures();
            CreateEditedFieldworks();
            CreateBridgeVolumes();
            CreateStreets();
            if (visualRamps.Count > 0)
                foreach (var unit in units.Visuals) RestOnBridgeSurface(unit);
            CreateRazgrizVisuals();
            AttachMapVisualEvents();
            CancelBsp();
            if (editingPreview)
            {
                hud.HideBattleEnd();
                hud.SetRoster(units.Visuals);
                hud.ShowTurn(units.Turn);
                hud.ShowUnit(null);
                FocusMap();
                UpdateCamera();
                Physics.SyncTransforms();
                return;
            }
            units.Turn.SupportMinefieldsChanged += DrawBspMines;
            DrawBspMines();
            hud.SetRoster(units.Visuals);
            if (units.Turn.Mission is { } objectiveBattle)
                objectiveBattle.Arrived += unit =>
                {
                    if (resumed != null) units.AddResumedUnit(unit, map, ElevationStep);
                    units.Find(unit)?.SetOutlineOption(this.settings?.outlines ?? true);
                    hud.SetRoster(units.Visuals, resetLog: false);
                    Physics.SyncTransforms();
                };
            units.Turn.DetailedHistoryLogged += hud.RecordBattleEvent;
            combatFeedback.Clear();
            foreach (var piece in units.Visuals) piece.SetOutlineOption(this.settings?.outlines ?? true);
            units.SetHeatPlayback(animation.Speed);
            units.Turn.AttackResolved += result => combatFeedback.Play(result, units.Find(result.Declaration.Target),
                units.Find(result.Declaration.Attacker), animation.Speed,
                result.Declaration.Building is { } building ? AudioPoint(building) + Vector3.up * .65f : null);
            units.Turn.ArtilleryImpact += (hex, radius) => combatFeedback.ArtilleryBurst(
                transform.TransformPoint(MovementOverlay.Position(map, hex, ElevationStep) + Vector3.up * 0.15f), radius, animation.Speed);
            units.Turn.VtolCrashed += state => units.ShowVtolCrash(state, map, animation.Speed, units.Turn.Phase == TurnPhase.Movement);
            units.Turn.UnitDrifted += RefreshBridgeUnitPosition;
            units.Turn.UnitWithdrawn += state => units.RemoveDestroyed(state, PlaybackSpeed.Instant, explosionInk);
            units.Turn.UnitDestroyed += state => units.RemoveDestroyed(state, this.settings?.particles == false ? PlaybackSpeed.Instant : animation.Speed, explosionInk);
            units.Turn.PassengerChanged += RefreshBridgeUnitPosition;
            hud.HideBattleEnd();
            hud.SetMissionViewer(AiSide == Team.Allied ? Team.Enemy : Team.Allied);
            if (resumed != null) ResumeBattle(resumed);
            else if (army?.Automation.Mode is ArmyPlayback.Visual or ArmyPlayback.Accelerated)
                BeginVisualAutomation(army.Automation);
            else units.Turn.RollInitiative();
            hud.ShowTurn(units.Turn);
            lastUnitClick = float.NegativeInfinity;
            hud.ShowUnit(null);
            FocusMap();
            UpdateCamera();
            Physics.SyncTransforms();
            EnsureActingSelection();
            RefreshBsp();
            RefreshReaction();
            RefreshEnvironment();
            RefreshUrban();
        }

        private void FocusMap()
        {
            focus = bounds.center;
            zoom = FitSize();
            focusGoal = null;
            zoomGoal = null;
            targetingZoom = null;
        }

        private float FitSize() => bounds.extents.magnitude * 1.08f / Mathf.Min(viewCamera.aspect, 1f);

        private void Update()
        {
            if (visualAutomation?.Status != AutomatedBattleStatus.Paused) animation.Tick(Time.unscaledDeltaTime);
            hud.UpdateLayout();
            TickTacticalSettings();
            if (AcceptsPlayerInput && !EditorHistoryInput.Typing && !hud.HasMainMenu &&
                Keyboard.current?.f1Key.wasPressedThisFrame == true)
                hud.ShowContextTutorial(TutorialContextReference());
            hud.TickTutorial();
            RefreshTutorialMarker();
            if (hud.TutorialReferenceScreen) return;
            if (hud.HasMainMenu)
            {
                hud.TickMainMenu();
                if (AcceptsPlayerInput && !EditorHistoryInput.Typing && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                    hud.CloseOpenDrawer();
                return;
            }
            if (hud.HasOpenCampaignSetup)
            {
                rightCaptured = false;
                if (facingPointer != null) AbortFacingGesture();
                hud.TickCampaignSetup(AcceptsPlayerInput);
                return;
            }
            if (hud.HasOpenStrategicMap)
            {
                hud.TickStrategicMap(AcceptsPlayerInput);
                return;
            }
            if (hud.HasOpenDatabaseEditor)
            {
                if (AcceptsPlayerInput && Keyboard.current?.escapeKey.wasPressedThisFrame == true) hud.DatabaseBack();
                return;
            }
            if (hud.HasOpenArmyBuilder)
            {
                rightCaptured = false;
                if (facingPointer != null) AbortFacingGesture();
                if (!AcceptsPlayerInput) return;
                bool back = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
                hud.UpdateArmyBuilder(back);
                return;
            }
            if (editingPreview && editorHistory != null && !mapEditorSuspended)
            {
                TickMapEditor();
                return;
            }
            hud.RefreshActions();
            RefreshSupport();
            RefreshBsp();
            RefreshEnvironment();
            RefreshUrban();
            RefreshContactHighlights();
            if (animation.Busy)
            {
                rightCaptured = false;
                hud.ShowFloatingAttack(default, null);
                return;
            }
            TickBattleAutosave();
            TickAutomation();
            if (!AutomatedInput)
            {
                if (selectionPending) EnsureActingSelection();
                if (RunEnemyMovement() || RunEnemyCombat() || RunEnemyEnd()) return;
            }
            if (!AcceptsPlayerInput || EditorHistoryInput.Typing) return;
            Vector2 pan = Vector2.zero;
            float orbit = 0, pitch = 0, scroll = 0;
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            bool rightInput = rightCaptured || mouse?.rightButton.wasPressedThisFrame == true;
            bool escape = keys?.escapeKey.wasPressedThisFrame == true;
            if (keys != null)
            {
                pan.x = Axis(keys.dKey.isPressed || keys.rightArrowKey.isPressed, keys.aKey.isPressed || keys.leftArrowKey.isPressed);
                pan.y = Axis(keys.wKey.isPressed || keys.upArrowKey.isPressed, keys.sKey.isPressed || keys.downArrowKey.isPressed);
                orbit = Axis(keys.eKey.isPressed, keys.qKey.isPressed) * 90 * Time.unscaledDeltaTime;
                if (keys.fKey.wasPressedThisFrame) FocusMap();
                if (escape) CancelInput();
                var events = UnityEngine.EventSystems.EventSystem.current;
                if (!AutomatedInput && !escape && !rightInput && (events == null || events.currentSelectedGameObject == null) &&
                    !keys.altKey.isPressed && !keys.leftMetaKey.isPressed && !keys.rightMetaKey.isPressed)
                {
                    if (keys.tabKey.wasPressedThisFrame && !keys.shiftKey.isPressed)
                    {
                        if (keys.ctrlKey.isPressed) CycleTarget();
                        else HandleTab();
                    }
                    if (!keys.ctrlKey.isPressed)
                    {
                        if (keys.backquoteKey.wasPressedThisFrame) ExecuteAction(BattleAction.Elevation);
                        if (keys.digit1Key.wasPressedThisFrame) hud.PressAction(1);
                        if (keys.digit2Key.wasPressedThisFrame) hud.PressAction(2);
                        if (keys.digit3Key.wasPressedThisFrame) hud.PressAction(3);
                        if (keys.digit4Key.wasPressedThisFrame) hud.PressAction(4);
                        if (keys.digit5Key.wasPressedThisFrame) hud.PressAction(5);
                        if (keys.digit6Key.wasPressedThisFrame) hud.PressAction(6);
                        if (keys.digit7Key.wasPressedThisFrame) hud.PressAction(7);
                        if (keys.digit8Key.wasPressedThisFrame) hud.PressAction(8);
                        if (keys.digit9Key.wasPressedThisFrame) hud.PressAction(9);
                        if (keys.vKey.wasPressedThisFrame) PhysicalShortcut();
                        if (keys.spaceKey.wasPressedThisFrame) CombatShortcut(keys.shiftKey.isPressed);
                    }
                }
            }
            bool rightGesture = false;
            if (mouse != null)
            {
                Vector2 cursor = mouse.position.ReadValue();
                bool mouseOverUi = hud.Contains(cursor);
                Vector2 delta = mouse.delta.ReadValue() * (settings?.pointer ?? 1);
                rightGesture = ReadRightGesture(cursor, delta, mouse.rightButton.wasPressedThisFrame, mouse.rightButton.isPressed,
                    mouse.rightButton.wasReleasedThisFrame, mouseOverUi, !escape, Time.unscaledTime, out var rotation);
                orbit += rotation.x * 0.25f;
                pitch -= rotation.y * 0.2f;
                if (mouse.middleButton.wasPressedThisFrame) middleStartedOverUi = mouseOverUi;
                scroll = ReadCameraWheel(cursor, mouse.scroll.y.ReadValue(), mouseOverUi);
                if (!mouseOverUi)
                {
                    if (mouse.middleButton.isPressed && !middleStartedOverUi)
                        pan -= delta * (2 * zoom / Mathf.Max(1, Screen.height)) / Mathf.Max(0.001f, zoom * Time.unscaledDeltaTime);
                }
            }
            MoveCamera(pan, orbit, pitch, scroll);
            if (AutomatedInput) return;
            if (facingPointer != null && (!facingPointer.added || !facingPointer.enabled)) AbortFacingGesture();
            if (facingPointer != null && !movement.IsHolding(facingPointer.deviceId)) facingPointer = null;
            var pointer = facingPointer ?? Pointer.current;
            if (pointer == null)
            {
                UpdateAttackTip(null);
                return;
            }
            Vector2 position = pointer.position.ReadValue();
            bool overUi = hud.Contains(position);
            var hovered = overUi ? null : Pick(position, out _);
            var hoveredUnit = overUi ? null : PickUnit(position);
            if (supportAim != SupportAim.None && !overUi) PreviewSupport(hoveredUnit?.State.Position ?? hovered, hoveredUnit?.State);
            if (aimBsp && !overUi) PreviewBsp(hoveredUnit?.State.Position ?? hovered, hoveredUnit?.State);
            else if (supportAim == SupportAim.None && loadingBay == null && unloadingPassenger == null && !hud.IsOverShot(position))
            {
                if (movement.AttackIntent != PhysicalAttackIntent.None)
                    movement.HoverContact(hoveredUnit?.State, hovered);
                else movement.Hover(hovered, position, overUi);
                UpdateAttackTip(hoveredUnit);
            }
            if (!rightGesture && !escape && facingPointer == null && !overUi && pointer.press.wasPressedThisFrame)
            {
                if (PressBoard(position, pointer.deviceId, Time.unscaledTime)) facingPointer = pointer;
            }
            if (!rightGesture && !escape && facingPointer != null && pointer.press.wasReleasedThisFrame)
            {
                ReleaseBoard(position, pointer.deviceId);
                facingPointer = null;
            }
            else if (facingPointer != null && !pointer.press.isPressed) AbortFacingGesture();

            if (!Nullable.Equals(previousHover, hovered) || !Nullable.Equals(previousTerrainSelection, selected))
            {
                hud.Inspect(Describe(hovered), Describe(selected));
                previousHover = hovered;
                previousTerrainSelection = selected;
            }
        }

        internal bool PressBoard(Vector2 position, int pointerId, float time, bool inspect = false)
        {
            if (AutomatedInput || animation.Busy || EnemyMovementPending || EnemyCombatPending || hud.Contains(position) || units.Turn.PendingCombatReaction != null) return false;
            var piece = PickUnit(position);
            var hex = Pick(position, out var renderer);
            RecordTutorialSelection(piece);
            if (missionScanAim)
            {
                PickMissionScan(piece?.State, piece?.State.Position ?? hex);
                return false;
            }
            if (ReadBspBoard(piece?.State.Position ?? hex, piece?.State)) return false;
            if (supportAim != SupportAim.None)
            {
                PickSupport(piece?.State.Position ?? hex, piece?.State);
                return false;
            }
            if (loadingBay is { } bay)
            {
                if (piece != null && units.Turn.Embark(movement.Plan, piece.State, bay) ||
                    hex.HasValue && transportTiles.Contains(hex.Value) && TryBoard(hex.Value, bay))
                    CompleteTransportChoice();
                return false;
            }
            if (units.Turn.DismountCarrier != null && units.Turn.FollowingDismount == null)
            {
                if (hex.HasValue && units.Turn.Disembark(unloadingPassenger, hex.Value)) CompleteTransportChoice();
                return false;
            }
            if (movement.ContactPending)
            {
                if (piece != null) movement.ConfirmContact(piece.State);
                return false;
            }
            if (piece != null && (inspect || Keyboard.current?.altKey.isPressed == true))
            {
                SelectUnit(piece, time);
                return false;
            }
            if (movement.Active)
            {
                if (piece != null && piece != units.Selected && Eligible(piece))
                {
                    SelectUnit(piece, time);
                    return false;
                }
                if (piece != null && piece == units.Selected && movement.CanFocusSelection &&
                    movement.Plan.BuildingEntry == null && movement.Plan.MatchesDestination(piece.State.Position))
                {
                    if (originNeedsClick)
                    {
                        originNeedsClick = false;
                        lastUnitClick = time;
                        return false;
                    }
                    if (time - lastUnitClick <= 0.35f)
                    {
                        FocusUnit(piece);
                        lastUnitClick = float.NegativeInfinity;
                        return false;
                    }
                }
                if (movement.AttackIntent != PhysicalAttackIntent.None)
                {
                    if (piece == null && hex.HasValue) movement.PressContact(hex.Value);
                    return false;
                }
                if (piece == units.Selected || (piece == null && hex.HasValue &&
                    (movement.Plan.WaypointCount > 0 || movement.Plan.IsReachable(hex.Value) || movement.Plan.CanPreviewFlight(hex.Value))))
                    return movement.Press(piece != null ? piece.State.Position : hex, position, pointerId, false);
                if (piece != null) SelectUnit(piece, time);
                else
                {
                    ClearSelection();
                    SelectTerrain(hex, renderer);
                }
                return false;
            }
            if (units.Selected != null && units.Turn.IsCombatAttacker(units.Selected.State))
            {
                if (piece != null && piece.State.Team != units.Selected.State.Team)
                {
                    if (splitFire)
                    {
                        bool accepted = SelectSplitTarget(piece);
                        hud.ShowTransportHint(accepted ? null : splitTargets[1] != null
                            ? "Remove a target before adding another."
                            : "No legal allocation for this target.");
                        return false;
                    }
                    if (piece.State.BuildingPosition == BuildingPosition.Interior &&
                        !CombatGeometry.HasAdjacentInteriorSight(map, units.Selected.State, piece.State))
                    {
                        SelectBuilding(piece.State.Position);
                        return false;
                    }
                    if (physicalSelected && shotTarget == piece && clickedMeleeTarget == piece) CombatShortcut(false);
                    else
                    {
                        SelectTarget(piece);
                        if (physicalSelected) clickedMeleeTarget = piece;
                    }
                    return false;
                }
                if (!splitFire && hex.HasValue && map.HasStructureAt(hex.Value) && piece == null)
                {
                    SelectBuilding(hex.Value);
                    return false;
                }
            }
            if (piece != null) SelectUnit(piece, time);
            else
            {
                ClearSelection();
                SelectTerrain(hex, renderer);
            }
            return false;
        }

        internal void ReleaseBoard(Vector2 position, int pointerId) => movement.Release(pointerId, hud.Contains(position));

        private void AdvanceTurnControl()
        {
            if (AutomatedInput || !AcceptsPlayerInput || animation.Busy || EnemyMovementPending || EnemyCombatPending ||
                movement.IsAiming || movement.ContactPending || aimBsp) return;
            var turn = units.Turn;
            ResetTransportChoice();
            bool accepted = turn.Phase switch
            {
                TurnPhase.Initiative => turn.RollInitiative(),
                TurnPhase.Movement => turn.ActiveTeam.HasValue && turn.PassMovementSide(turn.ActiveTeam.Value),
                TurnPhase.Combat => turn.ActiveTeam.HasValue && turn.FinishCombatSide(turn.ActiveTeam.Value),
                TurnPhase.End => turn.AdvanceEnd(),
                _ => false
            };
            if (!accepted) return;
            RefreshAfterTurnControl();
        }

        private void RefreshAfterTurnControl()
        {
            var turn = units.Turn;
            if (turn.Phase == TurnPhase.Initiative) turn.RollInitiative();
            ClearShot();
            movement.Cancel();
            hud.ShowTurn(turn);
            EnsureActingSelection();
            if (turn.Conclusion != BattleConclusion.Ongoing) hud.ShowBattleEnd(turn.Conclusion);
        }

        private void RefreshReaction()
        {
            var turn = units.Turn;
            while (turn?.PendingCombatReaction is { IsCampaignEdge: true } reaction && turn.AutomatesCampaignEdge(reaction.Unit))
            {
                if (!turn.RespondToCombatReaction(reaction.AutomaticEdgeChoice, reaction.AutomaticIndex)) break;
                if (reaction.IsMovementEdge) movement.RefreshEdgePlan();
                if (reaction.IsFacingEdge) SyncEdgeFacing(reaction.Unit);
            }
            hud.ShowReaction(turn?.PendingCombatReaction, turn?.PendingCommandChoice, turn?.TacticalGeniusPending == true);
        }

        private void RespondToReaction(int choice, int roll)
        {
            var edge = units.Turn.PendingCombatReaction;
            if (animation.Busy || !(units.Turn.PendingCommandChoice.HasValue ?
                units.Turn.RespondToCommandChoice(choice > 0) : units.Turn.RespondToCombatReaction(choice, roll))) return;
            if (edge?.IsMovementEdge == true) movement.RefreshEdgePlan();
            if (edge?.IsFacingEdge == true) SyncEdgeFacing(edge.Unit);
            hud.ShowTurn(units.Turn);
            RefreshReaction();
            EnsureActingSelection();
        }

        private void SyncEdgeFacing(UnitState unit)
        {
            foreach (var piece in units.Visuals)
                if (piece.State == unit) { piece.Face(unit.Facing); return; }
        }

        private void AbortFacingGesture()
        {
            movement?.AbortHold();
            facingPointer = null;
        }

        internal bool ReadRightGesture(Vector2 cursor, Vector2 delta, bool pressed, bool held, bool released,
            bool overUi, bool allowBack, float time, out Vector2 rotation)
        {
            rotation = Vector2.zero;
            if (pressed)
            {
                rightCaptured = true;
                rightPress = cursor;
                rightPressedAt = time;
                rightDragged = false;
                rightStartedOverUi = overUi;
            }
            if (!rightCaptured) return false;

            if ((cursor - rightPress).sqrMagnitude > RightDragThresholdSquared) rightDragged = true;
            if (held)
            {
                if (rightDragged && !overUi && !rightStartedOverUi && !movement.IsAiming) rotation = delta;
            }
            else
            {
                rightCaptured = false;
                if (released && allowBack && !rightDragged && time - rightPressedAt <= RightClickSeconds)
                    NavigateBack();
            }
            return true;
        }

        internal void CancelInput()
        {
            if (CancelMissionScan()) return;
            if (hud.CloseOpenDrawer() || CancelBsp() || CancelSupport()) return;
            if (splitFire) CancelTarget();
            else ClearSelection();
        }

        private void NavigateBack()
        {
            if (CancelMissionScan()) return;
            if (hud.CloseOpenDrawer() || CancelBsp() || CancelSupport() || movement.ContactPending) return;
            if (loadingBay.HasValue || unloadingPassenger != null)
            {
                ResetTransportChoice();
                movement.RestorePlan();
                return;
            }
            if (units.Turn.DismountCarrier != null && units.Turn.FollowingDismount == null) return;
            if (movement.Plan?.BuildingEntry.HasValue == true && !movement.Plan.CanUndo)
            {
                movement.ChooseBuildingEntry(null);
                return;
            }
            if (splitFire || shotTarget != null || shotBuilding.HasValue) CancelTarget();
            else if (movement.Active && movement.Plan.CanUndo) movement.Undo();
            else ClearSelection();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                RememberPlayerWindow();
#endif
                return;
            }
            ResetPointerGestures();
            hud?.CancelArmyDrag();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ReleaseTopmostWindow();
#endif
        }

        private void OnDisable() => ResetPointerGestures();

        private void ResetPointerGestures()
        {
            rightCaptured = false;
            middleStartedOverUi = true;
            lastUnitClick = float.NegativeInfinity;
            AbortFacingGesture();
        }

        internal MovementInteraction Movement => movement;
        internal PrototypeHud Hud => hud;

        private bool Eligible(UnitPiece piece) => piece != null && !EnemyMovementPending && !EnemyCombatPending &&
            (units.Turn.CanMove(piece.State) || units.Turn.IsCombatAttacker(piece.State) || units.Turn.HasSupportAction(piece.State) ||
                units.Turn.Mission?.AnyScan(piece.State) == true || units.Turn.CanGuideHoming(piece.State) ||
                units.Turn.CanDeliberatelyOverheat(piece.State) || units.Turn.CanToggleStealth(piece.State));

        private void EnsureActingSelection()
        {
            if (AutomatedInput) return;
            selectionPending = animation.Busy;
            if (selectionPending) return;
            if (units.Turn.Conclusion != BattleConclusion.Ongoing)
            {
                ClearSelection();
                hud.ShowBattleEnd(units.Turn.Conclusion);
                return;
            }
            if (!EnemyCombatPending && units.Turn.AdvanceWithoutInput())
            {
                ClearShot();
                hud.ShowTurn(units.Turn);
            }
            var turn = units.Turn;
            RefreshReaction();
            if (turn.PendingCombatReaction != null || turn.PendingCommandChoice.HasValue)
            {
                hud.RefreshActions();
                hud.ShowFloatingAttack(default, null);
                return;
            }
            if (turn.Conclusion != BattleConclusion.Ongoing)
            {
                ClearSelection();
                hud.ShowBattleEnd(turn.Conclusion);
                return;
            }
            if (EnemyMovementPending || EnemyCombatPending)
            {
                movement.Cancel();
                units.Select(null);
                hud.ShowUnit(null);
                hud.RefreshActions();
                return;
            }
            if (turn.DismountCarrier != null)
            {
                var piece = units.Find(turn.FollowingDismount ?? turn.DismountCarrier);
                if (piece != units.Selected)
                {
                    movement.Cancel();
                    units.Select(piece);
                    hud.ShowUnit(piece.State);
                }
                if (turn.FollowingDismount != null && !movement.Active) BeginDefaultMovement(piece.State);
                if (turn.FollowingDismount == null && unloadingPassenger == null)
                    ChooseUnloadPassenger();
                hud.RefreshActions();
                return;
            }
            if (Eligible(units.Selected))
            {
                physicalSelected = false;
                if (units.Turn.Phase == TurnPhase.Movement && !movement.Active) BeginDefaultMovement(units.Selected.State);
                hud.RefreshActions();
                return;
            }
            if (!CycleActingUnit()) ClearSelection();
        }

        internal bool CycleActingUnit()
        {
            if (animation.Busy || movement.IsAiming || movement.ContactPending || units.Turn.DismountCarrier != null) return false;
            var pieces = units.Visuals;
            int start = -1;
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] == units.Selected) { start = i; break; }
            for (int offset = 1; offset <= pieces.Count; offset++)
            {
                var next = pieces[(start + offset) % pieces.Count];
                if (!Eligible(next)) continue;
                if (next != units.Selected) SelectUnit(next, float.NegativeInfinity);
                return true;
            }
            return false;
        }

        internal void SelectUnit(UnitPiece piece, float clickTime)
        {
            if (animation.Busy || EnemyMovementPending || EnemyCombatPending || movement.ContactPending ||
                units.Turn.DismountCarrier != null || piece.State.Carrier != null) return;
            ResetTransportChoice();
            if (piece == units.Selected && clickTime - lastUnitClick <= 0.35f) FocusUnit(piece);
            ClearShot();
            movement.Cancel();
            SelectTerrain(null, null);
            units.Select(piece);
            physicalSelected = false;
            facingPointer = null;
            lastUnitClick = clickTime;
            originNeedsClick = float.IsNegativeInfinity(clickTime);
            hud.ShowUnit(piece.State);
            BeginDefaultMovement(piece.State);
            hud.RefreshActions();
        }

        private void BeginDefaultMovement(UnitState unit)
        {
            movement.Begin(map, unit.SubmergedLevel.HasValue ? MovementMode.Swim :
                units.MovementReason(MovementMode.Ground) != null && unit.JumpMove > 0
                    ? MovementMode.Jump : MovementMode.Ground);
            if (!unit.Withdrawing || movement.Active || unit.SubmergedLevel.HasValue) return;
            if (unit.JumpMove > 0) movement.Begin(map, MovementMode.Jump);
            if (!movement.Active) movement.Begin(map, MovementMode.Sprint);
        }

        private void SelectTarget(UnitPiece piece, bool preferLegalWeapon = false)
        {
            bool changed = shotTarget != piece;
            ClearShot(keepTargetCamera: true);
            shotTarget = piece;
            units.MarkTarget(piece, true);
            if (changed) FocusTarget(piece.FocusPoint);
            if (physicalSelected)
            {
                if (units.Turn.PreviewMelee(units.Selected.State, piece.State, out var attack))
                    hud.ShowPhysicalShot(ModelDesignation(piece.State), attack, true);
                else hud.ShowUnavailablePhysicalShot(ModelDesignation(piece.State), units.Selected.State.Position.Distance(piece.State.Position));
                return;
            }
            var attacker = units.Selected.State;
            if (preferLegalWeapon) units.Turn.TryWeaponMode(attacker, piece.State, out weaponMode);
            var last = units.Turn.AlternateAmmunitionEnabled ? WeaponMode.SwarmILrm : WeaponMode.Torpedo;
            for (var mode = WeaponMode.Direct; mode <= last; mode++)
                if (units.Turn.PreviewAttack(attacker, piece.State, 0, mode: mode).Legal)
                    legalWeaponModes.Add(mode);
            RefreshSelectedWeapon();
        }

        internal bool HandleTab() => units.Turn.IsCombatAttacker(units.Selected?.State)
            ? CycleTarget(eligibleOnly: true) : CycleActingUnit();

        internal bool CycleTarget() => CycleTarget(eligibleOnly: false);

        private bool CycleTarget(bool eligibleOnly)
        {
            if (animation.Busy || movement.IsAiming || aimBsp || units.Turn.SupportDefender.HasValue ||
                !units.Turn.IsCombatAttacker(units.Selected?.State)) return false;
            if (splitFire) return CycleSplitTarget();
            var pieces = units.Visuals;
            int start = -1;
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] == shotTarget) { start = i; break; }
            for (int offset = 1; offset <= pieces.Count; offset++)
            {
                var candidate = pieces[(start + offset) % pieces.Count];
                if (candidate.State.Team == units.Selected.State.Team || candidate.State.IsDestroyed || candidate.State.Carrier != null) continue;
                if (eligibleOnly && !(physicalSelected
                    ? units.Turn.PreviewMelee(units.Selected.State, candidate.State, out _)
                    : units.Turn.TryWeaponMode(units.Selected.State, candidate.State, out _))) continue;
                SelectTarget(candidate, preferLegalWeapon: eligibleOnly && !physicalSelected);
                return true;
            }
            return false;
        }

        internal bool CombatShortcut(bool skip)
        {
            if (AutomatedInput || EnemyCombatPending) return false;
            if (aimBsp) return !skip && ConfirmBsp();
            if (units.Turn.SupportDefender.HasValue || units.Turn.PendingCombatReaction != null) return false;
            if (animation.Busy || movement.ContactPending || (skip && movement.IsAiming)) return false;
            var selected = units.Selected;
            var turn = units.Turn;
            if (selected == null || loadingBay.HasValue && !skip) return false;
            if (turn.DismountCarrier != null && turn.FollowingDismount == null)
                return skip && ExecuteAction(BattleAction.FinishTransport);
            if (skip && turn.Phase == TurnPhase.Movement && turn.CanMove(selected.State))
            {
                if (EnemyMovementPending) return false;
                ResetTransportChoice();
                if (!turn.Hold(selected.State)) return false;
                RefreshAfterTurnControl();
                return true;
            }
            if (turn.Phase == TurnPhase.Movement)
            {
                if (skip || (facingPointer != null && hud.Contains(facingPointer.position.ReadValue()))) return false;
                if (facingPointer != null) movement.Hover(null, facingPointer.position.ReadValue(), false);
                bool committed = movement.ConfirmPlanned();
                if (committed) facingPointer = null;
                return committed;
            }
            if (!skip && splitFire) return ConfirmSplitFire();
            if (!skip && supportAim != SupportAim.None) return ConfirmSupport();
            if (!turn.IsCombatAttacker(selected.State))
            {
                if (!skip || !turn.SkipSupport(selected.State)) return false;
                ClearShot();
                EnsureActingSelection();
                return true;
            }
            bool accepted = skip ? turn.SkipAttack(selected.State) : physicalSelected
                ? shotBuilding is { } structure ? turn.DeclareBuildingMelee(selected.State, structure) :
                    turn.DeclareMelee(selected.State, shotTarget?.State, swordsmanCritical) : shotTarget != null
                ? turn.DeclareAttack(selected.State, shotTarget.State, overheat, flakRolls, weaponMode, heatRolls, humanTro: humanTroSelected)
                : shotBuilding.HasValue && turn.DeclareBuildingAttack(selected.State, shotBuilding.Value, overheat);
            if (!accepted) return false;
            if (!skip) RecordTutorialAttack(physicalSelected);
            ClearShot();
            hud.ShowTurn(turn);
            EnsureActingSelection();
            return true;
        }

        private bool TryBoard(Hex hex, TransportBay bay)
        {
            foreach (var piece in units.Visuals)
                if (piece.State.Position.Equals(hex) && units.Turn.Embark(movement.Plan, piece.State, bay)) return true;
            return false;
        }

        private bool HasLoadTargets(TransportBay bay)
        {
            foreach (var piece in units.Visuals)
                if (units.Turn.CanEmbark(movement.Plan, piece.State, bay)) return true;
            return false;
        }

        private bool CanLoadTransport() => HasLoadTargets(TransportBay.Infantry) || HasLoadTargets(TransportBay.Mech) ||
            HasLoadTargets(TransportBay.External);

        private bool ChooseLoadingBay(bool wrap = true)
        {
            int start = loadingBay.HasValue ? (int)loadingBay.Value : -1;
            for (int offset = 1; offset <= (wrap ? 3 : 2 - start); offset++)
            {
                var bay = (TransportBay)((start + offset) % 3);
                transportTiles.Clear();
                foreach (var piece in units.Visuals)
                    if (units.Turn.CanEmbark(movement.Plan, piece.State, bay)) transportTiles.Add(piece.State.Position);
                if (transportTiles.Count == 0) continue;
                loadingBay = bay;
                movement.DrawTransportTiles(map, transportTiles);
                hud.ShowTransportHint($"Load - {bay} bay");
                hud.RefreshActions();
                return true;
            }
            return false;
        }

        private bool ChooseUnloadPassenger()
        {
            var turn = units.Turn;
            var carrier = turn.DismountCarrier;
            if (carrier == null || turn.FollowingDismount != null) return false;
            int start = -1;
            for (int i = 0; i < carrier.Passengers.Count; i++)
                if (carrier.Passengers[i] == unloadingPassenger) start = i;
            for (int offset = 1; offset <= carrier.Passengers.Count; offset++)
            {
                var passenger = carrier.Passengers[(start + offset) % carrier.Passengers.Count];
                transportTiles.Clear();
                for (int side = 0; side < 6; side++)
                {
                    var hex = carrier.Position.Neighbor((HexDirection)side);
                    if (turn.CanDisembark(passenger, hex)) transportTiles.Add(hex);
                }
                if (transportTiles.Count == 0) continue;
                unloadingPassenger = passenger;
                movement.DrawTransportTiles(map, transportTiles);
                hud.ShowTransportHint($"Unload - {passenger.Definition.DisplayName}");
                hud.RefreshActions();
                return true;
            }
            return false;
        }

        private void ResetTransportChoice()
        {
            loadingBay = null;
            unloadingPassenger = null;
            transportTiles.Clear();
            hud.ShowTransportHint(null);
        }

        private void CompleteTransportChoice()
        {
            movement.Cancel();
            ResetTransportChoice();
            hud.ShowTurn(units.Turn);
            EnsureActingSelection();
        }

        private string ActionReason(BattleAction action)
        {
            if (AutomatedInput) return "The automated battle controls its own actions.";
            if (movement.ContactPending) return "Click an eligible enemy in contact to declare the attack.";
            if (animation.Busy) return "Wait for movement playback to finish.";
            if (movement.IsAiming) return "Release or undo the facing gesture first.";
            var turn = units.Turn;
            if (turn.PendingCombatReaction != null) return "Resolve the combat reaction first.";
            if (aimBsp || turn.SupportDefender.HasValue) return "Finish or cancel the battlefield support choice first.";
            if (action == BattleAction.Withdraw) return turn.CanMissionMove(movement.Plan, MissionMove.Extract) ||
                turn.CanWithdrawVoluntarily(units.Selected?.State) ? null : "Reach a legal exit with at least 2 inches remaining.";
            if (action == BattleAction.MissionScan) return turn.Mission?.AnyScan(units.Selected?.State) == true ? null : "No legal scan target.";
            if (action == BattleAction.MissionCapture) return turn.CanMissionMove(movement.Plan, MissionMove.Capture) ? null : "No eligible unit to capture.";
            if (action == BattleAction.HullDown) return movement.Plan?.HullDownAvailable > 0 && loadingBay == null
                ? null : "Hull down requires standard ground movement and enough remaining allowance.";
            if (action is BattleAction.HitTheDeck or BattleAction.DigIn)
                return movement.Active && movement.Plan.WaypointCount == 0 && movement.AttackIntent == PhysicalAttackIntent.None &&
                    loadingBay == null && turn.CanPrepareInfantry(movement.Plan.Unit, InfantryAction(action))
                    ? null : "Select eligible stationary infantry before planning movement.";
            if (units.Selected?.State.Withdrawing == true && action is (BattleAction.Charge or BattleAction.Dfa or BattleAction.Load or BattleAction.HullDown))
                return "This unit must withdraw.";
            if (action == BattleAction.Elevation) return movement.CanCycleElevation && !hud.HasOpenDrawer &&
                loadingBay == null && unloadingPassenger == null && supportAim == SupportAim.None
                ? null : "Choose a destination with more than one legal elevation.";
            if (action == BattleAction.Load) return turn.CanMissionMove(movement.Plan, MissionMove.Load) ||
                movement.Plan?.BuildingEntry == true || CanLoadTransport() ||
                movement.Plan?.CanChooseBuildingEntry(true) == true
                ? null : "No reachable building interior or compatible carrier in contact.";
            if (action == BattleAction.Unload) return turn.CanMissionMove(movement.Plan, MissionMove.Unload) ||
                turn.DismountCarrier != null && turn.FollowingDismount == null ||
                movement.Plan?.CanChooseBuildingEntry(false) == true ? null : "Select a unit inside a building or a carrier that just moved.";
            if (action == BattleAction.FinishTransport) return turn.DismountCarrier != null
                ? null : "No unloading is in progress.";
            if (turn.FollowingDismount != null && (action == BattleAction.Charge || action == BattleAction.Dfa))
                return "Dismount movement cannot declare a special physical attack.";
            if (action == BattleAction.Charge && units.Selected?.State.Definition.Profile?.AllowsPhysical(PhysicalAttackIntent.Charge) != true ||
                action == BattleAction.Dfa && units.Selected?.State.Definition.Profile?.AllowsPhysical(PhysicalAttackIntent.Dfa) != true)
                return "Unit type does not support this physical attack.";
            if (action <= BattleAction.Hold || action is BattleAction.Charge or BattleAction.Dfa or BattleAction.Swim)
                return units.MovementReason(ModeFor(action));
            var selected = units.Selected;
            if (selected == null) return "Select an attacker.";
            if (selected.State.Movement == MovementMode.Sprint) return "Sprint prohibits attacks and other actions.";
            if (action == BattleAction.Skip && turn.CanUseSupplemental(selected.State)) return null;
            if (!turn.IsCombatAttacker(selected.State)) return "Select a ready unit on the acting side.";
            if (action == BattleAction.Physical && MeleeTarget() == null && !LegalBuildingMelee().HasValue) return "No legal physical target.";
            if (action == BattleAction.Attack && splitFire && !splitReady) return "Choose two legal targets and allocate damage.";
            if (action == BattleAction.Attack && !physicalSelected && !shotLegal &&
                !WeaponAvailable(selected.State)) return "No legal weapon target.";
            return null;
        }

        private bool ChooseBuildingMove(bool? enter)
        {
            if (!movement.ChooseBuildingEntry(enter)) return false;
            hud.RefreshActions();
            return true;
        }

        private static OptionalBattleRules InfantryAction(BattleAction action) => action == BattleAction.DigIn
            ? OptionalBattleRules.DiggingIn : OptionalBattleRules.HitTheDeck;

        private bool WeaponAvailable(UnitState attacker)
        {
            if (weaponAvailabilityActor != attacker)
            {
                weaponAvailabilityActor = attacker;
                weaponAvailable = units.Turn.HasLegalWeaponAction(attacker);
            }
            return weaponAvailable;
        }

        internal bool ExecuteAction(BattleAction action)
        {
            if (ActionReason(action) != null) return false;
            if (action == BattleAction.MissionScan) return BeginMissionScan();
            if (action == BattleAction.MissionCapture) return ExecuteMissionMove(MissionMove.Capture);
            if (action == BattleAction.Withdraw)
            {
                if (units.Turn.CanMissionMove(movement.Plan, MissionMove.Extract)) return ExecuteMissionMove(MissionMove.Extract);
                if (!units.Turn.WithdrawVoluntarily(units.Selected?.State)) return false;
                movement.Cancel();
                hud.ShowTurn(units.Turn);
                EnsureActingSelection();
                return true;
            }
            if (action == BattleAction.Elevation) return movement.CycleElevation();
            if (action == BattleAction.HullDown)
            {
                if (!movement.Plan.CycleHullDownAttempts()) return false;
                hud.ShowTransportHint(movement.Plan.HullDownAttempts > 0
                    ? $"Hull down attempts reserved: {movement.Plan.HullDownAttempts}" : null);
                hud.RefreshActions();
                return true;
            }
            if (action is BattleAction.HitTheDeck or BattleAction.DigIn)
            {
                if (!units.Turn.PrepareInfantry(movement.Plan.Unit, InfantryAction(action))) return false;
                movement.Cancel();
                hud.ShowTurn(units.Turn);
                EnsureActingSelection();
                return true;
            }
            if (action == BattleAction.Load)
            {
                if (units.Turn.CanMissionMove(movement.Plan, MissionMove.Load)) return ExecuteMissionMove(MissionMove.Load);
                var plan = movement.Plan;
                if (plan?.BuildingEntry == true)
                {
                    movement.ChooseBuildingEntry(null);
                    return !CanLoadTransport() || ChooseLoadingBay();
                }
                if (plan?.CanChooseBuildingEntry(true) != true) return ChooseLoadingBay();
                if (loadingBay.HasValue && ChooseLoadingBay(wrap: false)) return true;
                ResetTransportChoice();
                return ChooseBuildingMove(true);
            }
            if (action == BattleAction.Unload)
            {
                if (units.Turn.CanMissionMove(movement.Plan, MissionMove.Unload)) return ExecuteMissionMove(MissionMove.Unload);
                return units.Turn.DismountCarrier != null && units.Turn.FollowingDismount == null ? ChooseUnloadPassenger() :
                    ChooseBuildingMove(movement.Plan.BuildingEntry == false ? null : false);
            }

            if (action == BattleAction.FinishTransport)
            {
                if (!units.Turn.FinishUnloading()) return false;
                CompleteTransportChoice();
                return true;
            }
            if (loadingBay.HasValue)
            {
                ResetTransportChoice();
                movement.RestorePlan();
            }
            if (action == BattleAction.Hold && units.Selected?.State.Definition.Profile?.IsVtol == true &&
                units.Selected.State.ExternalPassenger == null)
            {
                if (movement.VerticalOnly) return CombatShortcut(false);
                movement.Cancel();
                ClearShot();
                movement.Begin(map, verticalOnly: true);
                hud.RefreshActions();
                return movement.Active;
            }
            if (action == BattleAction.Hold || action == BattleAction.Skip) return CombatShortcut(true);
            if (action == BattleAction.Attack)
            {
                if (splitFire) return ConfirmSplitFire();
                if (!physicalSelected)
                {
                    if (shotLegal) return CombatShortcut(false);
                    foreach (var piece in units.Visuals)
                    {
                        if (!units.Turn.TryWeaponMode(units.Selected.State, piece.State, out _)) continue;
                        SelectTarget(piece, preferLegalWeapon: true);
                        return true;
                    }
                    for (int row = 0; row < map.Height; row++)
                    for (int col = 0; col < map.Width; col++)
                    {
                        var hex = Hex.FromOffset(col, row);
                        if (!map.HasStructureAt(hex)) continue;
                        var preview = units.Turn.PreviewBuilding(units.Selected.State, hex);
                        if (!preview.Legal) continue;
                        SelectBuilding(hex);
                        return true;
                    }
                    return false;
                }
                physicalSelected = false;
                if (shotTarget != null) SelectTarget(shotTarget);
                else if (shotBuilding is { } structure) SelectBuilding(structure);
                hud.RefreshActions();
                return true;
            }
            if (action == BattleAction.Physical)
            {
                var target = MeleeTarget();
                physicalSelected = true;
                if (target != null) SelectTarget(target);
                else if (LegalBuildingMelee() is { } hex) SelectBuilding(hex);
                hud.RefreshActions();
                return true;
            }
            if (action == BattleAction.Next) return CycleTarget();
            var mode = ModeFor(action);
            bool special = action == BattleAction.Charge || action == BattleAction.Dfa;
            var intent = action == BattleAction.Charge ? PhysicalAttackIntent.Charge : PhysicalAttackIntent.Dfa;
            if (movement.Mode == mode && movement.AttackIntent != PhysicalAttackIntent.None &&
                (!special || movement.AttackIntent == intent))
            {
                ClearShot();
                return movement.SetAttackIntent(PhysicalAttackIntent.None);
            }
            if (movement.VerticalOnly || movement.Mode != mode ||
                (movement.AttackIntent != PhysicalAttackIntent.None && action != BattleAction.Charge && action != BattleAction.Dfa) ||
                (movement.Plan?.WaypointCount > 0 && (action == BattleAction.Charge || action == BattleAction.Dfa)))
            {
                Hex? destination = !movement.VerticalOnly && movement.Plan?.WaypointCount > 0 ? movement.Plan.Destination : null;
                movement.Cancel();
                ClearShot();
                movement.Begin(map, mode);
                if (!special && destination.HasValue && mode != MovementMode.Swim) movement.Press(destination, default, 0, false);
            }
            if (!special) movement.ChooseBuildingEntry(null);
            if (action == BattleAction.Charge) movement.SetAttackIntent(PhysicalAttackIntent.Charge);
            if (action == BattleAction.Dfa) movement.SetAttackIntent(PhysicalAttackIntent.Dfa);
            hud.RefreshActions();
            return movement.Active;
        }

        private UnitPiece MeleeTarget()
        {
            var attacker = units.Selected?.State;
            if (units.Turn.PreviewMelee(attacker, shotTarget?.State, out _)) return shotTarget;
            foreach (var piece in units.Visuals)
                if (units.Turn.PreviewMelee(attacker, piece.State, out _)) return piece;
            return null;
        }

        private void RefreshContactHighlights()
        {
            bool selectingContact = movement.ContactPending && !animation.Busy;
            if (highlightedPlan == movement.Plan && highlightedContact == selectingContact) return;
            foreach (var piece in contactHighlights) if (piece != null) units.MarkTarget(piece, false);
            contactHighlights.Clear();
            highlightedPlan = movement.Plan;
            highlightedContact = selectingContact;
            if (!selectingContact) return;
            foreach (var piece in units.Visuals)
            {
                if (!movement.PreviewContact(piece.State)) continue;
                units.MarkTarget(piece, true);
                contactHighlights.Add(piece);
            }
        }

        internal bool PhysicalShortcut() => units.Turn.Phase == TurnPhase.Combat
            ? ExecuteAction(BattleAction.Physical)
            : units.Turn.Phase == TurnPhase.Movement &&
                ExecuteAction(movement.Mode == MovementMode.Jump ? BattleAction.Dfa : BattleAction.Charge);

        private bool IsActionSelected(BattleAction action) => action switch
        {
            BattleAction.Hold => movement.VerticalOnly,
            BattleAction.HullDown => movement.Plan?.HullDownAttempts > 0,
            BattleAction.Load => loadingBay.HasValue || movement.Plan?.BuildingEntry == true,
            BattleAction.MissionScan => missionScanAim,
            BattleAction.Unload => unloadingPassenger != null || movement.Plan?.BuildingEntry == false,
            BattleAction.Ground or BattleAction.Sprint or BattleAction.Jump or BattleAction.Swim => !movement.VerticalOnly && movement.Mode == ModeFor(action),
            BattleAction.Charge => movement.AttackIntent == PhysicalAttackIntent.Charge,
            BattleAction.Dfa => movement.AttackIntent == PhysicalAttackIntent.Dfa,
            BattleAction.Physical => physicalSelected,
            BattleAction.Attack => !physicalSelected && units.Turn.IsCombatAttacker(units.Selected?.State),
            _ => false
        };

        private static MovementMode ModeFor(BattleAction action) => action switch
        {
            BattleAction.Sprint => MovementMode.Sprint,
            BattleAction.Swim => MovementMode.Swim,
            BattleAction.Jump or BattleAction.Dfa => MovementMode.Jump,
            BattleAction.Hold => MovementMode.Standstill,
            _ => MovementMode.Ground
        };

        private void CycleSpeed()
        {
            animation.Speed = (PlaybackSpeed)(((int)animation.Speed + 1) % 4);
            PlayerData.SetInt("AlphaStrike.Animation", (int)animation.Speed);
            units.SetHeatPlayback(animation.Speed);
        }

        private static string SpeedLabel(PlaybackSpeed value) => value switch
        {
            PlaybackSpeed.Instant => "Instant", PlaybackSpeed.Double => "2×", PlaybackSpeed.Quadruple => "4×", _ => "1×"
        };

        private void UpdateAttackTip(UnitPiece hovered)
        {
            if (splitFire)
            {
                UpdateSplitTip(hovered);
                return;
            }
            var attacker = units.Selected?.State;
            var target = hovered != null && hovered.State.Team != attacker?.Team ? hovered : shotTarget;
            if (movement.AttackIntent != PhysicalAttackIntent.None)
            {
                hud.ShowShot(null, null);
                if (movement.ContactPreview is { } contact && movement.HoveredContact != null)
                    ShowTipAt(movement.HoveredContact.Position, PrototypeHud.CompactAttack(contact.Hits / 36.0,
                        contact.TargetDamage, contact.TargetDamage) + $" · Self {contact.SelfOnHit}/{contact.SelfOnMiss}",
                        movement.HoveredContact.Definition.Profile, movement.HoveredContact.Altitude ?? movement.HoveredContact.BridgeDeckLevel);
                else hud.ShowFloatingAttack(default, null);
                return;
            }
            if (units.Turn.IsCombatAttacker(attacker))
            {
                if (target != null && !shotBuilding.HasValue)
                {
                    target = shotTarget ?? target;
                    if (tipTarget != target || tipAttacker != attacker || tipPhysical != physicalSelected)
                    {
                        tipTarget = target;
                        tipAttacker = attacker;
                        tipPhysical = physicalSelected;
                        if (physicalSelected && units.Turn.PreviewMelee(attacker, target.State, out var melee, target == shotTarget && swordsmanCritical))
                        {
                            hud.ShowPhysicalShot(ModelDesignation(target.State), melee, target == shotTarget);
                            tipText = PrototypeHud.CompactAttack(melee.DamageChance, melee.MinimumDamageOnHit, melee.TargetDamage) +
                                (melee.HeatOnHit > 0 ? $" · {HudIcons.Mark(HudIcon.Heat)} {melee.HeatOnHit}" : "");
                        }
                        else if (!physicalSelected)
                        {
                            bool selected = target == shotTarget;
                            var preview = selected ? SelectedWeapon() : units.Turn.PreviewAttack(attacker, target.State);
                            ShowWeaponShot(ModelDesignation(target.State), preview, selected, selected);
                            tipText = hud.AttackTip(preview);
                        }
                        else tipText = null;
                    }
                    ShowTipAt(target.State.Position, tipText, target.State.Definition.Profile,
                        target.State.Altitude ?? target.State.BridgeDeckLevel ?? (target.State.BuildingFloor > 0 ? target.State.LevelOn(map[target.State.Position]) : (int?)null));
                    return;
                }
                if (shotBuilding is { } building && physicalSelected)
                {
                    hud.ShowFloatingAttack(default, null);
                    if (units.Turn.PreviewBuildingMelee(attacker, building, out var melee))
                        ShowTipAt(building, PrototypeHud.CompactAttack(melee.DamageChance, melee.MinimumDamageOnHit, melee.TargetDamage),
                            altitude: map.LiveBridgeAt(building)?.DeckLevel ?? map[building].Elevation + map[building].BuildingHeight);
                    return;
                }
                if (shotBuilding.HasValue && buildingPreview.HasValue)
                {
                    ShowTipAt(shotBuilding.Value, hud.AttackTip(buildingPreview.Value),
                        altitude: map.LiveBridgeAt(shotBuilding.Value)?.DeckLevel);
                    return;
                }
            }
            tipTarget = null;
            hud.ShowShot(null, null);
            hud.ShowFloatingAttack(default, null);
        }

        private void ShowTipAt(Hex hex, string value, UnitProfile profile = null, int? altitude = null)
        {
            var position = MovementOverlay.FlightPosition(map, new FlightStep(hex, altitude), ElevationStep, profile) + Vector3.up * ElevationStep;
            float clearance = Mathf.Max(28, Screen.height * 0.55f / viewCamera.orthographicSize);
            hud.ShowFloatingAttack(viewCamera.WorldToScreenPoint(transform.TransformPoint(position)), value, clearance);
        }

        private void PreviewShot(Hex target, string label, AttackPreview preview, bool building, bool showWeaponPanel = true)
        {
            var attacker = units.Selected.State;
            var targetProfile = building ? null : shotTarget?.State.Definition.Profile;
            var sightOrigin = preview.Spotter ?? attacker;
            Vector3 start = MovementOverlay.FlightPosition(map, new FlightStep(sightOrigin.Position, sightOrigin.Altitude ?? sightOrigin.BridgeDeckLevel ?? sightOrigin.SubmergedLevel),
                ElevationStep, sightOrigin.Definition.Profile);
            Vector3 end = MovementOverlay.FlightPosition(map, new FlightStep(target, building ? map.LiveBridgeAt(target)?.DeckLevel : shotTarget?.State.Altitude ?? shotTarget?.State.BridgeDeckLevel ?? shotTarget?.State.SubmergedLevel), ElevationStep, targetProfile);
            Vector3 origin = start + Vector3.up * ((sightOrigin.BuildingFloor + sightOrigin.Definition.Profile.Height) * ElevationStep + UnitPiece.BaseHeight);
            Vector3 destination = end + Vector3.up * (building ? map[target].BuildingHeight * ElevationStep :
                ((targetProfile?.Height ?? 2) + (shotTarget?.State.BuildingFloor ?? 0)) * ElevationStep + UnitPiece.BaseHeight);
            sightLine.SetPosition(0, transform.TransformPoint(origin));
            sightLine.SetPosition(1, transform.TransformPoint(destination));
            sightLine.startColor = sightLine.endColor = !preview.Legal ? new Color32(0xAA, 0xAB, 0xB0, 255) :
                preview.Cover > 0 ? new Color32(0xBC, 0x8F, 0xD8, 255) : new Color32(0x79, 0xB7, 0x80, 255);
            sightInk.SetFloat("_DashRepeat", preview.Legal ? 0 : Mathf.Max(1, Mathf.Round(Vector3.Distance(origin, destination) / 0.45f)));
            sightLine.enabled = true;
            shotLegal = preview.Legal;
            if (showWeaponPanel) ShowWeaponShot(label, preview, true, !building && shotTarget != null);
        }

        private void ShowWeaponShot(string label, AttackPreview preview, bool canConfirm, bool selectMode)
        {
            int modes = selectMode ? legalWeaponModes.Count : 0;
            bool canCycle = modes > 1 || modes == 1 && legalWeaponModes[0] != weaponMode;
            hud.ShowShot(label, preview, canConfirm, selectMode || shotBuilding.HasValue ? overheat : 0,
                canConfirm ? units.Turn.MaxOverheat(units.Selected.State, preview) : 0, modes, canCycle, selectMode,
                selectMode && preview.Legal && units.Turn.CanUseHumanTro(units.Selected.State, shotTarget?.State));
        }

        private AttackPreview SelectedWeapon() => units.Turn.PreviewAttack(units.Selected.State, shotTarget.State,
            overheat, flakRolls, weaponMode, heatRolls, humanTro: humanTroSelected);

        private void TogglePilotChoice()
        {
            if (animation.Busy || shotTarget == null || units.Selected == null) return;
            var attacker = units.Selected.State;
            var target = shotTarget.State;
            if (physicalSelected)
            {
                if (!units.Turn.PreviewMelee(attacker, target, out var attack, swordsmanCritical) || !attack.SwordsmanAvailable) return;
                swordsmanCritical = !swordsmanCritical;
                tipTarget = null;
            }
            else
            {
                if (!SelectedWeapon().Legal || !units.Turn.CanUseHumanTro(attacker, target)) return;
                humanTroSelected = !humanTroSelected;
                RefreshSelectedWeapon();
            }
            UpdateAttackTip(null);
        }

        private void RefreshSelectedWeapon()
        {
            PreviewShot(shotTarget.State.Position, ModelDesignation(shotTarget.State), SelectedWeapon(), false);
            tipTarget = null;
        }

        private void CycleWeaponMode(int direction)
        {
            if (splitFire)
            {
                if (OtherSplitMode(splitFocus, true, direction)) RefreshSplitFire();
                return;
            }
            int count = legalWeaponModes.Count;
            if (animation.Busy || shotTarget == null || physicalSelected || count == 0) return;
            int index = direction < 0
                ? legalWeaponModes.FindLastIndex(mode => mode < weaponMode)
                : legalWeaponModes.FindIndex(mode => mode > weaponMode);
            var next = legalWeaponModes[index >= 0 ? index : direction < 0 ? count - 1 : 0];
            if (weaponMode == next) return;
            weaponMode = next;
            overheat = 0;
            heatRolls = flakRolls = null;
            RefreshSelectedWeapon();
            UpdateAttackTip(null);
        }

        private void CycleDesignation(bool heat)
        {
            if (splitFire)
            {
                CycleSplitDesignation(heat);
                return;
            }
            if (shotTarget == null || physicalSelected) return;
            var preview = SelectedWeapon();
            if (heat && preview.InfernoConversionLimit > 0)
            {
                heatRolls = (preview.InfernoConversion + 1) % (preview.InfernoConversionLimit + 1);
                RefreshSelectedWeapon();
                UpdateAttackTip(null);
                return;
            }
            if (units.Turn.Method == AttackMethod.Standard) return;
            int budget = preview.DesignationRolls;
            heatRolls = preview.Allocation.Heat;
            flakRolls = preview.Allocation.Flak;
            if (heat && !preview.HeatOnly)
                heatRolls = (heatRolls + 1) % (Math.Min((preview.HeatRating.Minimal ? 1 : preview.HeatRating.Points), budget - flakRolls.Value) + 1);
            else if (!heat)
                flakRolls = (flakRolls + 1) % (Math.Min(preview.FlakRating.Points, budget - heatRolls.Value) + 1);
            RefreshSelectedWeapon();
        }

        private void ChangeOverheat(int delta)
        {
            if (splitFire)
            {
                ChangeSplitOverheat(delta);
                return;
            }
            var turn = units.Turn;
            var attacker = units.Selected?.State;
            if (animation.Busy || physicalSelected || !turn.IsCombatAttacker(attacker)) return;
            if (shotTarget != null)
            {
                var preview = turn.PreviewAttack(attacker, shotTarget.State, 0, mode: weaponMode);
                overheat = Mathf.Clamp(overheat + delta, 0, turn.MaxOverheat(attacker, preview));
                heatRolls = flakRolls = null;
                RefreshSelectedWeapon();
            }
            else if (shotBuilding is { } hex)
            {
                var preview = turn.PreviewBuilding(attacker, hex);
                overheat = Mathf.Clamp(overheat + delta, 0, turn.MaxOverheat(attacker, preview));
                buildingPreview = turn.PreviewBuilding(attacker, hex, overheat);
                var structure = map.StructureAt(hex);
                PreviewShot(hex, structure == null ? "Building" : $"{structure.Name} · CF {structure.Cf}/{structure.MaxCf}",
                    buildingPreview.Value, true);
            }
            tipTarget = null;
            UpdateAttackTip(null);
        }

        private void CancelTarget()
        {
            if (animation.Busy) return;
            ClearShot();
            hud.RefreshActions();
        }

        private void ClearShot(bool keepTargetCamera = false)
        {
            ClearSplitFire();
            CancelSupport();
            if (!keepTargetCamera && targetingZoom is { } previousZoom)
            {
                targetingZoom = null;
                focusGoal = null;
                EaseZoom(previousZoom);
            }
            if (shotTarget != null) units.MarkTarget(shotTarget, false);
            shotTarget = null;
            clickedMeleeTarget = null;
            shotBuilding = null;
            buildingPreview = null;
            overheat = 0;
            weaponMode = WeaponMode.Direct;
            humanTroSelected = swordsmanCritical = false;
            heatRolls = flakRolls = null;
            legalWeaponModes.Clear();
            weaponAvailabilityActor = null;
            tipTarget = null;
            hud?.ShowFloatingAttack(default, null);
            shotLegal = false;
            if (sightLine != null) sightLine.enabled = false;
            hud?.ShowShot(null, null);
        }

        private static string ModelDesignation(UnitState unit) => unit.Definition.Profile?.Variant ?? unit.Definition.Id;

        private void FocusTarget(Vector3 position)
        {
            targetingZoom ??= zoomGoal ?? zoom;
            focusStart = focus;
            focusGoal = position;
            focusElapsed = 0;
            EaseZoom(Mathf.Max(3, targetingZoom.Value / 1.15f));
        }

        private void EaseZoom(float destination)
        {
            zoomStart = zoom;
            zoomGoal = destination;
            zoomElapsed = 0;
        }

        internal void TickTargetCamera(float delta)
        {
            if (focusGoal is { } position)
            {
                focusElapsed = Mathf.Min(TargetCameraSeconds, focusElapsed + delta);
                focus = Vector3.Lerp(focusStart, position, Mathf.SmoothStep(0, 1, focusElapsed / TargetCameraSeconds));
                if (focusElapsed >= TargetCameraSeconds) focusGoal = null;
            }
            if (zoomGoal is { } destination)
            {
                zoomElapsed = Mathf.Min(TargetCameraSeconds, zoomElapsed + delta);
                zoom = Mathf.SmoothStep(zoomStart, destination, zoomElapsed / TargetCameraSeconds);
                if (zoomElapsed >= TargetCameraSeconds) zoomGoal = null;
            }
            UpdateCamera();
        }

        private void FocusUnit(UnitPiece piece)
        {
            if (animation.Busy) return;
            focus = piece.FocusPoint;
            zoom = 3f;
            targetingZoom = null;
            zoomGoal = null;
            focusGoal = null;
            UpdateCamera();
        }

        private UnitPiece PickUnit(Vector2 position)
        {
            Ray ray = viewCamera.ScreenPointToRay(position);
            if (!Physics.Raycast(ray, out var unitHit, viewCamera.farClipPlane, 1 << UnitPickingLayer)) return null;
            float remaining = unitHit.distance;
            while (remaining > 0 && Physics.Raycast(ray, out var terrainHit, remaining, 1 << TerrainLayer))
            {
                if (!waterColliders.Contains(terrainHit.collider) &&
                    !(movement.Active && bridgeColliders.Contains(terrainHit.collider))) return null;
                float advance = terrainHit.distance + 0.01f;
                ray.origin = ray.GetPoint(advance);
                remaining -= advance;
            }
            return unitHit.transform.GetComponentInParent<UnitPiece>();
        }

        private Material selectedTerrainOriginal;

        private void SelectTerrain(Hex? hex, MeshRenderer renderer)
        {
            if (selectedRenderer != null && selected.HasValue)
            {
                if (selectedTerrainOriginal == streetDeckMaterial) SetDeckSelection(selectedRenderer, false);
                else if (waterViews.TryGetValue(selected.Value, out var water) && water == selectedRenderer) SetWaterSelection(water, false);
                else selectedRenderer.sharedMaterial = selectedTerrainOriginal;
            }
            selected = hex;
            selectedRenderer = renderer;
            selectedTerrainOriginal = renderer != null ? renderer.sharedMaterial : null;
            if (renderer != null)
            {
                if (selectedTerrainOriginal == streetDeckMaterial) SetDeckSelection(renderer, true);
                else if (hex is { } point && waterViews.TryGetValue(point, out var water) && water == renderer) SetWaterSelection(water, true);
                else renderer.sharedMaterial = highlight;
            }
        }

        private void ClearSelection()
        {
            CancelMissionScan();
            if (movement.ContactPending) return;
            if (units.Turn.DismountCarrier != null)
            {
                ResetTransportChoice();
                movement.RestorePlan();
                return;
            }
            ResetTransportChoice();
            ClearShot();
            movement.Cancel();
            units.Select(null);
            lastUnitClick = float.NegativeInfinity;
            hud.ShowUnit(null);
            SelectTerrain(null, null);
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        internal float ReadCameraWheel(Vector2 cursor, float wheel, bool mouseOverUi) =>
            mouseOverUi || wheel == 0 || hud.ScrollRecentLog(cursor, wheel) ? 0 : Mathf.Clamp(wheel, -3f, 3f);

        private void MoveCamera(Vector2 pan, float orbit, float pitch, float scroll)
        {
            float rotation = settings?.rotation ?? 1;
            yaw = Mathf.Repeat(yaw + orbit * rotation, 360);
            tilt = Mathf.Clamp(tilt + pitch * rotation, 25, 85);
            if (pan != Vector2.zero) focusGoal = null;
            if (scroll != 0) zoomGoal = null;
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-scroll * 0.08f * (settings?.zoom ?? 1)), 3f, FitSize() * 1.3f);
            focus += Quaternion.Euler(0, yaw, 0) * new Vector3(pan.x, 0, pan.y) * (zoom * Time.unscaledDeltaTime * (settings?.pan ?? 1));
            focus.x = Mathf.Clamp(focus.x, bounds.min.x, bounds.max.x);
            focus.z = Mathf.Clamp(focus.z, bounds.min.z, bounds.max.z);
            TickTargetCamera(Time.unscaledDeltaTime);
        }

        private void UpdateCamera()
        {
            var rotation = Quaternion.Euler(tilt, yaw, 0);
            float distance = bounds.size.magnitude + 8;
            viewCamera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
            viewCamera.orthographicSize = zoom;
            viewCamera.farClipPlane = distance * 3;
        }

        private Hex? Pick(Vector2 position, out MeshRenderer renderer)
        {
            renderer = null;
            // Terrain raycasts ignore the separate unit picking layer.
            if (!Physics.Raycast(viewCamera.ScreenPointToRay(position), out var hit,
                viewCamera.farClipPlane, 1 << TerrainLayer)) return null;
            if (hit.transform.parent != terrainRoot.transform) return null;
            renderer = hit.transform.GetComponent<MeshRenderer>();
            var center = hit.transform.localPosition;
            return Hex.FromPlane(center.x, center.z);
        }

        private string Describe(Hex? hex)
        {
            if (!hex.HasValue) return null;
            var tile = map[hex.Value];
            var (column, row) = hex.Value.ToOffset();
            string effects = DescribeEnvironment(hex.Value);
            if (map.FieldworkAt(hex.Value)) effects += " · Fieldworks";
            string surface = tile.TerrainId == "water" ? $"Surface {tile.WaterSurface} · Depth {tile.WaterDepth}″" : $"Elev. {tile.Elevation}";
            int factor = units.Turn.TerrainFactorAt(hex.Value);
            string terrainFactor = factor > 0 && tile.TerrainId is not ("clear" or "rough" or "paved") ? $" · TF {factor}" : "";
            string rapids = tile.RapidsFlow is { } flow ? $" · Rapids {flow}" : "";
            return $"{SupplementalDatabase.DisplayName(DatabaseOverrides.Kind.Terrain, tile.TerrainId, terrains[tile.TerrainId].label)}  ({column}, {row})  {surface}{effects}{terrainFactor}{rapids}{DescribeStructure(hex.Value)}{DescribeBridge(hex.Value)}";
        }

        private void OnDestroy()
        {
            if (AutomatedBattleCommandLine.Active) return;
            Application.wantsToQuit -= ConfirmMapQuit;
            DisposeTacticalSettings();
            StopAutomation();
            DetachMapVisualEvents();
            foreach (var material in materials.Values) Destroy(material);
            foreach (var material in urbanMaterials) Destroy(material);
            DisposeBridgeMaterials();
            DisposeStreets();
            DisposeStaticTerrain();
            Destroy(sightInk);
            Destroy(explosionInk);
            movement?.Dispose();
            units?.Dispose();
            Destroy(highlight);
            if (terrainMesh != mesh) Destroy(terrainMesh);
            Destroy(mesh);
            Destroy(excavationMesh);
            Destroy(editedExcavation);
            Destroy(fieldworkInk);
            Destroy(border);
            Destroy(scenarioMarkerMaterial);
        }
    }
}
