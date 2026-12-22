using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private ArmyBattleSetup constructedBattle;
        private bool returnToSandbox;
        private ArmyBattleSetup ActiveTacticalBattle => fixture == BattlefieldFixture.ConstructedArmy &&
            constructedBattle is { Mode: not TacticalMode.Legacy } ? constructedBattle : null;
        private bool TacticalAiActive => ActiveTacticalBattle is { } setup && (setup.Automation.AlliedAi || setup.Automation.EnemyAi);
        private bool TacticalAiAllied => ActiveTacticalBattle is { } setup && setup.Automation.AlliedAi && !setup.Automation.EnemyAi;
        private (AttackMethod, bool, bool, bool, OptionalBattleRules) constructedRules;

        private ArmySetupRules CurrentArmyRules() => new(nextPilotAbilities,
            nextOptionalRules.HasFlag(OptionalBattleRules.SpecialCommand), nextBspEnabled,
            nextOptionalRules.HasFlag(OptionalBattleRules.Minefields), nextAlternateAmmunition);

        private void ConfigureTacticalBattles()
        {
            hud.ConfigureTacticalBattles(OpenTacticalBuilder, () => ActiveTacticalBattle != null, EditTacticalSetup, ReturnTacticalMenu);
            hud.ConfigureCampaignBattle(BeginCampaignBattle, CampaignCheckpointControls, ReviewCampaignResult, () => campaignBattle != null);
        }

        private void OpenTacticalBuilder(TacticalMode mode)
        {
            if (animation.Busy) { hud.ShowHint("Wait for the current battle animation to finish."); return; }
            mapLibrary ??= new MapLibrary(Path.Combine(Application.persistentDataPath, "Maps"), terrains.Keys);
            hud.OpenTacticalBuilder(mode, mapLibrary, OpenSandboxScenario);
        }

        private void EditTacticalSetup()
        {
            if (animation.Busy || ActiveTacticalBattle == null) return;
            hud.HideBattleEnd();
            if (scenarioPlaytest) OpenScenarioEditor();
            else OpenTacticalBuilder(ActiveTacticalBattle.Mode);
        }

        private void ReturnTacticalMenu()
        {
            if (animation.Busy) return;
            ShowMap(MapSize.Small, 0);
            hud.OpenTacticalReturnMenu();
        }

        private void OpenSandboxScenario(ScenarioFile file, ProceduralBoard board)
        {
            OpenScenarioEditor();
            BeforeScenarioReplace(() =>
            {
                if (board != null)
                {
                    var document = file.GetMap();
                    AddGeneratedAssets(document, board);
                    file.SetMap(document);
                }
                OpenScenarioFile(file, clean: false);
                returnToSandbox = true;
            });
        }

        internal bool StartArmyBattle(ArmyBattleSetup setup)
        {
            if (setup == null || animation.Busy) return false;
            constructedBattle = setup;
            var scenario = setup.Scenario;
            constructedRules = scenario != null
                ? (scenario.AttackMethod, scenario.Ammunition, scenario.PilotAbilities, scenario.BattlefieldSupport, scenario.Rules)
                : (setup.Rules?.Attack ?? nextAttackMethod, setup.Rules?.Ammo ?? nextAlternateAmmunition,
                    setup.Rules?.Pilots ?? nextPilotAbilities, setup.Rules?.Support ?? nextBspEnabled, setup.Rules?.Options ?? nextOptionalRules);
            if (scenario != null && scenario.AlliedAi != scenario.EnemyAi)
            {
                scenarioPriorDifficulty ??= manualAiDifficulty;
                SetManualAiDifficulty(scenario.AlliedAi ? scenario.AlliedDifficulty : scenario.EnemyDifficulty);
            }
            if (setup.Automation.Mode == ArmyPlayback.Headless)
            {
                editingPreview = false;
                BeginHeadlessAutomation(setup);
            }
            else ShowMap(setup.BoardSize, 0, scenario: BattlefieldFixture.ConstructedArmy);
            return true;
        }
    }

    internal sealed partial class PrototypeHud
    {
        private ArmyBuilderView armyBuilder;
        private ArmyBuilderView regularArmyBuilder, scenarioArmyBuilder;
        private Func<ArmySetupRules> armyRules;
        private readonly Dictionary<TacticalMode, ArmyBuilderView> tacticalBuilders = new();
        private Action<TacticalMode> openTacticalBuilder;
        private Func<bool> hasTacticalResults;
        private Action editTacticalResult, returnTacticalMenu;
        private TacticalMode customBattlePreset = TacticalMode.Skirmish;

        private void OpenCustomBattle() => openTacticalBuilder?.Invoke(customBattlePreset);

        internal void ConfigureTacticalBattles(Action<TacticalMode> open, Func<bool> hasResults, Action edit, Action menu) =>
            (openTacticalBuilder, hasTacticalResults, editTacticalResult, returnTacticalMenu) = (open, hasResults, edit, menu);

        internal void OpenTacticalReturnMenu() => OpenMainMenu();

        internal void OpenTacticalBuilder(TacticalMode mode, MapLibrary maps, Action<ScenarioFile, ProceduralBoard> edit,
            string draftDirectory = null, ArmyLibrary library = null)
        {
            customBattlePreset = mode;
            SetDrawer(Drawer.None);
            ShowHint(null);
            if (!tacticalBuilders.TryGetValue(mode, out var builder))
            {
                builder = new ArmyBuilderView(canvasRect, browserCatalog, armyRules, playArmy, OpenTacticalReturnMenu, library,
                    battleRules: ArmyBattleRuleOptions, mapRules: nextOptionalRules, battleMode: mode, battleMaps: maps,
                    draftDirectory: draftDirectory);
                tacticalBuilders.Add(mode, builder);
            }
            armyBuilder = builder;
            builder.EditCustomScenario = edit;
            builder.SwitchTacticalPreset = next => OpenTacticalBuilder(next, maps, edit, draftDirectory, library);
            armyBuilder.CaptureRules = SaveArmyRules;
            armyBuilder.RestoreRules = ApplyArmyRules;
            armyBuilder.RosterPainter = OpenRosterPainter;
            armyBuilder.Open(width, height, touch);
        }
        private Func<ArmyBattleSetup, bool> playArmy;

        internal bool HasOpenArmyBuilder => armyBuilder?.IsOpen == true;
        internal LocalUnitDatabase ScenarioCatalog => browserCatalog;

        internal void ConfigureArmyBuilder(Func<ArmySetupRules> rules, Func<ArmyBattleSetup, bool> start) =>
            (armyRules, playArmy) = (rules, start);

        private Action afterArmyBuilder;

        internal void OpenArmyBuilder() => OpenEditedMapArmyBuilder(null, OpenMainMenu);

        internal void OpenEditedMapArmyBuilder(MapDocument document, Action after)
        {
            SetDrawer(Drawer.None);
            ShowHint(null);
            afterArmyBuilder = after;
            regularArmyBuilder ??= new ArmyBuilderView(canvasRect, browserCatalog, armyRules, playArmy, () => afterArmyBuilder?.Invoke(),
                battleRules: ArmyBattleRuleOptions, mapRules: nextOptionalRules);
            armyBuilder = regularArmyBuilder;
            armyBuilder.CaptureRules = SaveArmyRules;
            armyBuilder.RestoreRules = ApplyArmyRules;
            armyBuilder.RosterPainter = OpenRosterPainter;
            armyBuilder.UsePlaytestMap(document);
            armyBuilder.Open(width, height, touch);
        }

        private ScenarioFile armyScenario;
        private Action<ScenarioFile> finishedScenarioForces;

        internal void OpenScenarioArmyBuilder(ScenarioFile file, Action<ScenarioFile> complete)
        {
            SetDrawer(Drawer.None);
            ShowHint(null);
            armyScenario = file;
            finishedScenarioForces = complete;
            scenarioArmyBuilder ??= new ArmyBuilderView(canvasRect, browserCatalog, () => new ArmySetupRules(
                armyScenario.PilotAbilities, armyScenario.Rules.HasFlag(OptionalBattleRules.SpecialCommand), armyScenario.BattlefieldSupport,
                armyScenario.Rules.HasFlag(OptionalBattleRules.Minefields), armyScenario.Ammunition), playArmy,
                () => finishedScenarioForces?.Invoke(null));
            armyBuilder = scenarioArmyBuilder;
            armyBuilder.RosterPainter = OpenRosterPainter;
            armyBuilder.EditScenarioForces(file, result => finishedScenarioForces?.Invoke(result));
            armyBuilder.Open(width, height, touch);
        }

        private ArmyBuilderView.RuleState SaveArmyRules() => new(nextAttackMethod?.Invoke(), nextAlternateAmmunition?.Invoke(),
            nextPilotAbilities?.Invoke(), nextBsp?.Invoke(), nextEnvironment?.Invoke(), nextFire?.Invoke(), nextOptionalRules?.Invoke());

        private void ApplyArmyRules(ArmyBuilderView.RuleState state)
        {
            for (int attempt = 0; attempt < 3 && state.Attack.HasValue && state.Attack != nextAttackMethod?.Invoke(); attempt++)
                cycleAttackMethod?.Invoke();
            Toggle(state.Ammo, nextAlternateAmmunition, toggleAlternateAmmunition);
            Toggle(state.Pilots, nextPilotAbilities, togglePilotAbilities);
            Toggle(state.Support, nextBsp, toggleBsp);
            Toggle(state.Environment, nextEnvironment, toggleEnvironment);
            Toggle(state.Fire, nextFire, toggleFire);
            if (state.Options is { } expected && nextOptionalRules != null)
            {
                var changed = expected ^ nextOptionalRules();
                foreach (var (flag, _) in optionalRules)
                    if ((changed & flag) != 0) toggleOptionalRule?.Invoke(flag);
            }

            static void Toggle(bool? expected, Func<bool> read, Action toggle)
            {
                if (expected.HasValue && read != null && read() != expected.Value) toggle?.Invoke();
            }
        }

        private IEnumerable<(string Label, Action Toggle)> ArmyBattleRuleOptions()
        {
            if (nextAttackMethod != null) yield return ($"Resolution · {MethodLabel(nextAttackMethod())}", cycleAttackMethod);
            if (nextAlternateAmmunition != null) yield return Rule("Alternate ammunition", nextAlternateAmmunition(), toggleAlternateAmmunition);
            if (nextPilotAbilities != null) yield return Rule("Pilot abilities", nextPilotAbilities(), togglePilotAbilities);
            if (nextBsp != null) yield return Rule("Battlefield support", nextBsp(), toggleBsp);
            if (nextEnvironment != null) yield return Rule("Environmental rules", nextEnvironment(), toggleEnvironment);
            if (nextFire != null) yield return Rule("Fire and smoke", nextFire(), toggleFire);
            if (nextOptionalRules != null)
            {
                var active = nextOptionalRules();
                foreach (var (flag, name) in optionalRules)
                    yield return Rule(name, (active & flag) != 0, () => toggleOptionalRule(flag));
            }

            static (string, Action) Rule(string name, bool enabled, Action toggle) => ($"{name} · {(enabled ? "On" : "Off")}", toggle);
        }

        internal void UpdateArmyBuilder(bool back) => armyBuilder.Tick(back);
        internal void CancelArmyDrag() => armyBuilder?.CancelDrag();
    }
}
