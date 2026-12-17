using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class FlakTests
    {
        private static readonly Hex Start = new(4, 0);

        [TestCase(8, 4, 4, 3, 0, true)]
        [TestCase(8, 4, 3, 2, 2, false)]
        [TestCase(8, 3, 3, 2, 2, false)]
        [TestCase(8, 3, 2, 0, 0, false)]
        [TestCase(13, 6, 6, 2, 2, false)]
        [TestCase(14, 6, 6, 2, 2, false)]
        public void StandardUsesFlakOnlyOnNearMiss(int tn, int die1, int die2, int damage, int flak, bool hit)
        {
            var (turn, blue, red, _) = Setup(AttackMethod.Standard, new[] { die1, die2 }, skill: tn);
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(preview.Number, Is.EqualTo(tn));
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults.Single();
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            Assert.That(result.FlakDamage, Is.EqualTo(flak));
            Assert.That(result.Rolls.Single().Hit, Is.EqualTo(hit));
            Assert.That(result.Checks & CriticalTrigger.NaturalTwelve, Is.EqualTo(CriticalTrigger.None));
            Assert.That(result.TargetNumber, Is.EqualTo(tn));
        }

        [Test]
        public void ATrueNaturalTwelveStillTriggersTheNormalCriticalCheck()
        {
            var (turn, blue, red, _) = Setup(AttackMethod.Standard, new[] { 6, 6 }, skill: 12);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults.Single();
            Assert.That(result.TargetDamage, Is.EqualTo(3));
            Assert.That(result.FlakDamage, Is.Zero);
            Assert.That(result.Checks, Is.EqualTo(CriticalTrigger.NaturalTwelve));
        }

        [TestCase(1, WeaponRange.Short, 2)]
        [TestCase(4, WeaponRange.Medium, 1)]
        [TestCase(13, WeaponRange.Long, 0)]
        public void RatingsFollowRangeAndAZeroRatingHasNoTolerance(int distance, WeaponRange bracket, int flak)
        {
            var (turn, blue, red, _) = Setup(AttackMethod.Standard, new[] { 6, 1 }, distance: distance, skill:
                bracket == WeaponRange.Short ? 8 : bracket == WeaponRange.Medium ? 6 : 4);
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(preview.Range, Is.EqualTo(bracket));
            Assert.That(preview.FlakRating.Points, Is.EqualTo(flak));
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(flak));
        }

        [Test]
        public void LandedTargetsKeepEligibilityOnlyForTheTurnInWhichTheyFlew()
        {
            var (turn, blue, red, roster) = Setup(AttackMethod.Standard, new[] { 4, 4 }, land: true);
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(red.Airborne, Is.False);
            Assert.That(red.AirMovementThisTurn, Is.EqualTo(AirMovement.Vtol));
            Assert.That(preview.FlakAvailable, Is.True);
            Assert.That(preview.AirborneTarget, Is.False);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd(); turn.AdvanceEnd(); turn.AdvanceEnd();
            Assert.That(roster.TryGet(red.Position, out var survivor), Is.True);
            Assert.That(survivor.QualifiesForFlak, Is.False);
            Assert.That(CombatGeometry.Preview(ClearMap(), blue, survivor).FlakAvailable, Is.False);
        }

        [Test]
        public void LandingInAnEarlierTurnAndImpossibleNormalShotsDoNotGrantFlak()
        {
            var (turn, blue, red, _) = Setup(AttackMethod.Standard, Array.Empty<int>(), airborne: false);
            Assert.That(turn.PreviewAttack(blue, red).FlakAvailable, Is.False);
            var (impossible, attacker, target, _) = Setup(AttackMethod.Standard, Array.Empty<int>(), skill: 15);
            Assert.That(impossible.DeclareAttack(attacker, target), Is.False);
        }

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void PointMethodsAssignExistingRollsAndNeverAddDamageOnRealHits(AttackMethod method)
        {
            int[] dice = method == AttackMethod.DualFactor ? new[] { 4, 2, 4, 2 } : new[] { 3, 3, 4, 4, 3, 3 };
            var (turn, blue, red, _) = Setup(method, dice);
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(preview.Allocation.Flak, Is.EqualTo(2));
            Assert.That(preview.Outcome(method).ExpectedDamage, Is.EqualTo(67.0 / 36).Within(1e-12));
            if (method == AttackMethod.MultipleAttackRolls)
                Assert.That(preview.Outcome(method).DamageChance, Is.EqualTo(1 - 21.0 / 36 * Math.Pow(10.0 / 36, 2)).Within(1e-12));
            else
            {
                int damaging = 0;
                for (int pilot = 1; pilot <= 6; pilot++)
                for (int normal = 1; normal <= 6; normal++)
                for (int firstFlak = 1; firstFlak <= 6; firstFlak++)
                for (int secondFlak = 1; secondFlak <= 6; secondFlak++)
                    if (pilot + normal >= 8 || pilot + firstFlak >= 6 || pilot + secondFlak >= 6) damaging++;
                Assert.That(preview.Outcome(method).DamageChance, Is.EqualTo(damaging / 1296.0).Within(1e-12));
            }

            var log = new List<string>();
            turn.Logged += log.Add;
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults.Single();
            Assert.That(result.TargetDamage, Is.EqualTo(2));
            Assert.That(result.FlakDamage, Is.EqualTo(1));
            Assert.That(result.Hits, Is.EqualTo(1));
            Assert.That(result.Rolls.Select(roll => roll.Designation), Is.EqualTo(
                new[] { WeaponRollKind.Standard, WeaponRollKind.Flak, WeaponRollKind.Flak }));
            Assert.That(result.Rolls[2].Hit, Is.False);
            Assert.That(result.Rolls[2].FlakNearMiss, Is.True);
            Assert.That(log.Any(entry => entry.Contains("FLK near-miss damage 1")), Is.True);
            if (method == AttackMethod.DualFactor)
                Assert.That(result.Rolls.Select(roll => roll.First), Is.All.EqualTo(4));
        }

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void CompetingHeatLeavesRollsUnassignedAndExplicitFlakIsBounded(AttackMethod method)
        {
            var (turn, blue, red, _) = Setup(method, Array.Empty<int>(), codes: new[] { "FLK4/1/0", "HT2/0/0" });
            Assert.That(turn.PreviewAttack(blue, red).HasCompetingDesignation, Is.True);
            Assert.That(turn.PreviewAttack(blue, red).Allocation.Flak, Is.Zero);
            Assert.That(turn.PreviewAttack(blue, red, 0, flakRolls: 2).Allocation.Flak, Is.EqualTo(2));
            Assert.That(turn.DeclareAttack(blue, red, flakRolls: 4), Is.False);
            Assert.That(WeaponRollAllocation.TryCreate(3, 2, 2, 1, 1, out _), Is.False);
            Assert.That(WeaponRollAllocation.TryCreate(3, 2, 1, 1, 1, out var reserved), Is.True);
            Assert.That((reserved.Flak, reserved.Heat, reserved.SpecialAmmunition), Is.EqualTo((1, 1, 1)));
            Assert.That(WeaponRollAllocation.TryCreate(6, 1, 2, 1, 1, out _), Is.False);
        }

        [Test]
        public void HeatWithSeparateAvailableSlotsLeavesAutomaticFlakEnabled()
        {
            var (turn, blue, red, _) = Setup(AttackMethod.MultipleAttackRolls, Array.Empty<int>(),
                codes: new[] { "FLK1/0/0", "HT2/0/0" });
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(preview.HasCompetingDesignation, Is.False);
            Assert.That(preview.Allocation.Flak, Is.EqualTo(1));
        }

        [Test]
        public void SplitFireSubtractsPrimaryDesignationsFromSecondaryRangeRating()
        {
            var (turn, blue, red, _, secondary) = SetupSplit();
            Assert.That(turn.DeclareSplitAttack(blue, red, 2, secondary, 2, primaryFlak: 2, secondaryFlak: 1), Is.False);
            Assert.That(turn.DeclareSplitAttack(blue, red, 2, secondary, 2, primaryFlak: 1, secondaryFlak: 1), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Select(r => r.Declaration.Weapon.Allocation.Flak), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(turn.CombatResults.Select(r => r.Declaration.Weapon.Secondary), Is.EqualTo(new[] { 0, 1 }));
        }

        [TestCase(true, 0)]
        [TestCase(false, 2)]
        public void SplitFireAssignsAutomaticallyOnlyWhenTheSharedBudgetIsUnambiguous(bool primaryAirborne, int flak)
        {
            var (turn, blue, red, _, secondary) = SetupSplit(primaryAirborne);
            Assert.That(turn.DeclareSplitAttack(blue, red, 2, secondary, 2), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Select(r => r.Declaration.Weapon.Allocation.Flak), Is.EqualTo(new[] { 0, flak }));
        }

        [Test]
        public void WeaponCriticalReducesFlakAndMinimalFallbackUsesItsOwnDie()
        {
            var (turn, blue, red, _) = Setup(AttackMethod.Standard, new[] { 3, 3, 4 },
                weaponHits: 1, codes: new[] { "FLK1/0/0" });
            Assert.That(blue.AbilityDamage("FLK", WeaponRange.Short).Minimal, Is.True);
            var preview = turn.PreviewAttack(blue, red);
            Assert.That(preview.Outcome(AttackMethod.Standard).ExpectedDamage,
                Is.EqualTo((15 * 2 + 11 * 0.5) / 36).Within(1e-12));
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults.Single();
            Assert.That(result.TargetDamage, Is.EqualTo(1));
            Assert.That(result.FlakMinimalDie, Is.EqualTo(4));
            Assert.That(result.MinimalDie, Is.Null);
        }

        private static (BattleTurn, UnitState, UnitState, UnitRoster) Setup(AttackMethod method, int[] rolls,
            int skill = 8, int distance = 1, bool airborne = true, bool land = false, int weaponHits = 0, string[] codes = null)
        {
            var roster = new UnitRoster(ClearMap());
            var blue = PlaceAttacker(roster, skill, weaponHits, codes ?? new[] { "FLK2/1/0" }, "3");
            var red = PlaceVtol(roster, distance, airborne);
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            var combat = new Queue<int>(rolls);
            var turn = new BattleTurn(roster, initiative.Dequeue, method: method, combatDie: combat.Dequeue);
            turn.RollInitiative();
            turn.Hold(blue);
            if (land)
            {
                var plan = roster.BeginMovement(red);
                Assert.That(plan.SetFlightAltitude(null), Is.True);
                Assert.That(plan.LockWaypoint(red.Position), Is.True);
                Assert.That(plan.LockDestination(), Is.True);
                Assert.That(plan.Confirm(red.Facing), Is.True);
            }
            else turn.Hold(red);
            return (turn, blue, red, roster);
        }

        private static (BattleTurn, UnitState, UnitState, UnitRoster, UnitState) SetupSplit(bool primaryAirborne = true)
        {
            var roster = new UnitRoster(ClearMap());
            var blue = PlaceAttacker(roster, 7, 0, new[] { "FLK3/2/1" }, "4");
            var red = PlaceVtol(roster, 2, primaryAirborne);
            var secondary = PlaceVtol(roster, 4, true);
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue,
                method: AttackMethod.MultipleAttackRolls, combatDie: () => 3);
            turn.RollInitiative();
            turn.Hold(blue);
            turn.Hold(red);
            turn.Hold(secondary);
            return (turn, blue, red, roster, secondary);
        }

        private static UnitState PlaceAttacker(UnitRoster roster, int skill, int hits, string[] codes, string damage)
        {
            var profile = new UnitProfile("blue", UnitKind.BattleMech, true, 0, skill, 2, 2,
                damage, damage, damage, 0, 12, 4, Array.ConvertAll(codes, code => new AbilityTag(code, "")));
            Assert.That(roster.TryPlace(new UnitDefinition("blue", "Blue", 12, profile), Team.Allied,
                Start, HexDirection.North, out var unit, new UnitReadout(profile, 12, 4, weapon: hits)), Is.True);
            return unit;
        }

        private static UnitState PlaceVtol(UnitRoster roster, int distance, bool airborne)
        {
            var profile = new UnitProfile("red", UnitKind.Vtol, true, 0, 4, 2, 2, "1", "1", "1", 0, 12, 4);
            Assert.That(roster.TryPlace(new UnitDefinition("red", "Red", 12, profile), Team.Enemy,
                new Hex(Start.Q, Start.R + distance), HexDirection.South, out var unit, altitude: airborne ? 2 : null), Is.True);
            return unit;
        }

        private static BattlefieldMap ClearMap() => BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
    }
}
