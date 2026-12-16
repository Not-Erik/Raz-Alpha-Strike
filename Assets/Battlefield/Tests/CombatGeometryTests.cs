using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CombatGeometryTests
    {
        [TestCase(0, WeaponRange.Short)]
        [TestCase(3, WeaponRange.Short)]
        [TestCase(4, WeaponRange.Medium)]
        [TestCase(12, WeaponRange.Medium)]
        [TestCase(13, WeaponRange.Long)]
        [TestCase(21, WeaponRange.Long)]
        [TestCase(22, WeaponRange.Outside)]
        public void HexRangeBoundaries(int distance, WeaponRange range) =>
            Assert.That(CombatGeometry.RangeOf(distance), Is.EqualTo(range));

        [Test]
        public void ExactDiceAndArcBoundaries()
        {
            Assert.That(CombatGeometry.SuccessfulRolls(2), Is.EqualTo(36));
            Assert.That(CombatGeometry.SuccessfulRolls(7), Is.EqualTo(21));
            Assert.That(CombatGeometry.SuccessfulRolls(12), Is.EqualTo(1));
            Assert.That(CombatGeometry.SuccessfulRolls(13), Is.Zero);
            var origin = new Hex(5, 5);
            Assert.That(CombatGeometry.InArc(origin, HexDirection.North, new Hex(7, 4)), Is.True);
            Assert.That(CombatGeometry.InArc(origin, HexDirection.North, new Hex(6, 4)), Is.True);
            Assert.That(CombatGeometry.InArc(origin, HexDirection.North, new Hex(5, 4)), Is.False);
            Assert.That(CombatGeometry.InArc(origin, HexDirection.South, new Hex(5, 4)), Is.True);
            Assert.That(CombatGeometry.RangeOf(10, true), Is.EqualTo(WeaponRange.Long));
            Assert.That(CombatGeometry.RangeOf(11, true), Is.EqualTo(WeaponRange.Outside));
        }

        [Test]
        public void WoodedSightUsesHeightCountAndErrataDistance()
        {
            var a = new Hex(2, 5);
            var b = new Hex(2, 9);
            var map = BattlefieldMap.Create(MapSize.Small, h =>
                h.Q == 2 && h.R == 6 ? new Tile("woods", 0) : new Tile("clear", 0));
            Assert.That(CombatGeometry.Trace(map, a, b).Woods, Is.False, "Adjacent woods are excluded from the modifier.");
            Assert.That(CombatGeometry.Trace(map, b, a).Woods, Is.True);
            map = BattlefieldMap.Create(MapSize.Small, h =>
                h.Q == 2 && h.R >= 6 && h.R <= 8 ? new Tile("woods", 0) : new Tile("clear", 0));
            Assert.That(CombatGeometry.Trace(map, a, b).BlockedBy, Does.Contain("woods"));
            Assert.That(CombatGeometry.Trace(map, b, a).BlockedBy, Does.Contain("woods"));
            map = BattlefieldMap.Create(MapSize.Small, h =>
                h.Q == 2 && h.R >= 6 && h.R <= 8 ? new Tile("woods", 0) : new Tile("clear", 1));
            Assert.That(CombatGeometry.Trace(map, a, b).BlockedBy, Is.Null);
        }

        [Test]
        public void BuildingsHillsCoverAndDefenderBorderChoice()
        {
            var a = new Hex(4, 4);
            var b = new Hex(6, 3);
            var border = new Hex(5, 3);
            var map = BattlefieldMap.Create(MapSize.Small, h => new Tile("clear", 0, h.Equals(border) ? 2 : 0));
            Assert.That(CombatGeometry.Trace(map, a, b).BlockedBy, Does.Contain("building"));
            Assert.That(CombatGeometry.Trace(map, b, a).BlockedBy, Does.Contain("building"));
            map = BattlefieldMap.Create(MapSize.Small, h =>
                new Tile("clear", h.Equals(border) ? 1 : 0));
            Assert.That(CombatGeometry.Trace(map, a, b).Cover, Is.True);
            map = BattlefieldMap.Create(MapSize.Small, h =>
                new Tile("clear", h.Equals(border) ? 2 : 0));
            Assert.That(CombatGeometry.Trace(map, a, b).BlockedBy, Does.Contain("elevation"));
            map = BattlefieldMap.Create(MapSize.Small, h =>
                new Tile("clear", h.Equals(border) || h.Equals(a) ? 1 : 0));
            Assert.That(CombatGeometry.Trace(map, a, b).Cover, Is.False);
        }

        [Test]
        public void DefenderCanChooseDifferentSidesAtSuccessiveBorders()
        {
            var a = new Hex(2, 6);
            var b = new Hex(10, 2);
            var map = BattlefieldMap.Create(MapSize.Small, h => h.Equals(new Hex(3, 6)) ||
                h.Equals(new Hex(5, 4)) || h.Equals(new Hex(7, 4)) ? new Tile("woods", 0) : new Tile("clear", 0));
            Assert.That(CombatGeometry.Trace(map, a, b).BlockedBy, Does.Contain("Three"));
            Assert.That(CombatGeometry.Trace(map, b, a).BlockedBy, Does.Contain("Three"));
        }

        [Test]
        public void DepthOneProvidesCoverAndDepthTwoBlocksSurfaceFire()
        {
            var a = new Hex(2, 5);
            var b = new Hex(2, 6);
            var shallow = BattlefieldMap.Create(MapSize.Small, h => h.Equals(b) ? new Tile("water", -1) : new Tile("clear", 0));
            Assert.That(CombatGeometry.Trace(shallow, a, b).Cover, Is.True);
            var deep = BattlefieldMap.Create(MapSize.Small, h => h.Equals(b) ? new Tile("water", -2) : new Tile("clear", 0));
            Assert.That(CombatGeometry.Trace(deep, a, b).BlockedBy, Does.Contain("Water"));
            Assert.That(CombatGeometry.Trace(deep, b, a).BlockedBy, Does.Contain("Water"));
        }

        [Test]
        public void CommittedGroundMovementAndStandstillFeedSator()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var a = Place(roster, Team.Allied, new Hex(2, 4), HexDirection.North);
            var b = Place(roster, Team.Enemy, new Hex(2, 8), HexDirection.South);
            var dice = new System.Collections.Generic.Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, dice.Dequeue);
            Assert.That(turn.PreviewAttack(a, b).Legal, Is.False);
            turn.RollInitiative();
            turn.Hold(a);
            var plan = roster.BeginMovement(b);
            Assert.That(plan.LockWaypoint(new Hex(2, 9)), Is.True);
            plan.LockDestination();
            Assert.That(plan.Confirm(HexDirection.South), Is.True);
            var shot = turn.PreviewAttack(a, b);
            Assert.That(shot.Attacker, Is.EqualTo(-1));
            Assert.That(shot.Target, Is.EqualTo(2));
            Assert.That(shot.Range, Is.EqualTo(WeaponRange.Medium));
            Assert.That(shot.Number, Is.EqualTo(7));
            Assert.That(shot.Hits, Is.EqualTo(21));
            Assert.That(turn.PreviewAttack(b, a).Legal, Is.False);
        }

        [Test]
        public void MinimumMovementDoesNotEarnTargetTmmOrStandstillBonus()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var a = Place(roster, Team.Allied, new Hex(2, 4), HexDirection.North, mv: 1);
            var b = Place(roster, Team.Enemy, new Hex(2, 8), HexDirection.South);
            var dice = new System.Collections.Generic.Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, dice.Dequeue);
            turn.RollInitiative();
            var plan = roster.BeginMovement(a);
            Assert.That(plan.LockWaypoint(new Hex(2, 5)), Is.True);
            plan.LockDestination();
            plan.Confirm(HexDirection.North);
            turn.Hold(b);
            Assert.That(a.Movement, Is.EqualTo(MovementMode.Minimum));
            Assert.That(turn.PreviewAttack(a, b).Attacker, Is.Zero);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PreviewAttack(b, a).Target, Is.Zero);
        }

        [Test]
        public void AdjacentHexWeaponAttackIsLegalButImpossibleShotHasZeroChance()
        {
            var map = BattlefieldMap.Create(MapSize.Standard, h =>
                new Tile(h.Equals(new Hex(12, 5)) ? "woods" : "clear", 0, h.Equals(new Hex(5, 5)) ? 1 : 0));
            var roster = new UnitRoster(map);
            var a = Place(roster, Team.Allied, new Hex(2, 5), HexDirection.North);
            var adjacent = Place(roster, Team.Enemy, new Hex(2, 6), HexDirection.South);
            Assert.That(CombatGeometry.Preview(map, a, adjacent).Legal, Is.True);
            Assert.That(CombatGeometry.Preview(map, adjacent, a).Legal, Is.True);
            Assert.That(CombatGeometry.Preview(map, a, a).Legal, Is.False);

            var longAttacker = Place(roster, Team.Allied, new Hex(2, 4), HexDirection.NorthEast, 7, "1");
            var far = Place(roster, Team.Enemy, new Hex(19, 4), HexDirection.SouthWest);
            var impossible = CombatGeometry.Preview(map, longAttacker, far);
            Assert.That(impossible.Reason, Does.Contain("exceeds 12"));
            Assert.That(impossible.Hits, Is.Zero);
            var building = CombatGeometry.PreviewBuilding(map, longAttacker, new Hex(5, 5));
            Assert.That(building.Legal, Is.True);
            Assert.That(building.Target, Is.EqualTo(-4));
        }

        private static UnitState Place(UnitRoster roster, Team side, Hex hex, HexDirection facing, int skill = 4, string damage = "1", int mv = 12)
        {
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, skill, 4, 2, damage, damage, damage, 0, 1, 1);
            Assert.That(roster.TryPlace(new UnitDefinition("fixture", "Fixture", mv, profile), side, hex, facing, out var unit), Is.True);
            return unit;
        }
    }
}
