using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class BattlefieldSupportTests
    {
        private static readonly Hex Origin = Hex.FromOffset(6, 8);
        private static readonly Hex EnemyPosition = Origin.Neighbor(HexDirection.North);
        private static readonly Hex Aim = Hex.FromOffset(11, 10);

        [Test]
        public void ForceBuilderSupportReservationsAreAtomicAndUseSeparateSideBudgets()
        {
            var (_, turn, _, _) = Setup();
            var allied = new int[SupportRules.Count];
            var enemy = new int[SupportRules.Count];
            allied[(int)BattlefieldSupport.LightMines] = 1;
            enemy[(int)BattlefieldSupport.LongTom] = 4;
            Assert.That(turn.TryPreallocateSupport(allied, enemy), Is.False);
            Assert.That(turn.RemainingSupportPoints(Team.Allied), Is.EqualTo(12m));
            Assert.That(turn.SupportCount(Team.Allied, BattlefieldSupport.LightMines), Is.Zero);
            enemy[(int)BattlefieldSupport.LongTom] = 1;
            Assert.That(turn.TryPreallocateSupport(allied, enemy), Is.True);
            Assert.That(turn.TryPreallocateSupport(allied, enemy), Is.False);
            Assert.That(turn.RemainingSupportPoints(Team.Allied), Is.EqualTo(11.5m));
            Assert.That(turn.RemainingSupportPoints(Team.Enemy), Is.EqualTo(7m));
            Assert.That(turn.SupportCount(Team.Enemy, BattlefieldSupport.LongTom), Is.EqualTo(1));
            Assert.That(turn.CompleteSupportSetup(Team.Allied), Is.False);
            Assert.That(turn.PlaceSupportMinefield(Team.Allied, BattlefieldSupport.LightMines, Aim), Is.True);
            Assert.That(turn.CompleteSupportSetup(Team.Allied), Is.True);
            Assert.That(turn.CompleteSupportSetup(Team.Enemy), Is.True);
        }

        [Test]
        public void ScenarioBudgetAndMinePlacementAreLockedBeforeInitiative()
        {
            var (_, turn, _, _) = Setup();
            Assert.That(turn.BattlefieldSupportEnabled, Is.True);
            Assert.That(turn.RollInitiative(), Is.False);
            Assert.That(turn.PurchaseSupport(Team.Enemy, BattlefieldSupport.LightMines), Is.False);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightMines), Is.True);
            Assert.That(turn.RemainingSupportPoints(Team.Allied), Is.EqualTo(11.5m));
            Assert.That(turn.CompleteSupportSetup(Team.Allied), Is.False);
            Assert.That(turn.PlaceSupportMinefield(Team.Allied, BattlefieldSupport.LightMines, Aim), Is.True);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LongTom), Is.True);
            Assert.That(turn.RefundSupport(Team.Allied, BattlefieldSupport.LongTom), Is.True);
            Assert.That(turn.CompleteSupportSetup(Team.Allied), Is.True);
            Assert.That(turn.PurchaseSupport(Team.Enemy, BattlefieldSupport.MediumMines), Is.True);
            Assert.That(turn.PlaceSupportMinefield(Team.Enemy, BattlefieldSupport.MediumMines, Aim.Neighbor(HexDirection.North)), Is.False);
            Assert.That(turn.RefundSupport(Team.Enemy, BattlefieldSupport.MediumMines), Is.True);
            Assert.That(turn.CompleteSupportSetup(Team.Enemy), Is.True);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike), Is.False);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.SupportMinefields.Count, Is.EqualTo(1));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void FixedSupportUsesNoSpaOrWeaponDiceAndPreservesCombatTiming(AttackMethod method)
        {
            var dice = new Queue<int>(new[] { 2, 3 });
            var (_, turn, allied, enemy) = Setup(() => dice.Dequeue(), method: method);
            Assert.That(allied.HasSpa(PilotAbility.HumanTro), Is.True);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike);
            BeginCombat(turn, allied, enemy);
            Assert.That(turn.PreviewSupport(Team.Enemy, BattlefieldSupport.LightStrike, enemy.Position, enemy).Legal, Is.False);
            Assert.That(turn.PreviewSupport(Team.Allied, BattlefieldSupport.LightStrike, allied.Position, allied).Legal, Is.False);
            var preview = turn.PreviewSupport(Team.Allied, BattlefieldSupport.LightStrike, enemy.Position, enemy);
            Assert.That(preview.HitChance, Is.EqualTo(30d / 36d));
            Assert.That(dice.Count, Is.EqualTo(2));
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.LightStrike, enemy.Position, enemy), Is.True);
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.LightStrike, enemy.Position, enemy), Is.False);
            Assert.That(enemy.Readout.Armor, Is.EqualTo(10));
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(dice.Count, Is.Zero);
            Assert.That(enemy.Readout.Armor, Is.EqualTo(9));
            Assert.That(turn.IsCombatAttacker(enemy), Is.True);
            Assert.That(allied.HumanTroSpent, Is.False);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(enemy.Readout.Armor, Is.EqualTo(9));
        }

        [Test]
        public void AirCoverUsesCrossClassErrataNumberAndSuccessfulReactionSpendsBothOptions()
        {
            var dice = new Queue<int>(new[] { 4, 5 });
            var (_, turn, allied, enemy) = Setup(dice.Dequeue);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.HeavyStrike);
            turn.CompleteSupportSetup(Team.Allied);
            turn.PurchaseSupport(Team.Enemy, BattlefieldSupport.LightAirCover);
            BeginCombat(turn, allied, enemy);
            Assert.That(SupportRules.AirCoverNumber(BattlefieldSupport.LightAirCover, BattlefieldSupport.HeavyStrike), Is.EqualTo(9));
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.HeavyStrike, enemy.Position, enemy), Is.True);
            Assert.That(turn.SupportDefender, Is.EqualTo(Team.Enemy));
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.False);
            Assert.That(turn.RespondToSupport(Team.Allied, null), Is.False);
            Assert.That(turn.RespondToSupport(Team.Enemy, BattlefieldSupport.LightAirCover), Is.True);
            Assert.That(turn.RespondToSupport(Team.Enemy, BattlefieldSupport.LightAirCover), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            turn.AdvanceEnd();
            Assert.That(enemy.Readout.Armor, Is.EqualTo(10));
            Assert.That(dice.Count, Is.Zero);
        }

        [Test]
        public void MissScattersByIndependentDiceAndAppliesLongTomInnerAndFringeDamage()
        {
            var dice = new Queue<int>(new[] { 2, 2, 1, 2 });
            var (_, turn, allied, enemy) = Setup(dice.Dequeue);
            var north = SupportRules.Offset(Origin, HexDirection.North, 2);
            var aim = SupportRules.Offset(north, HexDirection.South, 2);
            var log = new List<string>();
            turn.HistoryLogged += (line, _) => log.Add(line);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LongTom);
            BeginCombat(turn, allied, enemy);
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.LongTom, aim), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(log, Has.Some.Contains("scatter dice 1 (direction), 2 (4 inches)"));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(enemy.Readout.Armor, Is.EqualTo(7));
            Assert.That(allied.Readout.Armor, Is.EqualTo(9));
            Assert.That(dice.Count, Is.Zero);
        }

        [Test]
        public void StrafingRollsIndependentlyForBothSidesAlongACompleteStraightLane()
        {
            var dice = new Queue<int>(new[] { 3, 4, 2, 4 });
            var (_, turn, allied, enemy) = Setup(dice.Dequeue);
            var end = SupportRules.Offset(Origin, HexDirection.North, 4);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.Strafing);
            BeginCombat(turn, allied, enemy);
            Assert.That(turn.PreviewSupport(Team.Allied, BattlefieldSupport.Strafing, Origin,
                laneEnd: end.Neighbor(HexDirection.NorthEast)).Legal, Is.False);
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.Strafing, Origin, laneEnd: end), Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(allied.Readout.Armor, Is.EqualTo(8));
            Assert.That(enemy.Readout.Armor, Is.EqualTo(10));
            Assert.That(dice.Count, Is.Zero);
        }

        [Test]
        public void FailedCoverRollLetsBombingDamageUnitsAtAnyElevationExceptSubmergedUnits()
        {
            var dice = new Queue<int>(new[] { 1, 1, 4, 5 });
            var (_, turn, allied, enemy) = Setup(dice.Dequeue, tiles: hex =>
                hex.Equals(EnemyPosition) ? new Tile("water", -2) : new Tile("clear", 3));
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.HeavyBombing);
            turn.CompleteSupportSetup(Team.Allied);
            turn.PurchaseSupport(Team.Enemy, BattlefieldSupport.HeavyAirCover);
            BeginCombat(turn, allied, enemy);
            Assert.That(turn.PreviewSupport(Team.Allied, BattlefieldSupport.LightStrike, enemy.Position, enemy).Legal, Is.False);
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.HeavyBombing, enemy.Position), Is.True);
            Assert.That(turn.RespondToSupport(Team.Enemy, BattlefieldSupport.HeavyAirCover), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(allied.Readout.Armor, Is.EqualTo(8));
            Assert.That(enemy.Readout.Armor, Is.EqualTo(10));
            Assert.That(dice.Count, Is.Zero);
        }

        [Test]
        public void OpposingLethalStrikesBothResolveBeforeDestruction()
        {
            var (_, turn, allied, enemy) = Setup(durability: (0, 1));
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike);
            turn.CompleteSupportSetup(Team.Allied);
            turn.PurchaseSupport(Team.Enemy, BattlefieldSupport.LightStrike);
            BeginCombat(turn, allied, enemy);
            Assert.That(turn.DeclareSupport(Team.Allied, BattlefieldSupport.LightStrike, enemy.Position, enemy), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(enemy.Readout.Structure, Is.Zero);
            Assert.That(enemy.IsDestroyed, Is.False);
            Assert.That(turn.DeclareSupport(Team.Enemy, BattlefieldSupport.LightStrike, allied.Position, allied), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceWithoutInput();
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Draw));
        }

        [Test]
        public void MinesOnlyTriggerOnEntryOrLandingAndClearOnFirstHit()
        {
            var dice = new Queue<int>(new[] { 2, 3, 4, 5 });
            var (roster, turn, allied, enemy) = Setup(dice.Dequeue);
            var center = SupportRules.Offset(Origin, HexDirection.South, 3);
            var edge = Origin.Neighbor(HexDirection.South);
            turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightMines);
            Assert.That(turn.PlaceSupportMinefield(Team.Allied, BattlefieldSupport.LightMines, center), Is.True);
            turn.CompleteSupportSetup(Team.Allied);
            turn.CompleteSupportSetup(Team.Enemy);
            turn.RollInitiative();
            var route = roster.BeginMovement(allied);
            Assert.That(route.LockWaypoint(edge), Is.True);
            Assert.That(route.LockWaypoint(edge.Neighbor(HexDirection.South)), Is.True);
            Assert.That(route.LockDestination() && route.Confirm(HexDirection.South), Is.True);
            Assert.That(dice.Count, Is.EqualTo(2));
            Assert.That(turn.SupportMinefields.Count, Is.EqualTo(1));
            Assert.That(allied.Readout.Armor, Is.EqualTo(10));
            var jump = roster.BeginMovement(allied, MovementMode.Jump);
            Assert.That(jump, Is.Null, "A spent movement slot cannot land again this turn.");
            Assert.That(turn.Hold(enemy), Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            while (turn.Phase == TurnPhase.End) turn.AdvanceEnd();
            turn.RollInitiative();
            jump = roster.BeginMovement(allied, MovementMode.Jump);
            Assert.That(jump.LockWaypoint(center), Is.True);
            Assert.That(jump.LockDestination() && jump.Confirm(HexDirection.South), Is.True);
            Assert.That(turn.SupportMinefields, Is.Empty);
            Assert.That(allied.Readout.Armor, Is.EqualTo(9));
            Assert.That(dice.Count, Is.Zero);
        }

        [Test]
        public void DisabledSupportIgnoresScenarioBudget()
        {
            var (_, turn, _, _) = Setup(enabled: false);
            Assert.That(turn.SupportSetupTeam, Is.Null);
            Assert.That(turn.RemainingSupportPoints(Team.Allied), Is.Zero);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike), Is.False);
            Assert.That(turn.RollInitiative(), Is.True);
        }

        private static (UnitRoster, BattleTurn, UnitState, UnitState) Setup(Func<int> combat = null, bool enabled = true,
            AttackMethod method = AttackMethod.Standard, Func<Hex, Tile> tiles = null, (int Armor, int Structure)? durability = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, tiles ?? (_ => new Tile("clear", 0))));
            int index = 0;
            int[] initiative = { 1, 1, 6, 6 };
            var turn = new BattleTurn(roster, () => initiative[index++ % initiative.Length], method: method,
                combatDie: combat ?? (() => 4), criticalDie: () => 3, battlefieldSupport: enabled, alliedBsp: 12, enemyBsp: 12);
            var profile = new UnitProfile("BSP-TEST", UnitKind.BattleMech, true, 0, 4, 2, 2, "2", "2", "2", 0, 10, 10,
                null, new[] { PilotRules.Tag("Human TRO") }, GroundMotive.Mech);
            var definition = new UnitDefinition("bsp", "Support test", 12, profile, jumpMove: 12);
            Assert.That(roster.TryPlace(definition, Team.Allied, Origin, HexDirection.North, out var allied, durabilityOverride: durability), Is.True);
            Assert.That(roster.TryPlace(definition, Team.Enemy, EnemyPosition, HexDirection.South, out var enemy, durabilityOverride: durability), Is.True);
            return (roster, turn, allied, enemy);
        }

        private static void BeginCombat(BattleTurn turn, UnitState allied, UnitState enemy)
        {
            while (turn.SupportSetupTeam is { } side) Assert.That(turn.CompleteSupportSetup(side), Is.True);
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(turn.CanMove(allied) ? allied : enemy), Is.True);
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Allied));
        }
    }
}
