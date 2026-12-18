using System;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private ArmyBattleSetup constructedBattle;
        private (AttackMethod, bool, bool, bool, OptionalBattleRules) constructedRules;

        private ArmySetupRules CurrentArmyRules() => new(nextPilotAbilities,
            nextOptionalRules.HasFlag(OptionalBattleRules.SpecialCommand), nextBspEnabled,
            nextOptionalRules.HasFlag(OptionalBattleRules.Minefields), nextAlternateAmmunition);

        private bool StartArmyBattle(ArmyBattleSetup setup)
        {
            if (setup == null || animation.Busy) return false;
            constructedBattle = setup;
            constructedRules = (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled, nextOptionalRules);
            ShowMap(setup.BoardSize, 0, scenario: BattlefieldFixture.ConstructedArmy);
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

        internal void OpenArmyBuilder()
        {
            SetDrawer(Drawer.None);
            ShowHint(null);
            armyBuilder ??= new ArmyBuilderView(canvasRect, browserCatalog, armyRules, playArmy, () => SetDrawer(Drawer.Menu));
            armyBuilder.Open(width, height, touch);
        }

        internal void UpdateArmyBuilder(bool back) => armyBuilder.Tick(back);
    }
}
