using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class BattleDamageTests
    {
        [Test]
        public void PresentationReceivesAllocatedDamageAndNoEventForAMiss()
        {
            var (_, turn, blue, red) = Setup(3, new[] { 5, 5, 1, 1 });
            var events = new List<(UnitState, int, int)>();
            turn.DamageAllocated += (unit, armor, structure) => events.Add((unit, armor, structure));
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            Assert.That(events, Is.EqualTo(new[] { (red, 3, 1) }));
        }

        [Test]
        public void LethalDamageAllowsReturnFireAndEndRemovesBothUnits()
        {
            var (roster, turn, blue, red) = Setup(1, new[] { 5, 5, 5, 5 });
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.Readout.Structure, Is.Zero);
            Assert.That(red.IsDestroyed, Is.False);
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            var removed = new List<UnitState>();
            turn.UnitDestroyed += removed.Add;
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(removed, Is.EquivalentTo(new[] { blue, red }));
            Assert.That(roster.TryGet(red.Position, out _), Is.False);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Draw));
            Assert.That(turn.AdvanceEnd(), Is.False);
        }

        [TestCase(null, true, 0)]
        [TestCase("CASE", false, 3)]
        [TestCase("CASEII", false, 4)]
        [TestCase("ENE", false, 4)]
        public void AmmoCriticalRespectsProtection(string tag, bool destroyed, int armor)
        {
            var (_, turn, blue, red) = Setup(8, new[] { 6, 6 }, tag, critical: () => 1);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.Readout.Armor, Is.EqualTo(4));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.IsDestroyed, Is.EqualTo(destroyed));
            Assert.That(red.Readout.Armor, Is.EqualTo(armor));
        }

        [Test]
        public void NaturalTwelveAndBarStackTwoEngineHitsAtEnd()
        {
            var critical = new Queue<int>(new[] { 1, 2, 1, 2 });
            var (_, turn, blue, red) = Setup(8, new[] { 6, 6 }, "BAR", critical.Dequeue);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.Readout.Received(CriticalKind.Engine), Is.Zero);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.Readout.Received(CriticalKind.Engine), Is.EqualTo(2));
            Assert.That(red.IsDestroyed, Is.True);
            turn.AdvanceEnd();
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.AlliedVictory));
        }

        [Test]
        public void NewEngineHitAddsHeatIfTheUnitAlreadyFired()
        {
            var critical = new Queue<int>(new[] { 1, 2 });
            var (_, turn, blue, red) = Setup(8, new[] { 6, 6, 1, 1 }, critical: critical.Dequeue);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.Readout.Received(CriticalKind.Engine), Is.EqualTo(1));
            turn.AdvanceEnd();
            Assert.That(red.Readout.Heat, Is.EqualTo(HeatStage.One));
        }

        [TestCase(4, CriticalKind.FireControl)]
        [TestCase(6, CriticalKind.Weapon)]
        [TestCase(7, CriticalKind.Movement)]
        public void CriticalPenaltiesStartInEndAndChangeEffectiveStats(int roll, CriticalKind kind)
        {
            var critical = new Queue<int>(new[] { 2, roll - 2 });
            var (roster, turn, blue, red) = Setup(8, new[] { 6, 6 }, critical: critical.Dequeue);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.Readout.Received(kind), Is.Zero);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.Readout.Received(kind), Is.EqualTo(1));
            if (kind == CriticalKind.Weapon) Assert.That(red.WeaponDamage(WeaponRange.Short).Points, Is.EqualTo(3));
            if (kind == CriticalKind.Movement)
            {
                Assert.That(red.GroundMove, Is.EqualTo(6));
                Assert.That(red.JumpMove, Is.EqualTo(6));
                Assert.That(red.GroundTmm, Is.EqualTo(1));
            }
            if (kind == CriticalKind.FireControl)
                Assert.That(CombatGeometry.Preview(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)), red, blue).Attacker,
                    Is.EqualTo(1), "Standstill −1 plus fire-control +2.");
        }

        [TestCase("IF2", 0, 1, 4)]
        [TestCase("HT1/-/-", 0, 1, 4)]
        [TestCase("TUR(2/2/-)", 0, 1, 4)]
        [TestCase("ART-LT1", 0, 1, 4)]
        [TestCase("IF2", 2, 3, 4)] // An effective 0* remains a damage value until the next hit.
        [TestCase("IF2", 3, 3, 3)]
        [TestCase("TAG", 0, 0, 3)]
        public void WeaponCriticalChecksEffectiveSpecialWeaponDamage(string ability, int previousHits, int hits, int armor)
        {
            var (_, turn, blue, red) = Setup(8, new[] { 6, 6 }, critical: () => 3,
                defenderAbility: ability, defenderWeaponHits: previousHits);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(red.Readout.Received(CriticalKind.Weapon), Is.EqualTo(previousHits));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(red.Readout.Received(CriticalKind.Weapon), Is.EqualTo(hits));
            Assert.That(red.Readout.Armor, Is.EqualTo(armor));
        }

        [TestCase(AttackMethod.Standard, 1)]
        [TestCase(AttackMethod.MultipleAttackRolls, 6)]
        [TestCase(AttackMethod.DualFactor, 6)]
        public void OverheatAddsDamagePotentialAndHeatEvenOnMiss(AttackMethod method, int rolls)
        {
            var (_, turn, blue, red) = Setup(15, Enumerable.Repeat(1, 14).ToArray(), method: method);
            Assert.That(turn.PreviewAttack(blue, red, 2).MaximumDamage, Is.EqualTo(6));
            Assert.That(turn.DeclareAttack(blue, red, 3), Is.False);
            Assert.That(turn.DeclareAttack(blue, red, 2), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].Rolls.Count, Is.EqualTo(rolls));
            Assert.That(turn.CombatResults[0].TargetDamage, Is.Zero);
            Assert.That(blue.Readout.Heat, Is.EqualTo(HeatStage.Cool));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(blue.Readout.Heat, Is.EqualTo(HeatStage.Two));
            Assert.That(blue.GroundMove, Is.EqualTo(8));
            Assert.That(blue.GroundTmm, Is.EqualTo(1));
            Assert.That(blue.JumpMove, Is.EqualTo(12));
            Assert.That(blue.JumpTmm, Is.EqualTo(2));
        }

        [Test]
        public void HeatFourShutsDownForNextTurnThenRestarts()
        {
            var (_, turn, blue, red) = Setup(15, new[] { 5, 5 }, heat: HeatStage.Two);
            Assert.That(turn.DeclareAttack(blue, red, 2), Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(turn.CombatResults[0].TargetDamage, Is.EqualTo(6));
            Assert.That(blue.Readout.Heat, Is.EqualTo(HeatStage.Shutdown));
            turn.AdvanceEnd();
            turn.RollInitiative();
            Assert.That(turn.CanMove(blue), Is.False);
            Assert.That(turn.Hold(red), Is.True);
            Assert.That(turn.IsCombatAttacker(blue), Is.False);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(blue.Readout.Heat, Is.EqualTo(HeatStage.Cool));
        }

        private static (UnitRoster, BattleTurn, UnitState, UnitState) Setup(int armor, int[] dice,
            string tag = null, Func<int> critical = null, AttackMethod method = AttackMethod.Standard, HeatStage heat = HeatStage.Cool,
            string defenderAbility = null, int defenderWeaponHits = 0)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 5, 2, 2, "4", "4", "4",
                0, armor, 2, tag == null ? null : new[] { new AbilityTag(tag, "") });
            var def = new UnitDefinition("fixture", "Fixture", 12, profile, 12);
            var origin = new Hex(4, 4);
            roster.TryPlace(def, Team.Allied, origin, HexDirection.North, out var blue,
                new UnitReadout(profile, armor, 2, heat), overheatOverride: 2);
            var defender = def;
            if (defenderAbility != null)
            {
                var targetProfile = new UnitProfile("target", UnitKind.BattleMech, true, 0, 5, 2, 2, "0", "0", "0",
                    0, armor, 2, new[] { new AbilityTag(defenderAbility, "") });
                defender = new UnitDefinition("target", "Target", 12, targetProfile);
            }
            roster.TryPlace(defender, Team.Enemy, origin.Neighbor(HexDirection.North), HexDirection.South, out var red,
                new UnitReadout(defender.Profile, armor, 2, weapon: defenderWeaponHits));
            var initiatives = new Queue<int>(new[] { 1, 1, 6, 6, 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiatives.Dequeue, method: method,
                combatDie: new Queue<int>(dice).Dequeue, criticalDie: critical ?? (() => 2));
            turn.RollInitiative();
            turn.Hold(blue);
            turn.Hold(red);
            return (roster, turn, blue, red);
        }
    }
}
