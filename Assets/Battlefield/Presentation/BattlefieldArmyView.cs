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
            constructedRules = (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled, nextOptionalRules);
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
        private Func<ArmySetupRules> armyRules;
        private Func<ArmyBattleSetup, bool> playArmy;

        internal bool HasOpenArmyBuilder => armyBuilder?.IsOpen == true;

        internal void ConfigureArmyBuilder(Func<ArmySetupRules> rules, Func<ArmyBattleSetup, bool> start) =>
            (armyRules, playArmy) = (rules, start);

        private Action afterArmyBuilder;

        internal void OpenArmyBuilder() => OpenEditedMapArmyBuilder(null, () => SetDrawer(Drawer.Menu));

        internal void OpenEditedMapArmyBuilder(MapDocument document, Action after)
        {
            SetDrawer(Drawer.None);
            ShowHint(null);
            afterArmyBuilder = after;
            armyBuilder ??= new ArmyBuilderView(canvasRect, browserCatalog, armyRules, playArmy, () => afterArmyBuilder?.Invoke(),
                battleRules: ArmyBattleRuleOptions, mapRules: nextOptionalRules);
            armyBuilder.UsePlaytestMap(document);
            armyBuilder.Open(width, height, touch);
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
