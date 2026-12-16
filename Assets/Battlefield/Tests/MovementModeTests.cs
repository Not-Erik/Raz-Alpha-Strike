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
