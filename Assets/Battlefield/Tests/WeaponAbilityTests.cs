using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class WeaponAbilityTests
    {
        private static readonly Hex Origin = new(4, 5);
        private static readonly Hex Contact = Origin.Neighbor(HexDirection.North);

        [TestCase(AttackMethod.Standard, false, false, 5, 0)]
        [TestCase(AttackMethod.Standard, true, false, 3, 2)]
        [TestCase(AttackMethod.MultipleAttackRolls, true, false, 3, 2)]
        [TestCase(AttackMethod.DualFactor, true, false, 3, 2)]
        [TestCase(AttackMethod.MultipleAttackRolls, false, false, 5, 0)]
        [TestCase(AttackMethod.DualFactor, true, true, 3, 0)]
        public void HeatFollowsDamageCategoryFireResistanceAndEndTiming(AttackMethod method, bool tracksHeat, bool resistant,
            int damage, int heat)
        {
            var (turn, roster) = Battle(method);
            var source = Place(roster, Profile("3", "HT2/2/2"), Team.Allied, Origin);
            var target = Place(roster, Profile("1", resistant ? new[] { "FR" } : Array.Empty<string>(), vehicle: !tracksHeat),
                Team.Enemy, Contact);
            StartCombat(turn, source, target);
            var preview = turn.PreviewAttack(source, target);
            Assert.That(preview.MaximumHeat, Is.EqualTo(heat));
            Assert.That(preview.Outcome(method).MaximumDamage, Is.EqualTo(damage));
            Assert.That(turn.DeclareAttack(source, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(damage));
            Assert.That(turn.CombatResults[0].TargetHeat, Is.EqualTo(heat));
            Assert.That(target.Readout.Heat, Is.EqualTo(HeatStage.Cool));
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That((int)target.Readout.Heat, Is.EqualTo(heat));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void HeatOnlyHasNoDamageAgainstHeatScaleAndCanDealDamageAgainstVehicles(AttackMethod method)
        {
            var (turn, roster) = Battle(method);
            var heater = Place(roster, Profile("0", "HT2/2/2"), Team.Allied, Origin);
            var enemy = Place(roster, Profile("0"), Team.Enemy, Contact);
            StartCombat(turn, heater, enemy);
            var preview = turn.PreviewAttack(heater, enemy);
            Assert.That(preview.Legal, Is.True);
            Assert.That(preview.HeatOnly, Is.True);
            Assert.That(preview.Outcome(method).MaximumDamage, Is.Zero);
            Assert.That(turn.DeclareAttack(heater, enemy), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.Zero);
            Assert.That(turn.CombatResults[0].TargetHeat, Is.EqualTo(2));

            var (other, otherRoster) = Battle(method);
            var source = Place(otherRoster, Profile("0", "HT2/2/2"), Team.Allied, Origin);
            var vehicle = Place(otherRoster, Profile("0", Array.Empty<string>(), vehicle: true), Team.Enemy, Contact);
            StartCombat(other, source, vehicle);
            Assert.That(other.DeclareAttack(source, vehicle), Is.True);
            other.FinishCombatSide(Team.Allied);
            Assert.That(other.CombatResults[0].TargetDamage, Is.EqualTo(2));
        }

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void HeatAndFlakReserveExclusiveRollsAndUseTheCorrectNearMissAndOdds(AttackMethod method)
        {
            var dice = new Queue<int>(method == AttackMethod.DualFactor
                ? new[] { 2, 2, 1 } : new[] { 3, 1, 1, 2 });
            var (turn, roster) = Battle(method, dice: dice.Dequeue);
            var source = Place(roster, Profile("2", "HT2/2/2", "FLK2/2/2"), Team.Allied, Origin);
            var air = Place(roster, Profile("1", Array.Empty<string>(), vtol: true), Team.Enemy, Contact, 1);
            StartCombat(turn, source, air);
            var baseline = turn.PreviewAttack(source, air);
            Assert.That(baseline.Allocation.Heat + baseline.Allocation.Flak, Is.Zero);
            Assert.That(turn.PreviewAttack(source, air, 0, 2, heatRolls: 1).Legal, Is.False);
            var split = turn.PreviewAttack(source, air, 0, 1, heatRolls: 1);
            Assert.That(split.Allocation.Heat, Is.EqualTo(1));
            Assert.That(split.Allocation.Flak, Is.EqualTo(1));
            Assert.That(split.Outcome(method).MaximumDamage, Is.EqualTo(3));
            Assert.That(split.Outcome(method).DamageChance, Is.EqualTo(1).Within(1e-12));
            Assert.That(split.Outcome(method).ExpectedDamage, Is.EqualTo(1 + 2 * 33.0 / 36).Within(1e-12));
            Assert.That(turn.DeclareAttack(source, air, flakRolls: 1, heatRolls: 1), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].Rolls[0].Designation, Is.EqualTo(WeaponRollKind.Heat));
            Assert.That(turn.CombatResults[0].Rolls[1].Designation, Is.EqualTo(WeaponRollKind.Flak));
            Assert.That(turn.CombatResults[0].Rolls[1].FlakNearMiss, Is.True);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(3));
        }

        [TestCase(WeaponMode.Autocannon, 3)]
        [TestCase(WeaponMode.LongRangeMissiles, 2)]
        [TestCase(WeaponMode.ShortRangeMissiles, 1)]
        [TestCase(WeaponMode.Turret, 2)]
        public void SeparateWeaponProfilesUseTheirOwnRatingAndRejectOverheat(WeaponMode mode, int damage)
        {
            var (turn, roster) = Battle();
            var source = Place(roster, Profile("5", "AC3/2/1", "LRM2/2/1", "SRM1/1", "TUR(2/1/0)"), Team.Allied, Origin);
            var target = Place(roster, Profile("1"), Team.Enemy, Contact);
            StartCombat(turn, source, target);
            var preview = turn.PreviewAttack(source, target, 0, mode: mode);
            Assert.That(preview.Legal, Is.True);
            Assert.That(preview.MaximumDamage, Is.EqualTo(damage));
            Assert.That(turn.PreviewAttack(source, target, 1, mode: mode).Legal, Is.False);
            Assert.That(turn.DeclareAttack(source, target, mode: mode), Is.True);
            Assert.That(turn.DeclareAttack(source, target), Is.False);
        }

        [TestCase(false, 2)]
        [TestCase(true, 3)]
        public void BallisticAndMissileDefensesApplyAfterPointRollsAndRespectDirection(bool rear, int damage)
        {
            var (turn, roster) = Battle(AttackMethod.MultipleAttackRolls);
            var source = Place(roster, Profile("5", "LRM2/1/1"), Team.Allied, Origin);
            var target = Place(roster, Profile("1", "BRA", "AMS"), Team.Enemy, Contact,
                facing: rear ? HexDirection.North : HexDirection.South);
            StartCombat(turn, source, target);
            var preview = turn.PreviewAttack(source, target);
            Assert.That(preview.DesignationRolls, Is.EqualTo(rear ? 6 : 5));
            Assert.That(preview.Outcome(turn.Method).MaximumDamage, Is.EqualTo(damage));
            turn.DeclareAttack(source, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(damage));
        }

        [Test]
        public void IndirectRequiresSpotterWithContactAndAddsPenaltyIfSpotterLaterFires()
        {
            var hill = Contact.Neighbor(HexDirection.North);
            var far = new Hex(Origin.Q, Origin.R + 4);
            var (turn, roster) = Battle(tile: hex => new Tile("clear", hex.Equals(hill) ? 3 : 0));
            var source = Place(roster, Profile("1", "IF3"), Team.Allied, Origin);
            var spotter = Place(roster, Profile("1"), Team.Allied, far.Neighbor(HexDirection.NorthEast), facing: HexDirection.SouthWest);
            var target = Place(roster, Profile("1"), Team.Enemy, far);
            StartCombat(turn, source, spotter, target);
            Assert.That(turn.PreviewAttack(source, target).Legal, Is.False);
            Assert.That(turn.PreviewAttack(source, target, 0, mode: WeaponMode.Indirect, spotter: source).Legal, Is.False);
            var preview = turn.PreviewAttack(source, target, 0, mode: WeaponMode.Indirect);
            Assert.That(preview.Legal, Is.True);
            Assert.That(preview.Spotter, Is.SameAs(spotter));
            Assert.That(turn.DeclareAttack(source, target, mode: WeaponMode.Indirect), Is.True);
            Assert.That(turn.DeclareAttack(spotter, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetNumber, Is.EqualTo(preview.Number + 1));
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(3));
        }

        [TestCase(AttackMethod.Standard, true)]
        [TestCase(AttackMethod.MultipleAttackRolls, true)]
        [TestCase(AttackMethod.DualFactor, false)]
        public void EquippedInfernoIsExclusiveAndUsesTheSrmRating(AttackMethod method, bool legal)
        {
            var (turn, roster) = Battle(method);
            var source = Place(roster, Profile("4", new[] { "SRM2/2" }, munitions: SpecialMunitions.Inferno), Team.Allied, Origin);
            var target = Place(roster, Profile("1"), Team.Enemy, Contact);
            StartCombat(turn, source, target);
            Assert.That(turn.DeclareAttack(source, target, mode: WeaponMode.Inferno), Is.EqualTo(legal));
            if (!legal) return;
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.Zero);
            Assert.That(turn.CombatResults[0].TargetHeat, Is.EqualTo(2));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        public void HeatSeekerUsesActualDiceAndConvertsOnlyEquippedNearMisses(AttackMethod method)
        {
            var (turn, roster) = Battle(method, dice: () => 1);
            var source = Place(roster, Profile("4", new[] { "LRM2/2/2" }, munitions: SpecialMunitions.HeatSeeker), Team.Allied, Origin);
            var target = Place(roster, Profile("1"), Team.Enemy, Contact, heat: HeatStage.One);
            StartCombat(turn, source, target);
            var shot = turn.PreviewAttack(source, target, 0, mode: WeaponMode.LrmHeatSeeker);
            Assert.That(shot.Number, Is.EqualTo(3));
            Assert.That(shot.AmmunitionTolerance, Is.EqualTo(2));
            Assert.That(shot.Outcome(method).DamageChance, Is.EqualTo(1));
            Assert.That(turn.DeclareAttack(source, target, mode: WeaponMode.LrmHeatSeeker), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults[0];
            Assert.That(result.TargetDamage, Is.EqualTo(2));
            Assert.That(result.Rolls[0].AmmunitionNearHit, Is.True);
            Assert.That(result.Checks.HasFlag(CriticalTrigger.NaturalTwelve), Is.False);
        }

        [TestCase(false, 5)]
        [TestCase(true, 2)]
        public void ReactiveArmorReducesOnlyTheFlakDamageProfile(bool nearMiss, int damage)
        {
            var dice = new Queue<int>(nearMiss ? new[] { 1, 2 } : new[] { 3, 3 });
            var (turn, roster) = Battle(dice: dice.Dequeue);
            var source = Place(roster, Profile("5", "FLK3/3/3"), Team.Allied, Origin);
            var target = Place(roster, Profile("1", new[] { "RCA" }, vtol: true), Team.Enemy, Contact, 1);
            StartCombat(turn, source, target);
            Assert.That(turn.DeclareAttack(source, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(damage));
        }

        [TestCase(false, 2)]
        [TestCase(true, 3)]
        public void ReengineeredLasersBypassReflectiveArmor(bool reengineered, int damage)
        {
            var (turn, roster) = Battle();
            var source = Place(roster, Profile("3", reengineered ? new[] { "REL" } : Array.Empty<string>()), Team.Allied, Origin);
            var target = Place(roster, Profile("1", "RFA"), Team.Enemy, Contact);
            StartCombat(turn, source, target);
            Assert.That(turn.PreviewAttack(source, target).MaximumDamage, Is.EqualTo(damage));
            Assert.That(turn.DeclareAttack(source, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(damage));
        }

        [Test]
        public void RearWeaponUsesSeparateArcAndConsumesForwardDamageBeforeOverheat()
        {
            var (turn, roster) = Battle();
            var source = Place(roster, Profile("3", "REAR2/2/0"), Team.Allied, Origin);
            var front = Place(roster, Profile("1"), Team.Enemy, Contact);
            var rear = Place(roster, Profile("1"), Team.Enemy, Origin.Neighbor(HexDirection.South), facing: HexDirection.North);
            StartCombat(turn, source, front, rear);
            Assert.That(turn.PreviewAttack(source, front, 0, mode: WeaponMode.Rear).Legal, Is.False);
            Assert.That(turn.PreviewAttack(source, rear).Legal, Is.False);
            Assert.That(turn.DeclareRearAndForward(source, rear, front, overheat: 1), Is.True);
            Assert.That(turn.DeclareAttack(source, front), Is.False);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Count, Is.EqualTo(2));
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(2));
            Assert.That(turn.CombatResults[1].TargetDamage, Is.EqualTo(2));
        }

        [Test]
        public void TorpedoFiresAcrossTheSurfaceIntoAConnectedSubmergedHex()
        {
            var (turn, roster) = Battle(tile: hex => hex.Equals(Origin)
                ? new Tile("water", -1) : new Tile("water", -2));
            var source = Place(roster, Profile("2", "TOR3/2/1"), Team.Allied, Origin);
            var target = Place(roster, Profile("1"), Team.Enemy, Contact);
            StartCombat(turn, source, target);
            Assert.That(turn.PreviewAttack(source, target).Legal, Is.False);
            var torpedo = turn.PreviewAttack(source, target, 0, mode: WeaponMode.Torpedo);
            Assert.That(torpedo.Legal, Is.True);
            Assert.That(torpedo.Water, Is.Zero);
            Assert.That(torpedo.Range, Is.EqualTo(WeaponRange.Short));
            Assert.That(torpedo.MaximumDamage, Is.EqualTo(3));
        }

        [Test]
        public void ArmoredComponentsSpendOnceAndHarJelRepairsSurvivingArmor()
        {
            var (turn, roster) = Battle(dice: () => 6);
            var attacker = Place(roster, Profile("2"), Team.Allied, Origin);
            var target = Place(roster, Profile("1", "ARM", "BHJ2"), Team.Enemy, Contact);
            var log = new List<string>();
            turn.Logged += log.Add;
            StartCombat(turn, attacker, target);
            turn.DeclareAttack(attacker, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(log.Exists(line => line.Contains("ARM absorbs")), Is.True);
            Assert.That(target.Readout.Armor, Is.EqualTo(9));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(target.Readout.Armor, Is.EqualTo(10));
            Assert.That(target.IsDestroyed, Is.False);
        }

        private static UnitDefinition Profile(string damage, params string[] tags) => Profile(damage, tags, vehicle: false);
        private static UnitDefinition Profile(string damage, string[] tags, bool vehicle = false, bool vtol = false,
            SpecialMunitions munitions = SpecialMunitions.None)
        {
            var profile = new UnitProfile("TST", vtol ? UnitKind.Vtol : vehicle ? UnitKind.CombatVehicle : UnitKind.BattleMech,
                true, 0, 4, 2, 2, damage, damage, damage, 2, 11, 8,
                Array.ConvertAll(tags, tag => new AbilityTag(tag, "")),
                motive: vtol ? GroundMotive.Vtol : vehicle ? GroundMotive.Tracked : GroundMotive.Mech);
            return new UnitDefinition("test", "Test unit", 8, profile, munitions: munitions);
        }

        private static UnitState Place(UnitRoster roster, UnitDefinition profile, Team team, Hex hex, int? altitude = null,
            HexDirection? facing = null, HeatStage heat = HeatStage.Cool)
        {
            Assert.That(roster.TryPlace(profile, team, hex,
                facing ?? (team == Team.Allied ? HexDirection.North : HexDirection.South), out var unit,
                snapshot: new UnitReadout(profile.Profile, profile.Profile.Armor, profile.Profile.Structure, heat), altitude: altitude), Is.True);
            return unit;
        }

        private static (BattleTurn, UnitRoster) Battle(AttackMethod method = AttackMethod.Standard, Func<Hex, Tile> tile = null,
            Func<int> dice = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, tile ?? (_ => new Tile("clear", 0))));
            return (new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue,
                method: method, combatDie: dice ?? (() => 5), criticalDie: () => 3), roster);
        }

        private static void StartCombat(BattleTurn turn, params UnitState[] units)
        {
            turn.RollInitiative();
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(Array.Find(units, turn.CanMove)), Is.True);
        }
    }
}
