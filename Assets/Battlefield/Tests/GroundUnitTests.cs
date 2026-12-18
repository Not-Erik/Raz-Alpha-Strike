using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class GroundUnitTests
    {
        private static UnitProfile Profile(UnitKind kind, GroundMotive motive = GroundMotive.Mech, params AbilityTag[] abilities) =>
            new UnitProfile("test", kind, true, 0, 4, 2, 3, "4", "3", "0*", 1, 12, 5, abilities, motive: motive);

        private static readonly Tile Clear = new("clear", 0);
        private static readonly Hex Start = new(4, 4);
        private static readonly Hex North = Start.Neighbor(HexDirection.North);

        [TestCase(GroundMotive.Tracked, "woods", 0, 4)]
        [TestCase(GroundMotive.Tracked, "rough", 1, 8)]
        [TestCase(GroundMotive.Wheeled, "rough", 0, 0)]
        [TestCase(GroundMotive.Wheeled, "woods", 0, 0)]
        [TestCase(GroundMotive.Hover, "woods", 0, 0)]
        [TestCase(GroundMotive.Hover, "rough", 0, 4)]
        [TestCase(GroundMotive.Tracked, "water", -1, 0)]
        [TestCase(GroundMotive.Wheeled, "water", -1, 0)]
        [TestCase(GroundMotive.Hover, "water", -2, 2)]
        [TestCase(GroundMotive.Tracked, "clear", 2, 0)]
        [TestCase(GroundMotive.Tracked, "clear", 1, 6)]
        [TestCase(GroundMotive.Tracked, "clear", -1, 6)]
        public void VehicleEdgesAndPlannerUseTheSameRules(GroundMotive motive, string terrain, int level, int cost)
        {
            var tile = new Tile(terrain, level);
            var profile = Profile(UnitKind.CombatVehicle, motive);
            Assert.That(GroundMovement.TryCost(Clear, tile, profile, out int step), Is.EqualTo(cost > 0));
            Assert.That(step, Is.EqualTo(cost));
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? tile : Clear));
            Assert.That(roster.TryPlace(new UnitDefinition("v", "Vehicle", 8, profile, jumpMove: 8),
                Team.Allied, Start, HexDirection.North, out var vehicle), Is.True);
            var plan = roster.BeginMovement(vehicle);
            Assert.That(plan.IsReachable(North), Is.EqualTo(cost > 0));
            Assert.That(roster.BeginMovement(vehicle, MovementMode.Jump), Is.Null);
            Assert.That(vehicle.Overheat, Is.Zero);
        }

        [Test]
        public void IndustrialSealingAndWheeledOffRoadUseProfileAbilities()
        {
            var industrial = Profile(UnitKind.IndustrialMech);
            var sealedIndustrial = Profile(UnitKind.IndustrialMech, GroundMotive.Mech, new AbilityTag("SEAL", ""));
            var sealedTank = Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, new AbilityTag("SEAL", ""));
            var shallow = new Tile("water", -1);
            var deep = new Tile("water", -2);
            Assert.That(GroundMovement.TryCost(Clear, shallow, industrial, out int shallowCost), Is.True);
            Assert.That(shallowCost, Is.EqualTo(6));
            Assert.That(GroundMovement.TryCost(shallow, deep, industrial, out _), Is.False);
            Assert.That(GroundMovement.TryCost(shallow, deep, sealedIndustrial, out int deepCost), Is.True);
            Assert.That(deepCost, Is.EqualTo(10));
            Assert.That(GroundMovement.TryCost(shallow, deep, sealedTank, out int tankCost), Is.True);
            Assert.That(tankCost, Is.EqualTo(12));
            var support = Profile(UnitKind.SupportVehicle, GroundMotive.Wheeled);
            var offRoad = Profile(UnitKind.SupportVehicle, GroundMotive.Wheeled, new AbilityTag("ORO", ""));
            GroundMovement.TryCost(Clear, Clear, support, out int supportCost);
            GroundMovement.TryCost(Clear, Clear, offRoad, out int offRoadCost);
            Assert.That((supportCost, offRoadCost), Is.EqualTo((4, 2)));
        }

        [TestCase(UnitKind.CombatVehicle, GroundMotive.Tracked)]
        [TestCase(UnitKind.SupportVehicle, GroundMotive.Wheeled)]
        public void AmphibiousGroundRouteUsesSurfaceAndTheReplacementTable(UnitKind kind, GroundMotive motive)
        {
            var profile = Profile(kind, motive, new AbilityTag("AMP", ""));
            var deep = new Tile("water", -11);
            var shallow = new Tile("water", -1);
            var second = North.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? deep : hex.Equals(second) ? shallow : Clear);
            var roster = new UnitRoster(map);
            Assert.That(roster.TryPlace(new UnitDefinition("amp", "Test Amphibious", 8, profile),
                Team.Allied, Start, HexDirection.North, out var unit), Is.True);
            Assert.That(GroundMovement.TryCost(Clear, deep, profile, out int enter) && enter == 4, Is.True);
            Assert.That(GroundMovement.TryCost(deep, shallow, profile, out int cross) && cross == 4, Is.True);
            Assert.That(GroundMovement.TryCost(shallow, Clear, profile, out int exit), Is.True);
            Assert.That(exit, Is.EqualTo(kind == UnitKind.SupportVehicle ? 4 : 2));
            Assert.That(GroundMovement.TryCost(new Tile("clear", 2), deep, profile, out _), Is.False, "The bank still has a legal slope limit.");
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.LockWaypoint(North), Is.True);
            Assert.That(plan.LockWaypoint(second), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(8));
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.LevelOn(shallow), Is.EqualTo(shallow.WaterSurface));
            Assert.That(unit.LevelOn(deep), Is.EqualTo(deep.WaterSurface), "AMP stays above an eleven-inch bed.");
            Assert.That(CombatGeometry.Trace(map, Start, North, targetProfile: profile).BlockedBy, Is.Null);
        }

        [Test]
        public void LogicalHeightDistinguishesVehicleBlockingWaterAndMechCover()
        {
            var tank = Profile(UnitKind.CombatVehicle, GroundMotive.Tracked, new AbilityTag("SEAL", ""));
            var hover = Profile(UnitKind.CombatVehicle, GroundMotive.Hover);
            var mech = Profile(UnitKind.IndustrialMech);
            var target = North.Neighbor(HexDirection.North);
            var hill = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? new Tile("clear", 1) : Clear);
            Assert.That(CombatGeometry.Trace(hill, Start, target, attackerProfile: mech, targetProfile: mech).Cover, Is.True);
            var vehicleSight = CombatGeometry.Trace(hill, Start, target, attackerProfile: mech, targetProfile: tank);
            Assert.That(vehicleSight.BlockedBy, Does.Contain("elevation"));
            Assert.That(vehicleSight.Cover, Is.False);
            var shallows = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(North) ? new Tile("water", -1) : Clear);
            Assert.That(CombatGeometry.Trace(shallows, Start, North, targetProfile: tank).BlockedBy, Does.Contain("Water"));
            Assert.That(CombatGeometry.Trace(shallows, Start, North, targetProfile: hover).BlockedBy, Is.Null);
            Assert.That(CombatGeometry.Trace(shallows, Start, North, targetProfile: hover).Cover, Is.False);
        }

        [TestCase(GroundMotive.Tracked, false, 0)]
        [TestCase(GroundMotive.Wheeled, false, 1)]
        [TestCase(GroundMotive.Hover, false, 1)]
        [TestCase(GroundMotive.Hover, true, 0)]
        public void MotiveRollAppliesOnlyAtEnd(GroundMotive motive, bool armored, int hits)
        {
            var vehicle = armored ? Profile(UnitKind.CombatVehicle, motive, new AbilityTag("ARS", "")) :
                Profile(UnitKind.CombatVehicle, motive);
            var (_, turn, blue, red) = StartCombat(vehicle, new[] { 5, 5, 5, 5 }, new[] { 4, 4 });
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(red.MotiveHits, Is.Zero);
            Assert.That(red.GroundMove, Is.EqualTo(12));
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            Finish(turn);
            Assert.That(red.MotiveHits, Is.EqualTo(hits));
            Assert.That(red.GroundMove, Is.EqualTo(12 - 2 * hits));
            Assert.That(red.GroundTmm, Is.EqualTo(3 - hits));
            Assert.That(red.Readout.Heat, Is.EqualTo(HeatStage.Cool));
        }

        [Test]
        public void VehicleEngineAndMotiveEffectsHonorReceiptOrder()
        {
            var (_, turn, blue, red) = StartCombat(Profile(UnitKind.CombatVehicle, GroundMotive.Tracked),
                new[] { 6, 6 }, new[] { 6, 6, 4, 5 });
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.GroundMove, Is.EqualTo(12));
            Assert.That(turn.MaxOverheat(red, turn.PreviewAttack(red, blue)), Is.Zero);
            Finish(turn);
            Assert.That(red.Readout.Received(CriticalKind.Engine), Is.EqualTo(1));
            Assert.That(red.MotiveHits, Is.EqualTo(1));
            Assert.That(red.GroundMove, Is.EqualTo(4), "Halve 12 before the 2-inch motive loss.");
            Assert.That(red.GroundTmm, Is.Zero);
            Assert.That(red.WeaponDamage(WeaponRange.Short).Points, Is.EqualTo(2));
            Assert.That(red.WeaponDamage(WeaponRange.Long).Minimal, Is.False);
        }

        [TestCase(3, false)]
        [TestCase(11, true)]
        public void VehicleCrewCriticalIsDeferredAndEitherStunsOrDestroys(int roll, bool killed)
        {
            int first = roll == 3 ? 1 : 5;
            var (roster, turn, blue, red) = StartCombat(Profile(UnitKind.CombatVehicle, GroundMotive.Tracked),
                new[] { 6, 6, 3, 3 }, new[] { first, roll - first, 2, 2 });
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            Finish(turn);
            Assert.That(red.IsDestroyed, Is.EqualTo(killed));
            Assert.That(roster.TryGet(red.Position, out _), Is.EqualTo(!killed));
            if (killed) return;
            Assert.That(red.CrewStunned, Is.False);
            turn.AdvanceEnd(); turn.AdvanceEnd(); turn.RollInitiative();
            Assert.That(red.CrewStunned, Is.True);
            Assert.That(turn.CanMove(red), Is.False);
            Assert.That(CombatGeometry.Preview(BattlefieldMap.Create(MapSize.Small, _ => Clear), blue, red).Target, Is.EqualTo(-4));
            Assert.That(turn.Hold(blue), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.IsCombatAttacker(red), Is.False);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd(); turn.AdvanceEnd(); turn.AdvanceEnd(); turn.RollInitiative();
            Assert.That(red.CrewStunned, Is.False);
            Assert.That(turn.IsPending(red), Is.True);
        }

        [Test]
        public void IndustrialMechRollsTwoCriticalsAndUsesItsFireControl()
        {
            var industrial = Profile(UnitKind.IndustrialMech);
            var (_, turn, blue, red) = StartCombat(industrial,
                new[] { 6, 6 }, new[] { 2, 2, 2, 4 });
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PreviewAttack(red, blue).Attacker, Is.Zero, "Standstill −1, IndustrialMech +1.");
            Finish(turn);
            Assert.That(red.Readout.Received(CriticalKind.FireControl), Is.EqualTo(1));
            Assert.That(red.Readout.Received(CriticalKind.Weapon), Is.EqualTo(1));
            Assert.That(industrial.ShortDamage, Is.EqualTo("4"));
            Assert.That(Profile(UnitKind.IndustrialMech, GroundMotive.Mech, new AbilityTag("AFC", "")).FireControlPenalty, Is.Zero);
            Assert.That(Profile(UnitKind.SupportVehicle, GroundMotive.Tracked).FireControlPenalty, Is.EqualTo(2));
        }

        [Test]
        public void OnlyEligibleGroundTypesCanDeclarePhysicalAttacks()
        {
            var vehicle = Profile(UnitKind.CombatVehicle, GroundMotive.Tracked);
            var meleeVehicle = Profile(UnitKind.SupportVehicle, GroundMotive.Tracked, new AbilityTag("MEL", ""));
            var map = BattlefieldMap.Create(MapSize.Small, _ => Clear);
            var roster = new UnitRoster(map);
            var targetHex = North.Neighbor(HexDirection.North);
            roster.TryPlace(new UnitDefinition("v", "Vehicle", 12, vehicle), Team.Allied, Start, HexDirection.North, out var tank);
            roster.TryPlace(new UnitDefinition("m", "Melee", 12, meleeVehicle), Team.Enemy, targetHex, HexDirection.South, out var mel);
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 6, 6, 1, 1 }).Dequeue);
            turn.RollInitiative();
            var contactHexes = new List<Hex>();
            Assert.That(turn.Hold(mel), Is.True);
            Assert.That(roster.BeginMovement(tank, MovementMode.Jump), Is.Null);
            var plan = roster.BeginMovement(tank);
            Assert.That(plan.SetAttackIntent(PhysicalAttackIntent.Dfa), Is.False);
            Assert.That(plan.SetAttackIntent(PhysicalAttackIntent.Charge), Is.True);
            plan.CollectAttackDestinations(contactHexes);
            Assert.That(contactHexes, Does.Contain(North));
            Assert.That(plan.PreviewAttack(mel, North, out var charge), Is.True);
            Assert.That(charge.TargetDamage, Is.EqualTo(3));
            Assert.That(charge.SelfOnHit, Is.EqualTo(1));
            Assert.That(plan.StageAttackApproach(North), Is.True);
            Assert.That(plan.CompleteAttack(mel), Is.True);
            Assert.That(plan.CompleteAttack(mel), Is.False);
            Assert.That(turn.PreviewMelee(mel, tank, out var melee), Is.True);
            Assert.That(melee.TargetDamage, Is.EqualTo(3));
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.PreviewMelee(tank, mel, out _), Is.False);
            Assert.That(turn.PreviewAttack(tank, mel).Legal, Is.False);
            Assert.That(vehicle.AllowsPhysical(PhysicalAttackIntent.Standard), Is.False);
        }

        private static (UnitRoster, BattleTurn, UnitState, UnitState) StartCombat(UnitProfile target, int[] combat, int[] critical)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => Clear));
            roster.TryPlace(new UnitDefinition("mech", "Mech", 12, Profile(UnitKind.BattleMech)), Team.Allied,
                Start, HexDirection.North, out var blue);
            roster.TryPlace(new UnitDefinition("target", "Target", 12, target), Team.Enemy,
                North, HexDirection.South, out var red);
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6, 1, 1, 6, 6, 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiative.Dequeue, combatDie: new Queue<int>(combat).Dequeue,
                criticalDie: new Queue<int>(critical).Dequeue);
            turn.RollInitiative();
            turn.Hold(blue);
            turn.Hold(red);
            return (roster, turn, blue, red);
        }

        private static void Finish(BattleTurn turn)
        {
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
        }
    }
}
