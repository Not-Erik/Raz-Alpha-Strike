using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class InfantryTests
    {
        private static readonly Hex Origin = new(4, 0);
        private static readonly Hex Adjacent = Origin.Neighbor(HexDirection.North);
        private static readonly Tile Clear = new("clear", 0);

        [TestCase(GroundMotive.Foot)]
        [TestCase(GroundMotive.Motorized)]
        public void GroundInfantryTerrainUsesWoodsDiscountAndVehicleLikeSlope(GroundMotive motive)
        {
            var infantry = Infantry(motive: motive);
            Assert.That(GroundMovement.TryCost(Clear, new Tile("woods", 0), infantry.Profile, out int woods), Is.True);
            Assert.That(GroundMovement.TryCost(Clear, new Tile("rough", 1), infantry.Profile, out int rough), Is.True);
            Assert.That((woods, rough), Is.EqualTo((2, 8)));
            Assert.That(GroundMovement.TryCost(Clear, new Tile("clear", 2), infantry.Profile, out _), Is.False);
            Assert.That(GroundMovement.TryCost(Clear, new Tile("water", -1), infantry.Profile, out _), Is.False);
            Assert.That(GroundMovement.TryCost(Clear, new Tile("water", 0), infantry.Profile, out _), Is.True);
        }

        [Test]
        public void InfantrySharesFriendlyTransitAndKeepsDestinationsExclusive()
        {
            var far = Adjacent.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex =>
                hex.Equals(Origin) || hex.Equals(Adjacent) || hex.Equals(far) ? Clear : new Tile("water", -1));
            var roster = new UnitRoster(map);
            roster.TryPlace(Infantry(), Team.Allied, Origin, HexDirection.South, out var infantry);
            Assert.That(roster.TryPlace(Infantry(), Team.Allied, Adjacent, HexDirection.North, out _), Is.True);
            Assert.That(roster.TryPlace(Mech(), Team.Enemy, Adjacent, HexDirection.South, out _), Is.False);
            var plan = roster.BeginMovement(infantry);
            Assert.That(plan.IsReachable(Adjacent), Is.False);
            Assert.That(plan.LockWaypoint(far), Is.True);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(infantry.Facing, Is.EqualTo(HexDirection.South));

            var blocked = new UnitRoster(map);
            blocked.TryPlace(Infantry(), Team.Allied, Origin, HexDirection.South, out var reserve);
            blocked.TryPlace(Infantry(), Team.Enemy, Adjacent, HexDirection.North, out _);
            Assert.That(blocked.BeginMovement(reserve).IsReachable(far), Is.False);
        }

        [Test]
        public void JumpOnlyArmorUsesJumpMovementWithoutAttackPenaltyOrFacing()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Adjacent) ? new Tile("clear", 2) : Clear);
            var roster = new UnitRoster(map);
            roster.TryPlace(Infantry(UnitKind.BattleArmor, ground: 0, jump: 6), Team.Allied, Origin, HexDirection.South, out var armor);
            var enemyHex = Adjacent.Neighbor(HexDirection.North);
            roster.TryPlace(Mech(), Team.Enemy, enemyHex, HexDirection.North, out var mech);
            Assert.That(roster.BeginMovement(armor), Is.Null);
            var jump = roster.BeginMovement(armor, MovementMode.Jump);
            Assert.That(jump.LockWaypoint(Adjacent), Is.True);
            Assert.That(jump.LockDestination(), Is.True);
            Assert.That(jump.Confirm(HexDirection.North), Is.True);
            var outgoing = CombatGeometry.Preview(map, armor, mech);
            var incoming = CombatGeometry.Preview(map, mech, armor);
            Assert.That(outgoing.Legal, Is.True);
            Assert.That(armor.Facing, Is.EqualTo(HexDirection.South));
            Assert.That(outgoing.Attacker, Is.Zero);
            Assert.That(incoming.Target, Is.EqualTo(3), "TMM 1, jump +1, battle armor +1.");
            Assert.That(incoming.Cover, Is.Zero);
            Assert.That(incoming.RearBonus, Is.Zero);
        }

        [TestCase(1, 1)]
        [TestCase(4, 1)]
        [TestCase(13, 2)]
        public void BattleArmorStealthUsesItsWeaponRangeModifier(int distance, int stealth)
        {
            var map = FlatMap();
            var roster = new UnitRoster(map);
            roster.TryPlace(Mech(), Team.Allied, Origin, HexDirection.North, out var blue);
            roster.TryPlace(Infantry(UnitKind.BattleArmor, codes: new[] { "STL" }), Team.Enemy,
                new Hex(Origin.Q, Origin.R + distance), HexDirection.North, out var red);
            var shot = CombatGeometry.Preview(map, blue, red);
            Assert.That(shot.Stealth, Is.EqualTo(stealth));
            Assert.That(shot.Target, Is.EqualTo(2 + stealth));
            Assert.That(shot.RearBonus, Is.Zero);
        }

        [TestCase(UnitKind.ConventionalInfantry, 8)]
        [TestCase(UnitKind.BattleArmor, 5)]
        public void AntiMechUsesShortDamageAndTypeModifierInEveryAttackMethod(UnitKind kind, int tn)
        {
            var (turn, blue, red) = Setup(Infantry(kind, codes: new[] { "AM" }), Mech(), new[] { 4, 5 });
            Assert.That(turn.PreviewMelee(blue, red, out var attack), Is.True);
            Assert.That(attack.Number, Is.EqualTo(tn));
            Assert.That(attack.TargetDamage, Is.EqualTo(2));
            Assert.That(turn.DeclareMelee(blue, red), Is.True);
            Assert.That(turn.DeclareAttack(blue, red), Is.False);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults[0];
            Assert.That(result.Rolls.Count, Is.EqualTo(1));
            Assert.That(result.TargetDamage, Is.EqualTo(2));
            Assert.That(result.Checks, Is.EqualTo(CriticalTrigger.AntiMech));
        }

        [Test]
        public void AntiMechRequiresTheAbilityAndAGroundTargetInContact()
        {
            var (unarmed, blue, red) = Setup(Infantry(), Mech(), new[] { 4, 5 });
            Assert.That(unarmed.PreviewMelee(blue, red, out _), Is.False);
            var (vsAir, attacker, craft) = Setup(Infantry(codes: new[] { "AM" }), Vehicle(vtol: true), new[] { 4, 5 }, airborne: true);
            Assert.That(vsAir.PreviewMelee(attacker, craft, out _), Is.False);
            var (tooFar, team, enemy) = Setup(Infantry(codes: new[] { "AM" }), Mech(), new[] { 4, 5 },
                targetHex: Adjacent.Neighbor(HexDirection.North));
            Assert.That(tooFar.PreviewMelee(team, enemy, out _), Is.False);
        }

        [TestCase(false, 2, 2)]
        [TestCase(true, 4, 0)]
        public void AntiMechHeatFollowsTargetHeatScale(bool vehicle, int damage, int heat)
        {
            var (turn, blue, red) = Setup(Infantry(codes: new[] { "AM", "HT2/0/0" }), vehicle ? Vehicle() : Mech(), new[] { 4, 5 });
            Assert.That(turn.DeclareMelee(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(damage));
            Assert.That(turn.CombatResults[0].TargetHeat, Is.EqualTo(heat));
            Assert.That(red.Readout.Heat, Is.EqualTo(HeatStage.Cool));
            turn.FinishCombatSide(Team.Enemy);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That((int)red.Readout.Heat, Is.EqualTo(heat));
        }

        [Test]
        public void MinimalAntiMechFailureDoesNotCreateACritical()
        {
            var (turn, blue, red) = Setup(Infantry(damage: "0*", codes: new[] { "AM" }), Mech(), new[] { 6, 6, 3 });
            Assert.That(turn.DeclareMelee(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.Zero);
            Assert.That(turn.CombatResults[0].Checks, Is.EqualTo(CriticalTrigger.None));
        }

        [TestCase(UnitKind.ConventionalInfantry, false)]
        [TestCase(UnitKind.ConventionalInfantry, true)]
        [TestCase(UnitKind.BattleArmor, false)]
        [TestCase(UnitKind.BattleArmor, true)]
        public void InfantryTakesStructureDamageAndCanBeDestroyedWithoutCriticalRolls(UnitKind kind, bool lethal)
        {
            var infantry = Infantry(kind, armor: 0, structure: lethal ? 1 : 4, codes: new[] { "BAR" });
            var (turn, blue, red) = Setup(Mech(), infantry, new[] { 6, 6 }, method: AttackMethod.Standard,
                critical: () => throw new AssertionException("Infantry cannot roll a critical."));
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].Checks, Is.EqualTo(CriticalTrigger.None));
            Assert.That(turn.CombatResults[0].ChecksAfterAllocation(1, 1), Is.EqualTo(CriticalTrigger.None));
            Assert.That(red.IsDestroyed, Is.False);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.IsDestroyed, Is.EqualTo(lethal));
            if (!lethal) Assert.That(red.Readout.Structure, Is.EqualTo(2));
        }

        private static (BattleTurn, UnitState, UnitState) Setup(UnitDefinition first, UnitDefinition second, int[] rolls,
            bool airborne = false, Func<int> critical = null, AttackMethod method = AttackMethod.DualFactor, Hex? targetHex = null)
        {
            var roster = new UnitRoster(FlatMap());
            roster.TryPlace(first, Team.Allied, Origin, first.Profile.HasFacing ? HexDirection.North : HexDirection.South, out var blue);
            roster.TryPlace(second, Team.Enemy, targetHex ?? Adjacent, HexDirection.South, out var red, altitude: airborne ? 1 : null);
            var parent = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue,
                method: method, combatDie: new Queue<int>(rolls).Dequeue, criticalDie: critical ?? (() => 3));
            parent.RollInitiative();
            Assert.That(parent.Hold(blue), Is.True);
            Assert.That(parent.Hold(red), Is.True);
            return (parent, blue, red);
        }

        private static BattlefieldMap FlatMap() => BattlefieldMap.Create(MapSize.Small, _ => Clear);

        private static UnitDefinition Infantry(UnitKind kind = UnitKind.ConventionalInfantry, GroundMotive motive = GroundMotive.Foot,
            int ground = 6, int jump = 0, int armor = 4, int structure = 4, string damage = "2", string[] codes = null) =>
            new UnitDefinition("inf", "Infantry", ground, new UnitProfile("test", kind, true, 0, 4, 1, 1,
                damage, damage, damage, 0, armor, structure, Array.ConvertAll(codes ?? Array.Empty<string>(), code => new AbilityTag(code, "")),
                motive: motive), jumpMove: jump);

        private static UnitDefinition Mech() => new("mech", "Mech", 8,
            new UnitProfile("test", UnitKind.BattleMech, true, 0, 4, 2, 2, "2", "2", "2", 0, 12, 4));

        private static UnitDefinition Vehicle(bool vtol = false) => new("vehicle", "Vehicle", 8,
            new UnitProfile("test", UnitKind.CombatVehicle, true, 0, 4, 2, 2, "2", "2", "2", 0, 12, 4,
                motive: vtol ? GroundMotive.Vtol : GroundMotive.Tracked));
    }
}
