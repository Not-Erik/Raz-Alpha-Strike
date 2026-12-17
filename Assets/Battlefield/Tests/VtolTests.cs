using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class VtolTests
    {
        private static readonly Tile Clear = new("clear", 0);
        private static readonly Hex Start = new(4, 4);
        private static readonly Hex North = Start.Neighbor(HexDirection.North);
        private static readonly Hex Far = North.Neighbor(HexDirection.North);

        private static UnitDefinition Vtol(int move = 12, int armor = 4, params string[] codes)
        {
            var tags = System.Array.ConvertAll(codes, code => new AbilityTag(code, ""));
            return new UnitDefinition("v", "VTOL", move,
                new UnitProfile("v", UnitKind.CombatVehicle, true, 0, 4, 1, 3, "1", "1", "1", 0, armor, 4, tags, motive: GroundMotive.Vtol));
        }

        private static readonly UnitDefinition Mech = new("m", "Mech", 12,
            new UnitProfile("m", UnitKind.BattleMech, true, 0, 4, 2, 2, "1", "1", "1", 0, 4, 3, new[] { new AbilityTag("MEL", "") }));

        private static BattlefieldMap Map() => BattlefieldMap.Create(MapSize.Small, _ => Clear);

        [Test]
        public void TakeoffAndAltitudeSpendTheSameAllowanceAndCommitOnce()
        {
            var roster = new UnitRoster(Map());
            Assert.That(roster.TryPlace(Vtol(6), Team.Allied, Start, HexDirection.North, out var craft), Is.True);
            var plan = roster.BeginMovement(craft);
            Assert.That(plan.FlightAltitude, Is.EqualTo(1));
            Assert.That(plan.SetFlightAltitude(2), Is.True);
            Assert.That(plan.IsReachable(Far), Is.False);
            Assert.That(plan.LockWaypoint(North), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.LockedFlight, Is.EqualTo(new[]
                { new FlightStep(Start, null), new FlightStep(Start, 1), new FlightStep(Start, 2), new FlightStep(North, 2) }));
            Assert.That(craft.Altitude, Is.Null);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(craft.Altitude, Is.EqualTo(2));
            Assert.That(craft.UsedVtolMovement, Is.True);
            Assert.That(craft.Movement, Is.EqualTo(MovementMode.Ground));
            Assert.That(plan.Confirm(HexDirection.South), Is.False);
        }

        [TestCase("clear", 2, 0)]
        [TestCase("woods", 0, 0)]
        [TestCase("clear", 0, 2)]
        public void CannotFlyAtTheSameLevelAsTerrain(string terrain, int height, int building)
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? new Tile(terrain, height, building) : Clear);
            var roster = new UnitRoster(map);
            Assert.That(roster.TryPlace(Vtol(), Team.Allied, Start, HexDirection.North, out var craft, altitude: 2), Is.True);
            var plan = roster.BeginMovement(craft);
            if (terrain == "clear" && building == 0)
            {
                var route = new List<FlightStep>();
                Assert.That(plan.IsLandingDestination(North), Is.True);
                Assert.That(plan.Preview(North, new List<Hex>(), route), Is.True);
                Assert.That(route, Is.EqualTo(new[]
                    { new FlightStep(Start, 2), new FlightStep(Start, 3), new FlightStep(North, 3), new FlightStep(North, null) }));
                Assert.That(plan.FlightCost(North), Is.EqualTo(6));
            }
            else Assert.That(plan.IsReachable(North), Is.False);
            Assert.That(plan.SetFlightAltitude(3), Is.True);
            Assert.That(plan.IsReachable(North), Is.True);
            Assert.That(plan.FlightCost(North), Is.EqualTo(4));
            Assert.That(plan.LockWaypoint(Start), Is.True);
            Assert.That(plan.Undo(), Is.True);
            Assert.That(plan.FlightAltitude, Is.EqualTo(2));
            Assert.That(plan.LockedCost, Is.Zero);
        }

        [Test]
        public void HoldAltitudeEditsReplaceThePendingRouteAndLandAtTheLocalSurface()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 2));
            var roster = new UnitRoster(map);
            Assert.That(roster.TryPlace(Vtol(6), Team.Allied, Start, HexDirection.North, out var craft, altitude: 5), Is.True);
            var plan = roster.BeginMovement(craft, verticalOnly: true);
            Assert.That(plan.IsReachable(North), Is.False);
            Assert.That(plan.SetFlightAltitude(1), Is.False);
            Assert.That(plan.SetFlightAltitude(4), Is.True);
            Assert.That(plan.LockWaypoint(Start), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(2));
            Assert.That(plan.SetFlightAltitude(2), Is.True);
            Assert.That(plan.LockWaypoint(Start), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.FlightDestination.Value.Altitude, Is.Null);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(craft.Facing), Is.True);
            Assert.That(craft.Altitude, Is.Null);
            Assert.That(craft.UsedVtolMovement, Is.True);
        }

        [TestCase(null)]
        [TestCase(4)]
        public void HoldWithoutAltitudeChangeKeepsTheHexAndFlightStatus(int? altitude)
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 2));
            var roster = new UnitRoster(map);
            roster.TryPlace(Vtol(6), Team.Allied, Start, HexDirection.North, out var craft, altitude: altitude);
            var plan = roster.BeginMovement(craft, verticalOnly: true);
            Assert.That(plan.MatchesDestination(Start), Is.True);
            Assert.That(plan.IsReachable(North), Is.False);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(craft.Facing), Is.True);
            Assert.That(craft.Position, Is.EqualTo(Start));
            Assert.That(craft.Altitude, Is.EqualTo(altitude));
            Assert.That(craft.Movement, Is.EqualTo(MovementMode.Standstill));
            Assert.That(craft.UsedVtolMovement, Is.False);
        }

        [Test]
        public void HoldAboveWoodsOffersAFullPricedCrashLandingInsteadOfAnInvalidHoverLevel()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("woods", 0));
            var roster = new UnitRoster(map);
            roster.TryPlace(Vtol(6), Team.Allied, Start, HexDirection.North, out var craft, altitude: 3);
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue);
            turn.RollInitiative();
            var plan = roster.BeginMovement(craft, verticalOnly: true);
            Assert.That(plan.SetFlightAltitude(2), Is.False);
            Assert.That(plan.NextFlightLevel(-1), Is.Zero);
            Assert.That(plan.SetFlightAltitude(0), Is.True);
            Assert.That(plan.LockDestination(), Is.False);
            Assert.That(plan.LockWaypoint(Start), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.CrashLanding, Is.True);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(craft.Facing), Is.True);
            Assert.That(craft.Airborne, Is.False);
            Assert.That(craft.GroundMove, Is.Zero);
            Assert.That(craft.Readout.Armor, Is.EqualTo(3));
        }

        [Test]
        public void OverflightAllowsDifferentLevelsAndRejectsOccupiedEndpoints()
        {
            var roster = new UnitRoster(Map());
            roster.TryPlace(Mech, Team.Enemy, North, HexDirection.South, out _);
            roster.TryPlace(Vtol(4), Team.Allied, Start, HexDirection.North, out var craft, altitude: 1);
            var plan = roster.BeginMovement(craft);
            Assert.That(plan.IsReachable(North), Is.False);
            Assert.That(plan.Preview(Far, new List<Hex>()), Is.True);
            Assert.That(plan.FlightCost(Far), Is.EqualTo(4));
        }

        [Test]
        public void AFlightPathCanClimbOverAnObstacleAndDescendInOneActivation()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex =>
                hex.Equals(Start) || hex.Equals(Far) ? Clear :
                hex.Equals(North) ? new Tile("woods", 0) : new Tile("clear", 10));
            var roster = new UnitRoster(map);
            roster.TryPlace(Vtol(12), Team.Allied, Start, HexDirection.North, out var craft, altitude: 1);
            var plan = roster.BeginMovement(craft);
            Assert.That(plan.LockWaypoint(Far), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(12));
            Assert.That(plan.LockedFlight, Does.Contain(new FlightStep(North, 3)));
            Assert.That(plan.FlightDestination.Value.Altitude, Is.EqualTo(1));
        }

        [TestCase("water", false, true)]
        [TestCase("water", true, false)]
        [TestCase("woods", true, true)]
        [TestCase("clear", false, false)]
        public void LandingSpendsDescentAndOnlyAmpPreventsWaterCrash(string terrain, bool amp, bool crash)
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ?
                new Tile(terrain, terrain == "water" ? -2 : 0) : Clear);
            var roster = new UnitRoster(map);
            var definition = amp ? Vtol(8, 4, "AMP") : Vtol(8);
            roster.TryPlace(definition, Team.Allied, Start, HexDirection.North, out var craft, altitude: 3);
            roster.TryPlace(Mech, Team.Enemy, Far, HexDirection.South, out _);
            var dice = new Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, dice.Dequeue);
            var crashes = new List<UnitState>();
            turn.VtolCrashed += crashes.Add;
            turn.RollInitiative();
            var plan = roster.BeginMovement(craft);
            Assert.That(plan.SetFlightAltitude(0), Is.True);
            Assert.That(plan.IsReachable(North), Is.EqualTo(!crash));
            Assert.That(plan.CanPreviewFlight(North), Is.True);
            Assert.That(plan.LockWaypoint(North), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(8));
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(craft.Altitude, Is.Null);
            Assert.That(craft.GroundMove, Is.EqualTo(crash ? 0 : 8));
            Assert.That(craft.Readout.Armor, Is.EqualTo(crash ? 3 : 4));
            Assert.That(crashes.Count, Is.EqualTo(crash ? 1 : 0));
        }

        [Test]
        public void AirborneRangeUsesHexesAndBothDirectionsTraceFromTheCommittedHeight()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? new Tile("clear", 1) : Clear);
            var roster = new UnitRoster(map);
            roster.TryPlace(Mech, Team.Allied, Start, HexDirection.North, out var mech);
            roster.TryPlace(Vtol(), Team.Enemy, Far, HexDirection.South, out var craft, altitude: 9);
            var down = CombatGeometry.Preview(map, craft, mech);
            var up = CombatGeometry.Preview(map, mech, craft);
            Assert.That(down.Legal && up.Legal, Is.True);
            Assert.That(down.Cover, Is.Zero, "A high attacker negates hill cover.");
            Assert.That(up.Distance, Is.EqualTo(2));
            Assert.That(up.Range, Is.EqualTo(WeaponRange.Short));
            Assert.That(up.AirborneTarget, Is.True);
            Assert.That(up.Target, Is.EqualTo(4), "Three TMM plus one for an airborne VTOL.");
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void MotiveStopCrashesAtEndAndArsCanPreventIt(bool armored, bool crash)
        {
            var roster = new UnitRoster(Map());
            roster.TryPlace(Mech, Team.Allied, Start, HexDirection.North, out var mech);
            roster.TryPlace(armored ? Vtol(12, 1, "ARS") : Vtol(12, 1), Team.Enemy, North, HexDirection.South, out var craft, altitude: 2);
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            var critical = new Queue<int>(new[] { 5, 5, 1, 3 });
            var turn = new BattleTurn(roster, initiative.Dequeue, combatDie: () => 5, criticalDie: critical.Dequeue);
            turn.RollInitiative();
            turn.Hold(mech);
            turn.Hold(craft);
            Assert.That(turn.DeclareAttack(mech, craft), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(craft.Airborne, Is.True);
            Assert.That(turn.IsCombatAttacker(craft), Is.True, "Combat remains simultaneous.");
            turn.FinishCombatSide(Team.Enemy);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(craft.Airborne, Is.EqualTo(!crash));
            Assert.That(craft.GroundMove, Is.EqualTo(crash ? 0 : 6));
            Assert.That(craft.Readout.Structure, Is.EqualTo(crash ? 3 : 4));
            Assert.That(craft.Readout.Received(CriticalKind.FireControl), Is.EqualTo(crash ? 1 : 0));
        }

        [Test]
        public void LethalLandingCrashRemovesTheUnitBeforeCombat()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? new Tile("water", -1) : Clear);
            var roster = new UnitRoster(map);
            var definition = Vtol(6, 0);
            var snapshot = new UnitReadout(definition.Profile, 0, 1);
            roster.TryPlace(definition, Team.Allied, Start, HexDirection.North, out var craft, snapshot, altitude: 2);
            roster.TryPlace(Mech, Team.Enemy, Far, HexDirection.South, out var mech);
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue);
            turn.RollInitiative();
            var plan = roster.BeginMovement(craft);
            Assert.That(plan.SetFlightAltitude(null), Is.True);
            Assert.That(plan.LockWaypoint(North), Is.True);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(craft.IsDestroyed, Is.True);
            Assert.That(roster.TryGet(North, out _), Is.False);
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.EnemyVictory));
            Assert.That(turn.CanMove(mech), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VtolMeleeRequiresLandedStartAndNoFlightThisTurn(bool usedFlight)
        {
            var roster = new UnitRoster(Map());
            roster.TryPlace(Vtol(12, 4, "MEL"), Team.Allied, Start, HexDirection.North, out var craft,
                altitude: usedFlight ? 1 : null);
            roster.TryPlace(Mech, Team.Enemy, North, HexDirection.South, out var target);
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiative.Dequeue, sprintingEnabled: true);
            turn.RollInitiative();
            if (usedFlight)
            {
                var plan = roster.BeginMovement(craft);
                Assert.That(plan.SetAttackIntent(PhysicalAttackIntent.Charge), Is.False);
                Assert.That(plan.SetFlightAltitude(null), Is.True);
                Assert.That(plan.LockWaypoint(Start), Is.True);
                Assert.That(plan.LockDestination(), Is.True);
                Assert.That(plan.Confirm(HexDirection.North), Is.True);
            }
            else Assert.That(turn.Hold(craft), Is.True);
            turn.Hold(target);
            Assert.That(turn.PreviewMelee(craft, target, out _), Is.EqualTo(!usedFlight));
            Assert.That(turn.PreviewAttack(craft, target).Legal, Is.True);
        }
    }
}
