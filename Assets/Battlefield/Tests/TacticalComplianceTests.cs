using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield.Tests
{
    public sealed class TacticalComplianceTests
    {
        private static readonly Hex Start = new(4, 4);
        private static readonly Hex Mid = Start.Neighbor(HexDirection.North);
        private static readonly Hex Beyond = Mid.Neighbor(HexDirection.North);

        [TestCase(false, false, 2)]
        [TestCase(true, true, 0)]
        public void AdvancedVegetationCombinesObstructionAndTakesTheLargestModifier(bool thirdCell, bool blocked, int modifier)
        {
            var target = Beyond.Neighbor(HexDirection.North).Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile(
                hex.Equals(Mid) ? "light-woods" : hex.Equals(Beyond) ? "heavy-jungle" :
                thirdCell && hex.Equals(target.Neighbor(HexDirection.South)) ? "light-woods" : "clear", 0));
            var (turn, _, attacker, other) = Setup(map, target: target);
            HoldAll(turn, attacker, other);
            var preview = turn.PreviewAttack(attacker, other);
            Assert.That(preview.Legal, Is.EqualTo(!blocked));
            if (!blocked) Assert.That(preview.Woods, Is.EqualTo(modifier));
        }

        [Test]
        public void ReplacementVegetationMovementTableKeepsDensityAndMotiveRestrictions()
        {
            var ground = new Tile("clear", 0);
            var heavy = new Tile("heavy-woods", 0);
            var ultra = new Tile("ultra-jungle", 0);
            Assert.That(GroundMovement.TryCost(ground, heavy, Profile(UnitKind.BattleMech), out int mech), Is.True);
            Assert.That(mech, Is.EqualTo(6));
            Assert.That(GroundMovement.TryCost(ground, heavy, Profile(UnitKind.CombatVehicle, GroundMotive.Tracked), out _), Is.False);
            Assert.That(GroundMovement.TryCost(ground, ultra, Profile(UnitKind.BattleMech), out _), Is.False);
            Assert.That(GroundMovement.TryCost(ground, ultra, Profile(UnitKind.ConventionalInfantry, GroundMotive.Foot), out int infantry), Is.True);
            Assert.That(infantry, Is.EqualTo(10));
        }

        [Test]
        public void BoggingInterruptsAtTheCheckedHexAndZerosTargetMovement()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile(hex.Equals(Mid) ? "mud" : "clear", 0));
            var dice = new Queue<int>(new[] { 1, 1 });
            var (turn, roster, mover, target) = Setup(map, dice: dice.Dequeue);
            Assert.That(turn.RollInitiative(), Is.True);
            var plan = MoveVia(roster, mover, Beyond);
            Assert.That(plan.TerrainInterrupted, Is.True);
            Assert.That(mover.Position, Is.EqualTo(Mid));
            Assert.That(mover.Bogged, Is.True);
            turn.Hold(target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PreviewAttack(target, mover).Target, Is.EqualTo(0));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void ThinIceBreaksAndStopsTheRouteAtTheNewWaterHex()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile(hex.Equals(Mid) ? "thin-ice" : "clear", 0));
            var dice = new Queue<int>(new[] { 6 });
            var (turn, roster, mover, _) = Setup(map, dice: dice.Dequeue);
            Assert.That(turn.RollInitiative(), Is.True);
            var plan = MoveVia(roster, mover, Beyond);
            Assert.That(plan.TerrainInterrupted, Is.True);
            Assert.That(mover.Position, Is.EqualTo(Mid));
            Assert.That(map[Mid].WaterDepth, Is.EqualTo(2));
            Assert.That(mover.Readout.Armor, Is.EqualTo(4));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void FailedSkidHitsElevationAndStopsInLastLegalHex()
        {
            var cliff = Beyond.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Mid) ? new Tile("paved", 0) :
                new Tile("clear", hex.Equals(cliff) ? 2 : 0));
            var dice = new Queue<int>(new[] { 1, 1, 1 });
            var (turn, roster, mover, _) = Setup(map, dice: dice.Dequeue);
            turn.RollInitiative();
            var plan = Move(roster, mover, Beyond, MovementMode.Sprint);
            Assert.That(plan.TerrainInterrupted, Is.True);
            Assert.That(mover.Position, Is.EqualTo(Beyond));
            Assert.That(mover.Readout.Armor, Is.EqualTo(3));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void RapidsDriftOneLegalHexAtMovementHandoff()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Start) || hex.Equals(Mid)
                ? new Tile("water", -1, rapidsFlow: HexDirection.North) : new Tile("clear", 0));
            var dice = new Queue<int>(new[] { 1, 1 });
            var (turn, _, mover, other) = Setup(map, dice: dice.Dequeue);
            HoldAll(turn, mover, other);
            Assert.That(mover.Position, Is.EqualTo(Mid));
            Assert.That(dice, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ForcedRetreatPreviewsDetourAndRemovesSurvivorOnHomeEdge(bool phasePass)
        {
            var origin = Hex.FromOffset(5, 3);
            var obstacle = origin.Neighbor(HexDirection.South);
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile("clear", hex.Equals(obstacle) ? 4 : 0));
            var (turn, roster, unit, _) = Setup(map, origin: origin, initialArmor: 0, initialStructure: 2);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(unit.Withdrawing, Is.True);
            Assert.That(turn.Hold(unit), Is.False);
            if (phasePass)
            {
                Assert.That(turn.PassMovementSide(unit.Team), Is.True);
                Assert.That(turn.AdvanceWithoutInput(), Is.False);
                Assert.That(turn.CanMove(unit), Is.True);
                Assert.That(unit.Position, Is.EqualTo(origin));
            }
            var plan = roster.BeginMovement(unit);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.Destination.ToOffset().Row, Is.Zero);
            Assert.That(plan.LockedPath.Contains(obstacle), Is.False);
            Assert.That(plan.LockWaypoint(origin.Neighbor(HexDirection.North)), Is.False);
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.NorthWest), Is.True);
            Assert.That(unit.Withdrawn, Is.True);
            Assert.That(unit.IsDestroyed, Is.False);
            Assert.That(turn.WithdrawnUnits.Single(), Is.SameAs(unit));
            Assert.That(roster.TryGet(plan.Destination, out _), Is.False);
        }

        [Test]
        public void InfantryDamageRoutesAtEndAndLaterRecoversNerve()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var combat = new Queue<int>(new[] { 6, 6, 1, 1, 6, 6 });
            var (turn, roster, attacker, target) = Setup(map, dice: combat.Dequeue, infantry: true, target: Beyond);
            HoldAll(turn, attacker, target);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            Assert.That(target.Routed, Is.False);
            FinishEnd(turn);
            Assert.That(target.Routed && target.Withdrawing, Is.True);
            Assert.That(turn.RollInitiative(), Is.True);
            turn.Hold(attacker);
            Move(roster, target, target.Position);
            Assert.That(target.Routed, Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            FinishEnd(turn);
            Assert.That(target.Routed, Is.False);
            Assert.That(combat, Is.Empty);
        }

        [Test]
        public void BerserkersPromptPrecedesInitiativeAndChangesTheAttackTn()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var (turn, _, commander, other) = Setup(map, target: Beyond);
            Assert.That(turn.ConfigureCommand(Team.Allied, commander, null, new[] { CommandAbility.Berserkers }), Is.True);
            Assert.That(turn.RollInitiative(), Is.False);
            Assert.That(turn.PendingCommandChoice, Is.EqualTo(Team.Allied));
            Assert.That(turn.RespondToCommandChoice(true), Is.True);
            Assert.That(turn.Hold(commander), Is.True);
            Assert.That(turn.Hold(other), Is.True);
            var preview = turn.PreviewAttack(commander, other);
            Assert.That(preview.CommandModifier, Is.EqualTo(-1));
        }

        [Test]
        public void TacticalGeniusRerollsOnlyTheLosingCommandersDice()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var dice = new Queue<int>(new[] { 1, 1, 4, 4, 5, 5 });
            var turn = new BattleTurn(roster, dice.Dequeue);
            var command = new UnitProfile("GEN", UnitKind.BattleMech, true, 0, 3, 2, 1, "2", "2", "1", 0, 5, 4,
                spa: new[] { PilotRules.Tag("Tactical Genius") });
            Assert.That(roster.TryPlace(new UnitDefinition("genius", "Commander", 8, command), Team.Allied, Start,
                HexDirection.North, out var commander), Is.True);
            Assert.That(roster.TryPlace(new UnitDefinition("opfor", "Opponent", 8, Profile(UnitKind.BattleMech)), Team.Enemy, Beyond,
                HexDirection.South, out _), Is.True);
            Assert.That(turn.ConfigureCommand(Team.Allied, commander, null, Array.Empty<CommandAbility>()), Is.True);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Initiative));
            Assert.That(turn.TacticalGeniusPending, Is.True);
            Assert.That(turn.RespondToCommandChoice(true), Is.True);
            Assert.That(turn.Winner, Is.EqualTo(Team.Allied));
            Assert.That(turn.EnemyRoll, Is.EqualTo(8));
            Assert.That(turn.AlliedRoll, Is.EqualTo(10));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void EngineeringClearsWoodsAtTheRateInTheReplacementTable()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile(hex.Equals(Start) ? "light-woods" : "clear", 0));
            var roster = new UnitRoster(map);
            int initiative = 0;
            var turn = new BattleTurn(roster, () => initiative++ % 4 < 2 ? 1 : 6);
            var engineer = new UnitProfile("ENG", UnitKind.BattleMech, true, 0, 4, 2, 1, "2", "2", "1", 0, 5, 4,
                new[] { new AbilityTag("ENG", "") });
            Assert.That(roster.TryPlace(new UnitDefinition("engineer", "Engineer", 8, engineer), Team.Allied, Start,
                HexDirection.North, out var unit), Is.True);
            Assert.That(roster.TryPlace(new UnitDefinition("opfor", "Opponent", 8, Profile(UnitKind.BattleMech)), Team.Enemy, Beyond,
                HexDirection.South, out var opponent), Is.True);
            for (int i = 0; i < 2; i++)
            {
                HoldAll(turn, unit, opponent);
                Assert.That(turn.DeclareWoodsClearance(unit), Is.True);
                Assert.That(turn.DeclareAttack(unit, opponent), Is.False);
                turn.FinishCombatSide(Team.Allied);
                turn.FinishCombatSide(Team.Enemy);
                if (i == 0) Assert.That(turn.TerrainFactorAt(Start), Is.EqualTo(2));
                FinishEnd(turn);
            }
            Assert.That(map[Start].TerrainId, Is.EqualTo("rough"));
        }

        private static (BattleTurn Turn, UnitRoster Roster, UnitState Allied, UnitState Enemy) Setup(BattlefieldMap map,
            Func<int> dice = null, Hex? origin = null, Hex? target = null, int initialArmor = 5, int initialStructure = 4,
            bool infantry = false)
        {
            var roster = new UnitRoster(map);
            int initiative = 0;
            var turn = new BattleTurn(roster, () => initiative++ % 4 < 2 ? 1 : 6,
                sprintingEnabled: true, combatDie: dice ?? (() => 5), criticalDie: () => 3);
            Assert.That(turn.SetHomeEdges(HomeEdge.LowRow, HomeEdge.HighRow), Is.True);
            var mech = Profile(UnitKind.BattleMech);
            var enemy = infantry ? Profile(UnitKind.ConventionalInfantry, GroundMotive.Foot) : mech;
            Assert.That(roster.TryPlace(new UnitDefinition("allied", "Allied test", 10, mech), Team.Allied, origin ?? Start,
                HexDirection.North, out var allied,
                snapshot: new UnitReadout(mech, initialArmor, initialStructure, HeatStage.Cool, maxArmor: 5, maxStructure: 4)), Is.True);
            Assert.That(roster.TryPlace(new UnitDefinition("enemy", "Enemy test", 6, enemy), Team.Enemy, target ?? new Hex(4, 10),
                HexDirection.South, out var other), Is.True);
            return (turn, roster, allied, other);
        }

        private static UnitProfile Profile(UnitKind kind, GroundMotive motive = GroundMotive.Mech) =>
            new("TST", kind, true, 0, 4, 2, 2, "3", "3", "1", 1,
                kind == UnitKind.ConventionalInfantry ? 1 : 5, 4, motive: motive);

        private static void HoldAll(BattleTurn turn, params UnitState[] units)
        {
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement) Assert.That(turn.Hold(Array.Find(units, turn.CanMove)), Is.True);
        }

        private static MovementPlan MoveVia(UnitRoster roster, UnitState unit, Hex destination)
        {
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.LockWaypoint(Mid), Is.True);
            Assert.That(plan.LockWaypoint(destination), Is.True);
            Assert.That(plan.LockDestination() && plan.Confirm(unit.Facing), Is.True);
            return plan;
        }

        private static MovementPlan Move(UnitRoster roster, UnitState unit, Hex hex, MovementMode mode = MovementMode.Ground)
        {
            var plan = roster.BeginMovement(unit, mode);
            Assert.That(plan, Is.Not.Null);
            if (plan.WaypointCount == 0) Assert.That(plan.LockWaypoint(hex), Is.True);
            Assert.That(plan.LockDestination() && plan.Confirm(unit.Facing), Is.True);
            return plan;
        }

        private static void FinishEnd(BattleTurn turn)
        {
            while (turn.Phase == TurnPhase.End) Assert.That(turn.AdvanceEnd(), Is.True);
        }
    }
}
