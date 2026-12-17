using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementModeTests
    {
        private static readonly Hex Start = new Hex(2, 4);

        [Test]
        public void SprintIsOptionalRoundsUpAndPreventsAttacksWhileRetainingTmm()
        {
            var clear = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var off = Setup(clear, false);
            Assert.That(off.roster.BeginMovement(off.blue, MovementMode.Sprint), Is.Null);
            var on = Setup(clear, true);
            var sprint = on.roster.BeginMovement(on.blue, MovementMode.Sprint);
            Assert.That(sprint.Remaining, Is.EqualTo(11));
            Assert.That(sprint.IsReachable(new Hex(2, 9)), Is.True);
            Assert.That(sprint.IsReachable(new Hex(2, 10)), Is.False);
            Assert.That(sprint.LockWaypoint(new Hex(2, 6)), Is.True);
            Assert.That(sprint.LockDestination(), Is.True);
            Assert.That(sprint.Confirm(HexDirection.North), Is.True);
            Assert.That(on.blue.Movement, Is.EqualTo(MovementMode.Sprint));
            on.turn.Hold(on.red);
            Assert.That(on.turn.DeclareAttack(on.blue, on.red), Is.False);
            Assert.That(on.turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(on.turn.PreviewAttack(on.red, on.blue).Target, Is.EqualTo(2));
        }

        [Test]
        public void JumpIgnoresCostsButChecksCeilingWaterDistanceAndOccupancy()
        {
            var map = BattlefieldMap.Create(MapSize.Small, h => h.R == 5 && h.Q == 2 ? new Tile("rough", 4) :
                h.R == 6 && h.Q == 2 ? new Tile("water", -2) : new Tile("clear", 0));
            var setup = Setup(map, true);
            var plan = setup.roster.BeginMovement(setup.blue, MovementMode.Jump);
            var water = new Hex(2, 6);
            var path = new List<Hex>();
            Assert.That(plan.Preview(water, path), Is.True);
            Assert.That(path, Is.EqualTo(new[] { Start, water }));
            Assert.That(plan.IsReachable(setup.red.Position), Is.False);
            Assert.That(plan.IsReachable(new Hex(2, 9)), Is.False);
            Assert.That(plan.LockWaypoint(water), Is.True);
            Assert.That(plan.Remaining, Is.EqualTo(4));
            Assert.That(plan.LockWaypoint(new Hex(1, 5)), Is.True);
            Assert.That(plan.LockedPath.Count, Is.EqualTo(2));
            Assert.That(plan.WaypointCount, Is.EqualTo(1));
            Assert.That(plan.Undo(), Is.True);
            Assert.That(plan.LockDestination(), Is.False);
            Assert.That(plan.LockWaypoint(water), Is.True);
            plan.LockDestination();
            Assert.That(plan.Confirm(HexDirection.SouthWest), Is.True);
            Assert.That(setup.blue.Facing, Is.EqualTo(HexDirection.SouthWest));
            Assert.That(setup.blue.Movement, Is.EqualTo(MovementMode.Jump));

            var blocked = Setup(BattlefieldMap.Create(MapSize.Small, h => new Tile("clear", 0,
                h.Equals(new Hex(2, 5)) ? 5 : 0)), true);
            Assert.That(blocked.roster.BeginMovement(blocked.blue, MovementMode.Jump).IsReachable(water), Is.False);
            var submerged = Setup(BattlefieldMap.Create(MapSize.Small, h => h.Equals(Start)
                ? new Tile("water", -1) : new Tile("clear", 0)), true);
            Assert.That(submerged.roster.BeginMovement(submerged.blue, MovementMode.Jump), Is.Null);
        }

        [TestCase(null, 3)]
        [TestCase("JMPW1", 2)]
        [TestCase("JMPS2", 5)]
        public void JumpTagsChangeTargetTmmButNotAllowance(string code, int targetModifier)
        {
            var setup = Setup(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)), true, code);
            var plan = setup.roster.BeginMovement(setup.blue, MovementMode.Jump);
            Assert.That(plan.Remaining, Is.EqualTo(8));
            plan.LockWaypoint(new Hex(2, 5));
            plan.LockDestination();
            plan.Confirm(HexDirection.North);
            setup.turn.Hold(setup.red);
            Assert.That(setup.turn.PreviewAttack(setup.blue, setup.red).Attacker, Is.EqualTo(2));
            setup.turn.FinishCombatSide(Team.Allied);
            Assert.That(setup.turn.PreviewAttack(setup.red, setup.blue).Target, Is.EqualTo(targetModifier));
        }

        [TestCase(MovementMode.Ground, PhysicalAttackIntent.Charge, 5, 2, 0, 5, true, null)]
        [TestCase(MovementMode.Ground, PhysicalAttackIntent.Charge, 5, 2, 0, 5, false, null)]
        [TestCase(MovementMode.Jump, PhysicalAttackIntent.Dfa, 6, 4, 5, 7, false, null)]
        [TestCase(MovementMode.Jump, PhysicalAttackIntent.Dfa, 7, 4, 5, 7, true, "JMPS2")]
        [TestCase(MovementMode.Jump, PhysicalAttackIntent.Dfa, 5, 4, 5, 7, true, "JMPW2")]
        public void PhysicalContactQueuesForCorrectCombatSide(MovementMode mode, PhysicalAttackIntent kind,
            int damage, int selfHit, int selfMiss, int number, bool hits, string jumpAbility)
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 4, 4, 2, "2", "2", "2", 0, 3, 3,
                jumpAbility == null ? null : new[] { new AbilityTag(jumpAbility, "") });
            var definition = new UnitDefinition("fixture", "Fixture", 12, profile, jumpMove: 12);
            roster.TryPlace(definition, Team.Allied, Start, HexDirection.North, out var attacker);
            roster.TryPlace(definition, Team.Enemy, new Hex(2, 7), HexDirection.South, out var target);
            var dice = new Queue<int>(new[] { 6, 6, 1, 1 });
            var attackDice = new Queue<int>(new[] { 6, 6, hits ? 6 : 1, hits ? 6 : 1 });
            var turn = new BattleTurn(roster, dice.Dequeue, method: AttackMethod.DualFactor, combatDie: attackDice.Dequeue);
            turn.RollInitiative();
            Assert.That(turn.Hold(target), Is.True);
            var plan = roster.BeginMovement(attacker, mode);
            Assert.That(plan.SetAttackIntent(kind), Is.True);
            var destinations = new List<Hex>();
            plan.CollectAttackDestinations(destinations);
            PhysicalAttackPreview preview = default;
            Assert.That(destinations.Exists(hex => plan.PreviewAttack(target, hex, out preview) && preview.Cost == 4), Is.True);
            Assert.That(preview.Destination.Distance(target.Position), Is.EqualTo(1));
            Assert.That(preview.Cost, Is.EqualTo(4));
            Assert.That(preview.TargetDamage, Is.EqualTo(damage));
            Assert.That(preview.SelfOnHit, Is.EqualTo(selfHit));
            Assert.That(preview.SelfOnMiss, Is.EqualTo(selfMiss));
            Assert.That(preview.Number, Is.EqualTo(number));
            Assert.That(plan.StageAttackApproach(target.Position), Is.False);
            Assert.That(plan.StageAttackApproach(preview.Destination), Is.True);
            Assert.That(attacker.Position, Is.EqualTo(Start));
            Assert.That(attacker.HasActed, Is.False);
            Assert.That(turn.Hold(attacker), Is.False);
            Assert.That(roster.BeginMovement(attacker, mode), Is.Null);
            Assert.That(plan.Undo(), Is.False);
            Assert.That(plan.Confirm(preview.Facing), Is.False);
            Assert.That(plan.CompleteAttack(target), Is.True);
            Assert.That(plan.CompleteAttack(target), Is.False);
            Assert.That(attacker.Position, Is.EqualTo(preview.Destination));
            Assert.That(attacker.MovementAttackIntent, Is.EqualTo(kind));
            Assert.That(turn.PreviewMelee(target, attacker, out _), Is.True);
            Assert.That(turn.DeclareMelee(target, attacker), Is.True);
            var allied = new List<AttackDeclaration>();
            turn.ResolveCombatSide += (team, attacks) => { if (team == Team.Allied) allied.AddRange(attacks); };
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.DeclareAttack(attacker, target), Is.False);
            Assert.That(turn.AdvanceExhaustedCombat(), Is.True, "The pending physical attack still resolves during automatic handoff.");
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.End));
            Assert.That(allied.Count, Is.EqualTo(1));
            Assert.That(allied[0].Physical.Value.Kind, Is.EqualTo(kind));
            var result = turn.CombatResults[1];
            Assert.That(result.TargetDamage, Is.EqualTo(hits ? damage : 0));
            Assert.That(result.SelfDamage, Is.EqualTo(hits ? selfHit : selfMiss));
            var checks = !hits ? CriticalTrigger.None : kind == PhysicalAttackIntent.Dfa
                ? CriticalTrigger.NaturalTwelve | CriticalTrigger.DeathFromAbove : CriticalTrigger.NaturalTwelve;
            Assert.That(result.Checks, Is.EqualTo(checks));
            Assert.That(result.Rolls.Count, Is.EqualTo(1));
            Assert.That(result.Method, Is.EqualTo(AttackMethod.Standard));
            Assert.That(target.Readout.Armor, Is.EqualTo(hits ? 0 : 3));
            Assert.That(attacker.Readout.Armor, Is.EqualTo(System.Math.Max(0, 3 - turn.CombatResults[0].TargetDamage - result.SelfDamage)));
        }

        [TestCase(MovementMode.Ground, PhysicalAttackIntent.Charge, 8)]
        [TestCase(MovementMode.Jump, PhysicalAttackIntent.Dfa, 4)]
        public void SpecialApproachesUseNormalBudgetAndOfferEveryContact(MovementMode mode,
            PhysicalAttackIntent kind, int budget)
        {
            var from = new Hex(4, 4);
            var endpoint = new Hex(4, 6);
            var blocked = new Hex(5, 5);
            var tooFar = new Hex(3, 7);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(blocked)
                ? new Tile("rough", kind == PhysicalAttackIntent.Charge ? 3 : 0, 1) : new Tile("rough", 0));
            var roster = new UnitRoster(map);
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 4, 3, 1, "2", "2", "2", 0, 4, 4);
            var definition = new UnitDefinition("fixture", "Fixture", budget, profile, jumpMove: budget);
            roster.TryPlace(definition, Team.Allied, from, HexDirection.North, out var attacker);
            roster.TryPlace(definition, Team.Enemy, new Hex(4, 7), HexDirection.South, out var first);
            roster.TryPlace(definition, Team.Enemy, new Hex(5, 6), HexDirection.South, out var second);
            var dice = new Queue<int>(new[] { 6, 6, 1, 1 });
            var turn = new BattleTurn(roster, dice.Dequeue, sprintingEnabled: true);
            turn.RollInitiative();
            Assert.That(turn.Hold(first), Is.True);
            Assert.That(turn.Hold(second), Is.True);
            var sprint = roster.BeginMovement(attacker, MovementMode.Sprint);
            Assert.That(sprint.SetAttackIntent(PhysicalAttackIntent.Charge), Is.False);
            var plan = roster.BeginMovement(attacker, mode);
            Assert.That(plan.SetAttackIntent(kind), Is.True);
            var reachable = new List<Hex>();
            plan.CollectAttackDestinations(reachable);
            Assert.That(reachable.Contains(endpoint), Is.True);
            Assert.That(reachable.Contains(tooFar), Is.False, "An extra hex exceeds normal allowance.");
            Assert.That(reachable.Contains(blocked), Is.False, "Illegal climb or building landing.");
            Assert.That(reachable.Contains(first.Position), Is.False);
            Assert.That(plan.StageAttackApproach(tooFar), Is.False);
            Assert.That(plan.StageAttackApproach(endpoint), Is.True);
            Assert.That(plan.Remaining, Is.Zero);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Movement));
            Assert.That(plan.PreviewAttack(first, endpoint, out _), Is.True);
            Assert.That(plan.PreviewAttack(second, endpoint, out var choice), Is.True);
            Assert.That(plan.CompleteAttack(second), Is.True);
            Assert.That(attacker.Facing, Is.EqualTo(choice.Facing));
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
        }

        private static (UnitRoster roster, BattleTurn turn, UnitState blue, UnitState red) Setup(BattlefieldMap map, bool sprint, string jumpTag = null)
        {
            var roster = new UnitRoster(map);
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 4, 4, 2, "2", "2", "2", 0, 3, 3,
                sua: jumpTag == null ? null : new[] { new AbilityTag(jumpTag, "") });
            var definition = new UnitDefinition("fixture", "Fixture", 7, profile, jumpMove: 8);
            roster.TryPlace(definition, Team.Allied, Start, HexDirection.North, out var blue);
            roster.TryPlace(definition, Team.Enemy, new Hex(3, 6), HexDirection.South, out var red);
            var dice = new Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, dice.Dequeue, sprintingEnabled: sprint);
            turn.RollInitiative();
            return (roster, turn, blue, red);
        }
    }
}
