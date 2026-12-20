using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private ArmyBattleSetup constructedBattle;
        private (AttackMethod, bool, bool, bool, OptionalBattleRules) constructedRules;

        private ArmySetupRules CurrentArmyRules() => new(nextPilotAbilities,
            nextOptionalRules.HasFlag(OptionalBattleRules.SpecialCommand), nextBspEnabled,
            nextOptionalRules.HasFlag(OptionalBattleRules.Minefields), nextAlternateAmmunition);

        internal bool StartArmyBattle(ArmyBattleSetup setup)
        {
            if (setup == null || animation.Busy) return false;
            constructedBattle = setup;
            var scenario = setup.Scenario;
            constructedRules = scenario != null
                ? (scenario.AttackMethod, scenario.Ammunition, scenario.PilotAbilities, scenario.BattlefieldSupport, scenario.Rules)
                : (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled, nextOptionalRules);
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
        private Func<ArmyBattleSetup, bool> playArmy;

        internal bool HasOpenArmyBuilder => armyBuilder?.IsOpen == true;
        internal LocalUnitDatabase ScenarioCatalog => browserCatalog;

        internal void ConfigureArmyBuilder(Func<ArmySetupRules> rules, Func<ArmyBattleSetup, bool> start) =>
            (armyRules, playArmy) = (rules, start);

        private Action afterArmyBuilder;

        internal void OpenArmyBuilder() => OpenEditedMapArmyBuilder(null, () => SetDrawer(Drawer.Menu));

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
