using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class TransportTests
    {
        private static readonly Hex Bay = new(5, 5);
        private static readonly Hex Door = Bay.Neighbor(HexDirection.North);
        private static readonly Hex Approach = Door.Neighbor(HexDirection.North);
        private static readonly Hex Exit = Bay.Neighbor(HexDirection.South);

        [Test]
        public void BoardingReservesTwoInchesAndConsumesThePassengerActivation()
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, Vehicle("IT2", "CT4D1"), Bay);
            var passenger = Place(roster, Infantry(4, "CAR2"), Approach);
            var excess = Place(roster, Infantry(6, "CAR1"), Exit);
            turn.RollInitiative();

            var plan = roster.BeginMovement(passenger);
            Assert.That(turn.CanEmbark(plan, carrier, TransportBay.Infantry), Is.False);
            Assert.That(plan.LockWaypoint(Door), Is.True);
            Assert.That(plan.Remaining, Is.EqualTo(2));
            Assert.That(turn.Embark(plan, carrier, TransportBay.Infantry), Is.True);
            Assert.That(turn.Embark(plan, carrier, TransportBay.Infantry), Is.False);
            Assert.That(turn.CanMove(passenger), Is.False);
            Assert.That(roster.TryGet(Approach, out _), Is.False);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(2));
            Assert.That(turn.CanEmbark(roster.BeginMovement(excess), carrier, TransportBay.Infantry), Is.False);
            Assert.That(roster.BeginMovement(carrier, MovementMode.Sprint), Is.Null);
            Assert.That(turn.Hold(carrier), Is.True);
            Assert.That(turn.DismountCarrier, Is.Null);
        }

        [Test]
        public void ElevatedVtolBoardsFromHexContactUsingNormalMovementAndSurfaceAltitude()
        {
            var (roster, turn) = Battle(hex => new Tile("clear", hex.Equals(Approach) ? 0 : 2));
            var definition = Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 4, 4, new[] { "IT3" });
            Assert.That(roster.TryPlace(definition, Team.Allied, Bay, HexDirection.North, out var carrier, altitude: 2), Is.True);
            Assert.That(carrier.Airborne, Is.False);
            var trooper = Place(roster, Infantry(6, "CAR3"), Door);
            var lookout = Place(roster, Infantry(1, "CAR1"), Exit);
            turn.RollInitiative();
            var sprint = roster.BeginMovement(lookout, MovementMode.Sprint);
            Assert.That(sprint.Remaining, Is.EqualTo(2));
            Assert.That(turn.CanEmbark(sprint, carrier, TransportBay.Infantry), Is.False);
            Assert.That(turn.Embark(roster.BeginMovement(trooper), carrier, TransportBay.Infantry), Is.True);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(3));
            var flight = roster.BeginMovement(carrier, verticalOnly: true);
            Assert.That(flight.SetFlightAltitude(3), Is.True);
            Assert.That(flight.LockWaypoint(Bay), Is.True);
            Assert.That(flight.LockedCost, Is.EqualTo(2));
            Assert.That(flight.LockDestination(), Is.True);
            Assert.That(flight.Confirm(carrier.Facing), Is.True);
            Assert.That(carrier.Altitude, Is.EqualTo(3));
            Assert.That(turn.DismountCarrier, Is.Null);
        }

        [Test]
        public void BayCapacityChecksCargoConversionMechDoorsAndEligibility()
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, 10, 0, 4, 4,
                new[] { "IT1", "CT4D1", "MT3D1" }, converted: 4), Bay);
            var mechs = new UnitState[3];
            for (int i = 0; i < mechs.Length; i++)
                mechs[i] = Place(roster, Mech(), Bay.Neighbor((HexDirection)i));
            var infantry = Place(roster, Infantry(8, "CAR4"), Exit);
            turn.RollInitiative();

            Assert.That(carrier.Definition.Transport.Infantry, Is.EqualTo(3));
            Assert.That(carrier.Definition.Transport.CargoTons, Is.Zero);
            Assert.That(turn.CanEmbark(roster.BeginMovement(infantry), carrier, TransportBay.Infantry), Is.False);
            Assert.That(turn.CanEmbark(roster.BeginMovement(infantry), carrier, TransportBay.Mech), Is.False);
            Assert.That(turn.Embark(roster.BeginMovement(mechs[0]), carrier, TransportBay.Mech), Is.True);
            Assert.That(turn.Embark(roster.BeginMovement(mechs[1]), carrier, TransportBay.Mech), Is.True);
            Assert.That(turn.CanEmbark(roster.BeginMovement(mechs[2]), carrier, TransportBay.Mech), Is.False);
            Assert.That(carrier.UsedMechCapacity, Is.EqualTo(2));
            Assert.That(() => Profile(UnitKind.BattleMech, GroundMotive.Mech, 8, 0, 4, 4,
                new[] { "CT2" }, converted: 2), Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [TestCase(false, "MEC", false, 10)]
        [TestCase(true, "MEC", true, 10)]
        [TestCase(false, "XMEC", true, 8)]
        [TestCase(true, "XMEC", true, 10)]
        public void ExternalMountCompatibilityAndMovePenalty(bool omni, string ability, bool boards, int move)
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, omni ? Vehicle("OMNI") : Vehicle(), Bay);
            var armor = Place(roster, Armor(ability), Door);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(armor, MovementMode.Jump), carrier, TransportBay.External), Is.EqualTo(boards));
            Assert.That(carrier.GroundMove, Is.EqualTo(move));
            Assert.That(armor.Carrier == carrier, Is.EqualTo(boards));
        }

        [Test]
        public void ExternallyMountedArmorPreventsVtolTakeoff()
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 4, 4,
                Array.Empty<string>()), Bay);
            var passenger = Place(roster, Armor("XMEC"), Door);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(passenger, MovementMode.Jump), carrier, TransportBay.External), Is.True);
            Assert.That(roster.BeginMovement(carrier, verticalOnly: true), Is.Null);
            Assert.That(turn.Hold(carrier), Is.True);
            Assert.That(carrier.Airborne, Is.False);
        }

        [Test]
        public void GroundUnloadRequiresLegalContactAndRetainsCarrierActivationForHalfMove()
        {
            var (roster, turn) = Battle(hex => hex.Equals(Exit) ? new Tile("clear", 2) : new Tile("clear", 0));
            var carrier = Place(roster, Vehicle("IT3"), Bay);
            var passenger = Place(roster, Infantry(9, "CAR3"), Door);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(passenger), carrier, TransportBay.Infantry), Is.True);
            Assert.That(turn.Hold(carrier), Is.True);
            NextTurn(turn);
            Assert.That(turn.Hold(carrier), Is.True);
            Assert.That(turn.DismountCarrier, Is.SameAs(carrier));
            Assert.That(turn.CanDisembark(passenger, Exit), Is.False);
            Assert.That(turn.CanDisembark(passenger, Approach), Is.False);
            Assert.That(turn.Disembark(passenger, Door), Is.True);
            Assert.That(roster.BeginMovement(passenger, MovementMode.Sprint), Is.Null);
            Assert.That(roster.BeginMovement(passenger, MovementMode.Jump), Is.Null);
            var walk = roster.BeginMovement(passenger);
            Assert.That(walk.Remaining, Is.EqualTo(4));
            Assert.That(walk.LockDestination(), Is.False);
            Assert.That(walk.LockWaypoint(Approach), Is.True);
            Assert.That(walk.LockDestination(), Is.True);
            Assert.That(walk.Confirm(HexDirection.North), Is.True);
            Assert.That(turn.CanMove(passenger), Is.False);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AirborneDismountRequiresEligiblePassengerAndRetainsDropModifier(bool eligible)
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 4, 4,
                new[] { "IT4" }), Bay);
            var passenger = Place(roster, Infantry(8, eligible ? "PAR" : "CAR3", "CAR4"), Door);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(passenger), carrier, TransportBay.Infantry), Is.True);
            Assert.That(turn.Hold(carrier), Is.True);
            NextTurn(turn);
            var flight = roster.BeginMovement(carrier, verticalOnly: true);
            Assert.That(flight.SetFlightAltitude(1), Is.True);
            Assert.That(flight.LockWaypoint(Bay), Is.True);
            Assert.That(flight.LockDestination(), Is.True);
            Assert.That(flight.Confirm(HexDirection.North), Is.True);
            Assert.That(turn.CanDisembark(passenger, Door), Is.EqualTo(eligible));
            if (!eligible) return;
            Assert.That(turn.Disembark(passenger, Door), Is.True);
            Assert.That(passenger.DroppedThisTurn, Is.True);
            Assert.That(turn.FollowingDismount, Is.Null);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
        }

        [Test]
        public void VtolLiftUsesExactCapacityAndDropsOnlyJumpCapablePassengersBeforeLanding()
        {
            var (roster, turn) = Battle();
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 4, 4,
                new[] { "IT7" }), Bay);
            var infantry = Place(roster, Infantry(6, "CAR3"), Door);
            var armor = Place(roster, Armor("XMEC"), Exit);
            var extra = Place(roster, Infantry(6, "CAR1"), Bay.Neighbor(HexDirection.SouthEast));
            turn.RollInitiative();

            Assert.That(turn.Embark(roster.BeginMovement(infantry), carrier, TransportBay.Infantry), Is.True);
            Assert.That(turn.Embark(roster.BeginMovement(armor, MovementMode.Jump), carrier, TransportBay.Infantry), Is.True);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(7));
            Assert.That(turn.CanEmbark(roster.BeginMovement(extra), carrier, TransportBay.Infantry), Is.False);
            var flight = roster.BeginMovement(carrier);
            Assert.That(flight.LockWaypoint(Door), Is.True);
            Assert.That(flight.LockedCost, Is.EqualTo(4));
            Assert.That(flight.LockDestination(), Is.True);
            Assert.That(flight.Confirm(carrier.Facing), Is.True);
            Assert.That(carrier.Altitude, Is.EqualTo(1));
            Assert.That(turn.DismountCarrier, Is.Null);
            Assert.That(turn.Hold(extra), Is.True);
            NextTurn(turn);

            Assert.That(turn.CanEmbark(roster.BeginMovement(extra), carrier, TransportBay.Infantry), Is.False);
            Assert.That(turn.Hold(carrier), Is.True);
            Assert.That(turn.CanDisembark(infantry, Bay), Is.False);
            Assert.That(turn.Disembark(armor, Bay), Is.True);
            Assert.That(armor.DroppedThisTurn, Is.True);
            Assert.That(turn.CanMove(armor), Is.False);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(3));
            Assert.That(turn.Hold(extra), Is.True);
            NextTurn(turn);

            var landing = roster.BeginMovement(carrier, verticalOnly: true);
            Assert.That(landing.SetFlightAltitude(0), Is.True);
            Assert.That(landing.LockWaypoint(Door), Is.True);
            Assert.That(landing.LockedCost, Is.EqualTo(2));
            Assert.That(landing.LockDestination(), Is.True);
            Assert.That(landing.Confirm(carrier.Facing), Is.True);
            Assert.That(carrier.Airborne, Is.False);
            Assert.That(turn.Disembark(infantry, Approach), Is.True);
            Assert.That(infantry.DroppedThisTurn, Is.False);
            Assert.That(roster.BeginMovement(infantry).Remaining, Is.EqualTo(3));
        }

        [Test]
        public void AirborneCarrierCannotBoardWithUnusedCapacityAndAnUnspentActivation()
        {
            var (roster, turn) = Battle();
            var carrierDefinition = Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 4, 4, new[] { "IT7" });
            Assert.That(roster.TryPlace(carrierDefinition, Team.Allied, Bay, HexDirection.North,
                out var carrier, altitude: 1), Is.True);
            var passenger = Place(roster, Infantry(6, "CAR3"), Door);
            turn.RollInitiative();
            Assert.That(turn.CanMove(carrier), Is.True);
            Assert.That(turn.CanEmbark(roster.BeginMovement(passenger), carrier, TransportBay.Infantry), Is.False);
        }

        [Test]
        public void AircraftDestructionKillsInternalPassengersAtEnd()
        {
            var (roster, turn) = Battle(combat: () => 5);
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Vtol, 10, 0, 0, 2,
                new[] { "IT7" }), Bay);
            var infantry = Place(roster, Infantry(6, "CAR3"), Door);
            var extra = Place(roster, Armor("XMEC"), Bay.Neighbor(HexDirection.SouthEast));
            var attacker = Place(roster, Mech(), Exit, Team.Enemy);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(infantry), carrier, TransportBay.Infantry), Is.True);
            while (!turn.CanMove(carrier))
                Assert.That(turn.Hold(attacker), Is.True);
            var flight = roster.BeginMovement(carrier);
            Assert.That(flight.LockWaypoint(Bay), Is.True);
            Assert.That(flight.LockDestination(), Is.True);
            Assert.That(flight.Confirm(carrier.Facing), Is.True);
            Assert.That(carrier.Airborne, Is.True);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(3));
            Assert.That(turn.CanEmbark(roster.BeginMovement(extra, MovementMode.Jump), carrier, TransportBay.Infantry), Is.False);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(turn.ActiveTeam == Team.Allied ? extra : attacker), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.DeclareAttack(attacker, carrier), Is.True);
            ConsumeCombat(turn);
            Assert.That(infantry.IsDestroyed, Is.False);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(carrier.IsDestroyed, Is.True);
            Assert.That(infantry.IsDestroyed, Is.True);
            Assert.That(infantry.Carrier, Is.Null);
            Assert.That(carrier.Passengers, Is.Empty);
        }

        [TestCase(false, 6, false, 0)]
        [TestCase(true, 4, true, 0)]
        [TestCase(true, 6, false, 2)]
        [TestCase(true, 6, false, 1, 2)]
        public void CarrierDestructionAndExternalDamageAllocation(bool external, int redirect, bool survives, int remaining, int passengerHealth = 3)
        {
            var dice = new Queue<int>(new[] { 5, 6, redirect });
            var (roster, turn) = Battle(combat: dice.Dequeue);
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, 10, 0, 0, 2, new[] { "IT4" }), Bay);
            var armor = Place(roster, Profile(UnitKind.BattleArmor, GroundMotive.Foot, 0, 6, 0, passengerHealth,
                new[] { "CAR4", "XMEC" }), Door);
            var attacker = Place(roster, Mech(), Exit, Team.Enemy);
            turn.RollInitiative();
            var bay = external ? TransportBay.External : TransportBay.Infantry;
            Assert.That(turn.Embark(roster.BeginMovement(armor, MovementMode.Jump), carrier, bay), Is.True);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(turn.ActiveTeam == Team.Allied ? carrier : attacker), Is.True);
            Assert.That(CombatGeometry.Preview(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)), attacker, armor).Legal, Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.DeclareAttack(attacker, carrier), Is.True);
            ConsumeCombat(turn);
            Assert.That(carrier.IsDestroyed, Is.False);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(carrier.IsDestroyed, Is.EqualTo(remaining == 0));
            Assert.That(carrier.Readout.Structure, Is.EqualTo(remaining));
            Assert.That(armor.IsDestroyed, Is.EqualTo(!survives));
            if (survives)
            {
                Assert.That(armor.Carrier, Is.Null);
                Assert.That(armor.Position.Distance(Bay), Is.EqualTo(1));
            }
        }

        [TestCase("RCA", "", 2, 3)]
        [TestCase("RFA", "RCA", 6, 2)]
        [TestCase("", "RFA", 3, 6)]
        public void AreaArtilleryAppliesEachExposedUnitsOwnArmor(string carrierArmor, string riderArmor,
            int carrierDamage, int riderDamage)
        {
            var (roster, turn) = Battle(combat: () => 6);
            var carrier = Place(roster, Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, 10, 0, 8, 4,
                new[] { "IT4", carrierArmor }), Bay);
            var rider = Place(roster, Profile(UnitKind.BattleArmor, GroundMotive.Foot, 0, 6, 8, 4,
                new[] { "CAR4", "XMEC", riderArmor }), Door);
            var internalPassenger = Place(roster, Infantry(6, "CAR2"), Exit);
            var gun = Place(roster, Profile(UnitKind.BattleMech, GroundMotive.Mech, 8, 0, 8, 4,
                new[] { "ART-LT1" }), Bay.Neighbor(HexDirection.SouthWest).Neighbor(HexDirection.SouthWest), Team.Enemy);
            turn.RollInitiative();
            Assert.That(turn.Embark(roster.BeginMovement(rider, MovementMode.Jump), carrier, TransportBay.External), Is.True);
            Assert.That(turn.Embark(roster.BeginMovement(internalPassenger), carrier, TransportBay.Infantry), Is.True);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(turn.ActiveTeam == Team.Allied ? carrier : gun), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            var shot = turn.PreviewArtillery(gun, 0, carrier.Position);
            Assert.That(shot.Legal, Is.True, shot.Reason);
            Assert.That(turn.DeclareArtillery(gun, 0, carrier.Position), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(carrier.Readout.Armor, Is.EqualTo(8 - carrierDamage));
            Assert.That(rider.Readout.Armor, Is.EqualTo(8 - riderDamage));
            Assert.That(internalPassenger.Readout.Structure, Is.EqualTo(3));
        }

        private static (UnitRoster, BattleTurn) Battle(Func<Hex, Tile> tile = null, Func<int> combat = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, tile ?? (_ => new Tile("clear", 0))));
            int roll = 0;
            return (roster, new BattleTurn(roster, () => roll++ % 4 < 2 ? 1 : 6, sprintingEnabled: true,
                combatDie: combat, criticalDie: () => 3));
        }

        private static UnitState Place(UnitRoster roster, UnitDefinition definition, Hex hex, Team team = Team.Allied)
        {
            Assert.That(roster.TryPlace(definition, team, hex, team == Team.Allied ? HexDirection.South : HexDirection.North, out var unit), Is.True);
            return unit;
        }

        private static void ConsumeCombat(BattleTurn turn)
        {
            for (int side = 0; side < 2 && turn.Phase == TurnPhase.Combat; side++)
                Assert.That(turn.FinishCombatSide(turn.ActiveTeam.Value), Is.True);
        }

        private static void NextTurn(BattleTurn turn)
        {
            ConsumeCombat(turn);
            for (int step = 0; step < 3; step++) Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.RollInitiative(), Is.True);
        }

        private static UnitDefinition Vehicle(params string[] abilities) =>
            Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, 10, 0, 4, 4, abilities);
        private static UnitDefinition Mech() => Profile(UnitKind.BattleMech, GroundMotive.Mech, 8, 0, 4, 4, Array.Empty<string>());
        private static UnitDefinition Infantry(int move, params string[] abilities) =>
            Profile(UnitKind.ConventionalInfantry, GroundMotive.Foot, move, 0, 0, 3, abilities);
        private static UnitDefinition Armor(string ability) =>
            Profile(UnitKind.BattleArmor, GroundMotive.Foot, 0, 6, 1, 2, new[] { "CAR4", ability });

        private static UnitDefinition Profile(UnitKind kind, GroundMotive motive, int ground, int jump, int armor,
            int structure, string[] abilities, decimal converted = 0) => new("test", "Test unit", ground,
                new UnitProfile("test", kind, true, 0, 4, 2, 1, "3", "3", "3", 0, armor, structure,
                    Array.ConvertAll(abilities, code => new AbilityTag(code, "")), motive: motive),
                jumpMove: jump, cargoConvertedToInfantry: converted);
    }
}
