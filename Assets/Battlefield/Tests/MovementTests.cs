using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementTests
    {
        [TestCase("clear", 0, 2)]
        [TestCase("rough", 0, 4)]
        [TestCase("woods", 2, 8)]
        [TestCase("clear", -2, 6)]
        [TestCase("water", -1, 6)]
        [TestCase("water", -2, 12)]
        public void UsesTableCosts(string terrain, int elevation, int expected)
        {
            Assert.That(GroundMovement.TryCost(new Tile("clear", 0), new Tile(terrain, elevation), out int cost), Is.True);
            Assert.That(cost, Is.EqualTo(expected));
        }

        [Test]
        public void CheapestPathRoutesAroundExpensiveTerrainDeterministically()
        {
            var origin = Hex.FromOffset(3, 3);
            var expensive = origin.Neighbor(HexDirection.North);
            var goal = expensive.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(expensive) ? new Tile("rough", 2) : new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var plan = roster.BeginMovement(Place(roster, origin, 6));
            var route = new List<Hex>();
            var repeated = new List<Hex>();
            Assert.That(plan.Preview(goal, route), Is.True);
            Assert.That(route, Has.No.Member(expensive));
            Assert.That(route.Count, Is.EqualTo(4));
            Assert.That(plan.Preview(goal, repeated), Is.True);
            Assert.That(repeated, Is.EqualTo(route));
            Assert.That(plan.LockWaypoint(goal), Is.True);
            Assert.That(plan.Remaining, Is.Zero);
        }

        [Test]
        public void FriendlyUnitsPermitTransitButNoOccupiedHexIsADestination()
        {
            var roster = new UnitRoster(ClearMap());
            var start = new Hex(0, 0);
            var friendly = start.Neighbor(HexDirection.North);
            var enemy = start.Neighbor(HexDirection.NorthEast);
            var goal = friendly.Neighbor(HexDirection.North);
            var unit = Place(roster, start, 4);
            Place(roster, friendly, 4);
            var opposition = Place(roster, enemy, 4, Team.Enemy);
            var plan = roster.BeginMovement(unit);
            var path = new List<Hex>();
            Assert.That(roster.BeginMovement(opposition), Is.Null);
            Assert.That(plan.IsReachable(friendly), Is.False);
            Assert.That(plan.IsReachable(enemy), Is.False);
            Assert.That(plan.Preview(goal, path), Is.True);
            Assert.That(path, Is.EqualTo(new[] { start, friendly, goal }));
        }

        [Test]
        public void MinimumMoveUsesWholeActivationAndNeverCrossesAProhibitedSlope()
        {
            var start = new Hex(2, 2);
            var rough = start.Neighbor(HexDirection.North);
            var cliff = start.Neighbor(HexDirection.NorthEast);
            var map = BattlefieldMap.Create(MapSize.Small, h => h.Equals(cliff) ?
                new Tile("clear", 3) : h.Equals(rough) ? new Tile("rough", 1) : new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var plan = roster.BeginMovement(Place(roster, start, 1));
            Assert.That(plan.LockWaypoint(cliff), Is.False);
            Assert.That(plan.LockWaypoint(rough), Is.True);
            Assert.That(plan.Remaining, Is.Zero);
            Assert.That(plan.LockWaypoint(start), Is.False);
            Assert.That(plan.Undo(), Is.True);
            Assert.That(plan.Remaining, Is.EqualTo(1));
            Assert.That(plan.IsReachable(cliff), Is.False);
        }

        [Test]
        public void BacktrackingCostsAgainAndUndoRestoresEachWaypoint()
        {
            var roster = new UnitRoster(ClearMap());
            var start = new Hex(2, 2);
            var waypoint = start.Neighbor(HexDirection.North);
            var unit = Place(roster, start, 6);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.LockWaypoint(waypoint), Is.True);
            Assert.That(plan.LockWaypoint(start), Is.True);
            Assert.That(plan.LockedPath, Is.EqualTo(new[] { start, waypoint, start }));
            Assert.That(plan.Remaining, Is.EqualTo(2));
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Undo(), Is.True);
            Assert.That(plan.ChoosingFacing, Is.False);
            Assert.That(plan.Destination, Is.EqualTo(start));
            Assert.That(plan.Undo(), Is.True);
            Assert.That(plan.Destination, Is.EqualTo(waypoint));
            Assert.That(plan.Remaining, Is.EqualTo(4));
            plan.Cancel();
            Assert.That(plan.Confirm(HexDirection.South), Is.False);
            Assert.That(unit.Position, Is.EqualTo(start));
            Assert.That(unit.HasActed, Is.False);
        }

        [Test]
        public void ConfirmTransfersOccupancyAndConsumesActivation()
        {
            var roster = new UnitRoster(ClearMap());
            var start = new Hex(2, 2);
            var target = start.Neighbor(HexDirection.North);
            var unit = Place(roster, start, 6);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.LockWaypoint(target), Is.True);
            Assert.That(roster.TryGet(start, out _), Is.True);
            Assert.That(roster.TryGet(target, out _), Is.False);
            Assert.That(plan.Confirm(HexDirection.South), Is.False);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm((HexDirection)6), Is.False);
            Assert.That(plan.Confirm(HexDirection.South), Is.True);
            Assert.That(roster.TryGet(start, out _), Is.False);
            Assert.That(roster.TryGet(target, out var moved), Is.True);
            Assert.That(moved, Is.SameAs(unit));
            Assert.That(moved.Facing, Is.EqualTo(HexDirection.South));
            Assert.That(roster.BeginMovement(unit), Is.Null);
        }

        [Test]
        public void MobileStandstillMayFaceAndSnapRetainsFacingInDeadZone()
        {
            var roster = new UnitRoster(ClearMap());
            var start = new Hex(2, 2);
            var unit = Place(roster, start, 1);
            var plan = roster.BeginMovement(unit);
            Assert.That(roster.BeginMovement(Place(roster, new Hex(1, 1), 0)), Is.Null);
            Assert.That(plan.LockDestination(), Is.False, "Roster change invalidates a stale plan.");
            plan = roster.BeginMovement(unit);
            Assert.That(plan.LockDestination(), Is.True);
            foreach (HexDirection direction in System.Enum.GetValues(typeof(HexDirection)))
            {
                var (x, z) = start.Neighbor(direction).ToPlane();
                var (sx, sz) = start.ToPlane();
                Assert.That(GroundMovement.SnapFacing(x - sx, z - sz, HexDirection.North, 0.22), Is.EqualTo(direction));
            }
            Assert.That(GroundMovement.SnapFacing(.1, 0, HexDirection.South, .22), Is.EqualTo(HexDirection.South));
            Assert.That(plan.Confirm(HexDirection.NorthWest), Is.True);
            Assert.That(unit.Position, Is.EqualTo(start));
            Assert.That(unit.Facing, Is.EqualTo(HexDirection.NorthWest));
        }

        [TestCase(8, 2, 0, 0)]
        [TestCase(12, 7, 4, 3)]
        public void StartingFixtureReachabilityReflectsTheAllowance(int allowance, int woods, int water, int raised)
        {
            var map = BattlefieldMap.CreateFixture(MapSize.Small);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Hex.FromOffset(6, 7), allowance);
            Place(roster, Hex.FromOffset(10, 9), allowance, Team.Enemy);
            var plan = roster.BeginMovement(unit);
            var counts = new Dictionary<string, int> { { "woods", 0 }, { "water", 0 }, { "raised", 0 } };
            for (int row = 0; row < map.Height; row++)
            for (int col = 0; col < map.Width; col++)
            {
                var hex = Hex.FromOffset(col, row);
                if (!plan.IsReachable(hex)) continue;
                var tile = map[hex];
                if (counts.ContainsKey(tile.TerrainId)) counts[tile.TerrainId]++;
                if (tile.Elevation > 0) counts["raised"]++;
            }
            Assert.That(counts["woods"], Is.EqualTo(woods));
            Assert.That(counts["water"], Is.EqualTo(water));
            Assert.That(counts["raised"], Is.EqualTo(raised));
        }

        [Test]
        public void SuccessiveLevelTwoClimbsAndDescentsUseTheFullAllowance()
        {
            var start = Hex.FromOffset(3, 3);
            var middle = start.Neighbor(HexDirection.North);
            var end = middle.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(start) ? new Tile("clear", 0) :
                hex.Equals(middle) ? new Tile("clear", 2) : hex.Equals(end) ? new Tile("clear", 4) : new Tile("unmapped", 0));
            foreach (bool ascending in new[] { true, false })
            {
                var roster = new UnitRoster(map);
                var unit = Place(roster, ascending ? start : end, 12);
                var plan = roster.BeginMovement(unit);
                Assert.That(plan.LockWaypoint(middle), Is.True);
                Assert.That(plan.Remaining, Is.EqualTo(6));
                Assert.That(plan.LockWaypoint(ascending ? end : start), Is.True);
                Assert.That(plan.Remaining, Is.Zero);
                Assert.That(plan.ArrivalFacing(), Is.EqualTo(ascending ? HexDirection.North : HexDirection.South));
            }
        }

        [Test]
        public void WoodsRoughAndWaterEdgesStackTerrainAndElevationCosts()
        {
            var woods = new Tile("woods", 0);
            var rough = new Tile("rough", 2);
            var shore = new Tile("clear", 0);
            var water = new Tile("water", -1);
            Assert.That(GroundMovement.TryCost(woods, rough, out int ascend), Is.True);
            Assert.That(ascend, Is.EqualTo(8));
            Assert.That(GroundMovement.TryCost(rough, woods, out int descend), Is.True);
            Assert.That(descend, Is.EqualTo(8));
            Assert.That(GroundMovement.TryCost(rough, water, out _), Is.False);
            Assert.That(GroundMovement.TryCost(shore, water, out int enter), Is.True);
            Assert.That(GroundMovement.TryCost(water, shore, out int exit), Is.True);
            Assert.That(enter, Is.EqualTo(6));
            Assert.That(exit, Is.EqualTo(4));
        }

        [Test]
        public void ArrivalFacingUsesPreviewThenLockedSegmentIncludingReturnToOrigin()
        {
            var roster = new UnitRoster(ClearMap());
            var start = new Hex(2, 2);
            var unit = Place(roster, start, 12);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.ArrivalFacing(), Is.EqualTo(unit.Facing));
            var waypoint = start.Neighbor(HexDirection.South);
            var preview = new List<Hex>();
            Assert.That(plan.Preview(waypoint, preview), Is.True);
            Assert.That(plan.ArrivalFacing(preview), Is.EqualTo(HexDirection.South));
            Assert.That(plan.LockWaypoint(waypoint), Is.True);
            Assert.That(plan.Preview(start, preview), Is.True);
            Assert.That(plan.ArrivalFacing(preview), Is.EqualTo(HexDirection.North));
            Assert.That(plan.LockWaypoint(start), Is.True);
            Assert.That(plan.ArrivalFacing(), Is.EqualTo(HexDirection.North));
            Assert.That(plan.Remaining, Is.EqualTo(8));
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.South), Is.True);
            Assert.That(unit.Position, Is.EqualTo(start));
            Assert.That(unit.Facing, Is.EqualTo(HexDirection.South));
        }

        private static BattlefieldMap ClearMap() => BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));

        private static UnitState Place(UnitRoster roster, Hex hex, int allowance, Team team = Team.Allied)
        {
            Assert.That(roster.TryPlace(new UnitDefinition("fixture", "Fixture", allowance),
                team, hex, HexDirection.North, out var unit), Is.True);
            return unit;
        }
    }
}
