using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class AttackResolutionTests
    {
        [TestCase(AttackMethod.Standard, 1, 3)]
        [TestCase(AttackMethod.MultipleAttackRolls, 3, 2)]
        [TestCase(AttackMethod.DualFactor, 3, 2)]
        public void WeaponMethodsResolveExpectedDiceAndAggregateDamage(AttackMethod method, int count, int damage)
        {
            int[] dice = method == AttackMethod.DualFactor ? new[] { 6, 6, 2, 6 } : new[] { 6, 6, 1, 1, 6, 6 };
            var (turn, attacker, target) = Setup(method, dice);
            var preview = turn.PreviewAttack(attacker, target);
            Assert.That(preview.Number, Is.EqualTo(9));
            Assert.That(preview.MaximumDamage, Is.EqualTo(3));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.DeclareAttack(attacker, target), Is.False);
            Assert.That(turn.CombatResults, Is.Empty);
            Assert.That(turn.FinishCombatSide(attacker.Team), Is.True);
            var result = turn.CombatResults.Single();
            Assert.That(result.Rolls.Count, Is.EqualTo(count));
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            string calculations = string.Join("\n", result.Calculations);
            Assert.That(calculations, Does.Contain("base skill 10").And.Contain("attacker movement -1")
                .And.Contain("= 9.").And.Contain($"Resolved: {result.Hits}/{count} hits"));
            if (method == AttackMethod.DualFactor)
                Assert.That(calculations, Does.Contain("shared pilot die: 6")
                    .And.Contain("pilot 6 + point die 2 = 8 vs TN 9 → miss"));
            if (method == AttackMethod.MultipleAttackRolls)
                Assert.That(calculations, Does.Contain("Point 2 (Standard): 1+1 = 2 vs TN 9 → miss; raw contribution 0"));
            Assert.That(result.Checks, Is.EqualTo(CriticalTrigger.NaturalTwelve));
            Assert.That(result.ChecksAfterAllocation(1, 1), Is.EqualTo(CriticalTrigger.NaturalTwelve | CriticalTrigger.Structure));
            Assert.That(target.Readout.Armor, Is.Zero);
            Assert.That(target.Readout.Structure, Is.Zero);
            Assert.That(target.IsDestroyed, Is.False, "Lethal pending damage permits return fire.");
        }

        [Test]
        public void DetailedHistoryRecordsPreventedDamageAndKeepsTheOldEventPayload()
        {
            var (turn, attacker, target) = Setup(AttackMethod.Standard, new[] { 5, 5, 4 }, "0*", shield: true);
            var detail = new List<string>();
            var original = new List<string>();
            turn.DetailedHistoryLogged += (_, _, line) => { if (line != null) detail.Add(line); };
            turn.HistoryLogged += (line, _) => original.Add(line);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.FinishCombatSide(attacker.Team), Is.True);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.Zero);
            Assert.That(target.Readout.Armor, Is.EqualTo(1));
            Assert.That(string.Join("\n", detail), Does.Contain("d6 4 vs 4, passed")
                .And.Contain("SHLD damage −1: 1 → 0").And.Contain("5+5 = 10 vs TN 9 → hit"));
            Assert.That(original.Exists(line => line.Contains("SHLD damage −1")), Is.False);
        }

        [TestCase(AttackMethod.Standard, 1, 0)]
        [TestCase(AttackMethod.MultipleAttackRolls, 4, 1)]
        [TestCase(AttackMethod.DualFactor, 3, 0)]
        public void MinimalHitOnlyTriggersNaturalTwelveIfItDealsDamage(AttackMethod method, int minimal, int damage)
        {
            var (turn, attacker, target) = Setup(method, new[] { 6, 6, minimal }, "0*");
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(attacker.Team);
            var result = turn.CombatResults.Single();
            Assert.That(result.Hits, Is.EqualTo(1));
            Assert.That(result.MinimalDie, Is.EqualTo(minimal));
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            Assert.That(result.Checks, Is.EqualTo(damage == 0 ? CriticalTrigger.None : CriticalTrigger.NaturalTwelve));
        }

        [Test]
        public void ExactProbabilityAccountsForSharedDieAndEdgeNumbers()
        {
            var (turn, attacker, target) = Setup(AttackMethod.DualFactor, new int[0]);
            var p = turn.PreviewAttack(attacker, target);
            Assert.That(p.HitChance(AttackMethod.Standard), Is.EqualTo(10 / 36.0).Within(1e-12));
            Assert.That(p.HitChance(AttackMethod.MultipleAttackRolls), Is.EqualTo(1 - System.Math.Pow(26 / 36.0, 3)).Within(1e-12));
            int hits = 0;
            for (int pilot = 1; pilot <= 6; pilot++)
            for (int a = 1; a <= 6; a++)
            for (int b = 1; b <= 6; b++)
            for (int c = 1; c <= 6; c++)
                if (pilot + System.Math.Max(a, System.Math.Max(b, c)) >= p.Number) hits++;
            Assert.That(p.HitChance(AttackMethod.DualFactor), Is.EqualTo(hits / 1296.0).Within(1e-12));
            Assert.That(CombatGeometry.SuccessfulRolls(1), Is.EqualTo(36));
            Assert.That(CombatGeometry.SuccessfulRolls(12), Is.EqualTo(1));
            Assert.That(CombatGeometry.SuccessfulRolls(13), Is.Zero);
        }

        [TestCase(false, 2)]
        [TestCase(true, 3)]
        public void StandardAndMelRemainSingleRollWithMar(bool mel, int damage)
        {
            var (turn, attacker, target) = Setup(AttackMethod.MultipleAttackRolls, new[] { 6, 6 }, mel: mel);
            Assert.That(turn.DeclareMelee(attacker, target), Is.True);
            Assert.That(turn.DeclareAttack(attacker, target), Is.False);
            turn.FinishCombatSide(attacker.Team);
            var result = turn.CombatResults.Single();
            Assert.That(result.Method, Is.EqualTo(AttackMethod.Standard));
            Assert.That(result.Declaration.Physical.Value.Kind, Is.EqualTo(mel ? PhysicalAttackIntent.Mel : PhysicalAttackIntent.Standard));
            Assert.That(result.Rolls.Count, Is.EqualTo(1));
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
        }

        [TestCase(-1, true)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        public void MelUsesAdjacentHexContactWithOneLevelOfTolerance(int elevation, bool legal)
        {
            var (turn, attacker, target) = Setup(AttackMethod.Standard, new int[0], mel: true, targetElevation: elevation);
            Assert.That(turn.PreviewMelee(attacker, target, out _), Is.EqualTo(legal));
        }

        [Test]
        public void SeedReplaysDespiteRepeatedPreviewsAndBothSidesCanAttack()
        {
            var first = Setup(AttackMethod.DualFactor, null);
            var second = Setup(AttackMethod.DualFactor, null);
            for (int i = 0; i < 30; i++)
            {
                first.turn.PreviewAttack(first.attacker, first.target).HitChance(first.turn.Method);
                first.turn.PreviewMelee(first.attacker, first.target, out _);
            }
            foreach (var battle in new[] { first, second })
            {
                var actor = battle.turn.ActiveTeam == Team.Allied ? battle.attacker : battle.target;
                var other = actor == battle.attacker ? battle.target : battle.attacker;
                Assert.That(battle.turn.DeclareAttack(actor, other), Is.True);
                battle.turn.FinishCombatSide(actor.Team);
                Assert.That(battle.turn.DeclareAttack(other, actor), Is.True);
                battle.turn.FinishCombatSide(other.Team);
                Assert.That(battle.turn.CombatResults.Count, Is.EqualTo(2));
                Assert.That(actor.IsDestroyed || other.IsDestroyed, Is.False);
            }
            for (int i = 0; i < 2; i++)
                Assert.That(first.turn.CombatResults[i].Rolls.Select(r => (r.First, r.Second)),
                    Is.EqualTo(second.turn.CombatResults[i].Rolls.Select(r => (r.First, r.Second))));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void OnlyMarCanDeclareTwoTargetsWithPreRollAllocation(AttackMethod method)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 4, 2, 2, "3", "2", "1", 0, 1, 1);
            var def = new UnitDefinition("fixture", "Fixture", 12, profile);
            roster.TryPlace(def, Team.Allied, new Hex(4, 4), HexDirection.North, out var attacker);
            roster.TryPlace(def, Team.Enemy, new Hex(4, 6), HexDirection.South, out var primary);
            roster.TryPlace(def, Team.Enemy, new Hex(4, 9), HexDirection.South, out var secondary);
            int diceUsed = 0;
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue, method: method,
                combatDie: () => { diceUsed++; return 6; });
            turn.RollInitiative();
            turn.Hold(attacker);
            turn.Hold(primary);
            turn.Hold(secondary);
            Assert.That(turn.DeclareSplitAttack(attacker, primary, 2, secondary, 1), Is.False,
                "The secondary range rating is exhausted by the two assigned points.");
            var firstShot = new BattleTurn.SplitShot(primary, 1);
            var secondShot = new BattleTurn.SplitShot(secondary, 1);
            bool mar = method == AttackMethod.MultipleAttackRolls;
            Assert.That(turn.TryPreviewSplitAttack(attacker, firstShot, secondShot, out var first, out var second), Is.EqualTo(mar));
            Assert.That(turn.TryPreviewSplitAttack(attacker, firstShot, firstShot, out _, out _), Is.False);
            Assert.That(turn.TryPreviewSplitAttack(attacker, new BattleTurn.SplitShot(primary, 2), secondShot, out _, out _), Is.False);
            Assert.That(turn.DeclareSplitAttack(attacker, primary, 1, secondary, 1), Is.EqualTo(method == AttackMethod.MultipleAttackRolls));
            Assert.That(turn.TryPreviewSplitAttack(attacker, firstShot, secondShot, out _, out _), Is.False, "One declaration per activation.");
            Assert.That(turn.CombatResults, Is.Empty);
            Assert.That(diceUsed, Is.Zero, "Preview and declaration do not consume combat dice.");
            turn.FinishCombatSide(Team.Allied);
            if (method != AttackMethod.MultipleAttackRolls) { Assert.That(turn.CombatResults, Is.Empty); return; }
            Assert.That(turn.CombatResults.Select(result => result.TargetDamage), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(turn.CombatResults[1].Declaration.Weapon.Secondary, Is.EqualTo(1));
            Assert.That(turn.CombatResults[1].TargetNumber, Is.EqualTo(6));
            Assert.That(turn.CombatResults[0].TargetNumber, Is.EqualTo(first.Number));
            Assert.That(turn.CombatResults[1].TargetNumber, Is.EqualTo(second.Number));
        }

        [TestCase(AttackMethod.Standard, 3)]
        [TestCase(AttackMethod.MultipleAttackRolls, 1)]
        public void NarrowMissCanDamageCoverBuilding(AttackMethod method, int redirected)
        {
            var origin = new Hex(4, 4);
            var cover = origin.Neighbor(HexDirection.North);
            var position = cover.Neighbor(HexDirection.North);
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small,
                hex => new Tile("clear", 0, hex.Equals(cover) ? 1 : 0)));
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 7, 2, 2, "3", "3", "3", 0, 1, 1);
            var def = new UnitDefinition("fixture", "Fixture", 12, profile);
            roster.TryPlace(def, Team.Allied, origin, HexDirection.North, out var attacker);
            roster.TryPlace(def, Team.Enemy, position, HexDirection.South, out var target);
            var dice = new Queue<int>(new[] { 3, 3, 6, 6, 1, 1 });
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue, method: method, combatDie: dice.Dequeue);
            turn.RollInitiative();
            turn.Hold(attacker);
            turn.Hold(target);
            var preview = turn.PreviewAttack(attacker, target);
            Assert.That(preview.Number, Is.EqualTo(7));
            Assert.That(preview.CoverBuilding, Is.EqualTo(cover));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(attacker.Team);
            Assert.That(turn.CombatResults.Single().CoverBuildingDamage, Is.EqualTo(redirected));
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(method == AttackMethod.Standard ? 0 : 1));
        }

        [TestCase(3, true)]
        [TestCase(6, false)]
        public void PartiallySubmergedTargetGetsHullSaveEvenOnZeroDamageMinimalHit(int saveDie, bool breached)
        {
            var origin = new Hex(4, 4);
            var wet = origin.Neighbor(HexDirection.North);
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small,
                hex => hex.Equals(wet) ? new Tile("water", -1) : new Tile("clear", 0)));
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 5, 2, 2, "0*", "0*", "0*", 0, 1, 1);
            var def = new UnitDefinition("fixture", "Fixture", 12, profile);
            roster.TryPlace(def, Team.Allied, origin, HexDirection.North, out var attacker);
            roster.TryPlace(def, Team.Enemy, wet, HexDirection.South, out var target);
            var dice = new Queue<int>(new[] { 6, 6, 1, saveDie, saveDie });
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue, combatDie: dice.Dequeue);
            turn.RollInitiative();
            turn.Hold(attacker);
            turn.Hold(target);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(attacker.Team);
            var result = turn.CombatResults.Single();
            Assert.That(result.TargetDamage, Is.Zero);
            Assert.That(result.HullSave, Is.EqualTo((saveDie, saveDie)));
            Assert.That(result.Checks, Is.EqualTo(breached ? CriticalTrigger.HullBreach : CriticalTrigger.None));
        }

        [TestCase(AttackMethod.Standard, 2)]
        [TestCase(AttackMethod.MultipleAttackRolls, 2)]
        [TestCase(AttackMethod.DualFactor, 2)]
        public void RearBonusIncreasesPotentialBeforePointRolls(AttackMethod method, int damage)
        {
            var (turn, attacker, target) = Setup(method, new[] { 6, 6, 6, 6 }, "1", rear: true);
            var preview = turn.PreviewAttack(attacker, target);
            Assert.That(preview.RearBonus, Is.EqualTo(1));
            Assert.That(preview.MaximumDamage, Is.EqualTo(2));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(attacker.Team);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(damage));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MinimalDamageProbabilityIncludesCorrelatedRearPoint(bool rear)
        {
            var (turn, attacker, target) = Setup(AttackMethod.DualFactor, new int[0], "0*", rear: rear);
            var preview = turn.PreviewAttack(attacker, target);
            int successes = 0;
            for (int pilot = 1; pilot <= 6; pilot++)
            for (int rated = 1; rated <= 6; rated++)
            for (int bonus = 1; bonus <= 6; bonus++)
            for (int minimal = 1; minimal <= 6; minimal++)
                if ((pilot + rated >= preview.Number && minimal >= 4) || (rear && pilot + bonus >= preview.Number))
                    successes++;
            Assert.That(preview.DamageChance(AttackMethod.DualFactor), Is.EqualTo(successes / 1296.0).Within(1e-12));
            double p = preview.PointHitChance;
            Assert.That(preview.DamageChance(AttackMethod.MultipleAttackRolls),
                Is.EqualTo(1 - (1 - p/2) * (rear ? 1 - p : 1)).Within(1e-12));
            Assert.That(preview.DamageChance(AttackMethod.Standard), Is.EqualTo(rear ? p : p/2));
        }

        [Test]
        public void ProgressionKeepsMeleeOnlyUnitsAndStopsAtEnd()
        {
            var (turn, attacker, target) = Setup(AttackMethod.Standard, new[] { 6, 6 }, "0");
            Assert.That(turn.AdvanceExhaustedCombat(), Is.False);
            Assert.That(turn.DeclareMelee(attacker, target), Is.True);
            Assert.That(turn.AdvanceExhaustedCombat(), Is.True);
            Assert.That(turn.ActiveTeam, Is.EqualTo(target.Team));
            Assert.That(turn.CombatResults.Count, Is.EqualTo(1));
            Assert.That(turn.AdvanceExhaustedCombat(), Is.False);
            Assert.That(turn.SkipAttack(target), Is.True);
            Assert.That(turn.AdvanceExhaustedCombat(), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.End));
            Assert.That(turn.AdvanceExhaustedCombat(), Is.False);
        }

        [Test]
        public void ProgressionPassesBothSidesWithNoLegalAttack()
        {
            var (turn, _, _) = Setup(AttackMethod.Standard, new int[0], "0", targetElevation: 2);
            Assert.That(turn.AdvanceExhaustedCombat(), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.End));
            Assert.That(turn.CombatResults, Is.Empty);
        }

        private static (BattleTurn turn, UnitState attacker, UnitState target) Setup(
            AttackMethod method, int[] combatDice, string damage = "3", bool mel = false, bool rear = false,
            int targetElevation = 0, bool shield = false)
        {
            var origin = new Hex(4, 4);
            var destination = origin.Neighbor(HexDirection.North);
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small,
                hex => new Tile("clear", hex.Equals(destination) ? targetElevation : 0)));
            var profile = new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 10, 2, 2, damage, damage, damage,
                0, 1, 1, mel ? new[] { new AbilityTag("MEL", "") } : null);
            var definition = new UnitDefinition("fixture", "Fixture", 12, profile);
            roster.TryPlace(definition, Team.Allied, origin, HexDirection.North, out var attacker);
            var defender = shield ? new UnitDefinition("shield", "Shield", 12, new UnitProfile("shield", UnitKind.BattleMech,
                true, 0, 4, 2, 2, "1", "1", "1", 0, 1, 1, new[] { new AbilityTag("SHLD", "") })) : definition;
            roster.TryPlace(defender, Team.Enemy, destination, rear ? HexDirection.North : HexDirection.South, out var target);
            var turn = combatDice == null ? new BattleTurn(roster, 123u, method: method) :
                new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue,
                    method: method, combatDie: new Queue<int>(combatDice).Dequeue);
            turn.RollInitiative();
            turn.Hold(turn.ActiveTeam == Team.Allied ? attacker : target);
            turn.Hold(turn.ActiveTeam == Team.Allied ? attacker : target);
            return (turn, attacker, target);
        }
    }
}
