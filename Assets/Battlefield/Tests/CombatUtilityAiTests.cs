using System;
using System.Diagnostics;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CombatUtilityAiTests
    {
        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void UsesPreviewOddsAndSpreadsQueuedDamageWithoutRolling(AttackMethod method)
        {
            var roster = Roster();
            var lead = Place(roster, Team.Allied, 5, 7, damage: "2", skill: 2);
            var wing = Place(roster, Team.Allied, 6, 7, damage: "2", skill: 2);
            var fragile = Place(roster, Team.Enemy, 5, 9, health: (0, 1));
            var full = Place(roster, Team.Enemy, 6, 9, health: (6, 3));
            var turn = Begin(roster, method, () => throw new InvalidOperationException("Preview or declaration consumed combat RNG."));
            var policy = new CombatUtilityAi();
            var first = policy.Choose(turn, lead, MovementPersonality.Balanced, true, out var log);
            var repeat = policy.Choose(turn, lead, MovementPersonality.Balanced, false, out _);
            Assert.That(first.Target, Is.SameAs(fragile));
            Assert.That(repeat.Target, Is.SameAs(first.Target));
            Assert.That(repeat.Mode, Is.EqualTo(first.Mode));
            var preview = turn.PreviewAttack(lead, fragile);
            Assert.That(first.ExpectedDamage, Is.EqualTo(preview.Outcome(method).ExpectedDamage).Within(1e-9));
            Assert.That(first.DestructionGain, Is.EqualTo(preview.DamageChance(method)).Within(1e-9));
            Assert.That(first.UsefulDamage, Is.EqualTo(first.DestructionGain).Within(1e-9));
            Assert.That(log, Does.Contain("Alternatives:").And.Contain("assigned").And.Contain(" ms"));
            Assert.That(first.Commit(turn, lead), Is.True);
            Assert.That(first.Commit(turn, lead), Is.False);
            Assert.That(fragile.Readout.Structure, Is.EqualTo(1));
            Assert.That(turn.CombatResults, Is.Empty);
            var second = policy.Choose(turn, wing, MovementPersonality.Balanced, true, out var nextLog);
            Assert.That(second.Target, Is.SameAs(full));
            Assert.That(nextLog, Does.Contain("Alternatives:"));
            Assert.That(second.Commit(turn, wing), Is.True);
            Assert.That(turn.CombatResults, Is.Empty);
        }

        [Test]
        public void RevealedTargetsOnlyAndPassWhenNoWorthwhileAttack()
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7);
            var target = Place(roster, Team.Enemy, 5, 9);
            var behind = Place(roster, Team.Enemy, 5, 4, facing: HexDirection.North);
            var turn = Begin(roster);
            var policy = new CombatUtilityAi();
            Assert.That(turn.PreviewAttack(actor, behind).Legal, Is.False);
            Assert.That(policy.Choose(turn, actor, MovementPersonality.Balanced, false, out _, unit => unit != target).Target, Is.Null);
            Assert.That(policy.Choose(turn, actor, MovementPersonality.Balanced, false, out _).Target, Is.SameAs(target));
            var pass = new CombatUtilityAi(new CombatAiWeights { passThreshold = 100 });
            var decision = pass.Choose(turn, actor, MovementPersonality.Defensive, true, out var log);
            Assert.That(decision.Target, Is.Null);
            Assert.That(log, Does.Contain("Pass"));
            Assert.That(decision.Commit(turn, actor), Is.True);
            Assert.That(turn.IsCombatAttacker(actor), Is.False);
        }

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void TwoPointDestructionUsesJointHitProbability(AttackMethod method)
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7);
            var target = Place(roster, Team.Enemy, 5, 9, health: (1, 1));
            var turn = Begin(roster, method);
            var preview = turn.PreviewAttack(actor, target);
            double independent = Math.Pow(preview.PointHitChance, 2);
            double shared = 0;
            for (int die = 1; die <= 6; die++)
                shared += Math.Pow(Math.Clamp(7 + die - preview.Number, 0, 6) / 6.0, 2) / 6;
            Assert.That(shared, Is.GreaterThan(independent));
            var order = new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Balanced, false, out _);
            Assert.That(order.Target, Is.SameAs(target));
            Assert.That(order.DestructionGain, Is.EqualTo(method == AttackMethod.DualFactor ? shared : independent).Within(1e-9));
        }

        [Test]
        public void SelectsLegalTurretWhenDirectFireCannotBear()
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7, ability: "TUR(2/2/1)");
            var target = Place(roster, Team.Enemy, 5, 4, facing: HexDirection.North);
            var turn = Begin(roster);
            Assert.That(turn.PreviewAttack(actor, target).Legal, Is.False);
            var order = new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Balanced, false, out _);
            Assert.That(order.Target, Is.SameAs(target));
            Assert.That(order.Mode, Is.EqualTo(WeaponMode.Turret));
            Assert.That(order.Commit(turn, actor), Is.True);
        }

        [Test]
        public void UsesPhysicalSingleRollAndPreservesSimultaneousDestruction()
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7, damage: "0", health: (0, 1));
            var rival = Place(roster, Team.Enemy, 5, 8, damage: "0", health: (0, 1));
            var turn = Begin(roster, AttackMethod.DualFactor, () => 6);
            var policy = new CombatUtilityAi();
            var first = policy.Choose(turn, actor, MovementPersonality.Aggressive, false, out _);
            Assert.That(first.Physical, Is.EqualTo(PhysicalAttackIntent.Standard));
            Assert.That(first.Commit(turn, actor), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(rival.IsDestroyed, Is.False);
            Assert.That(turn.IsCombatAttacker(rival), Is.True);
            var reply = policy.Choose(turn, rival, MovementPersonality.Defensive, false, out _);
            Assert.That(reply.Target, Is.SameAs(actor));
            Assert.That(reply.Commit(turn, rival), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.CombatResults.Count, Is.EqualTo(2));
            Assert.That(turn.CombatResults[0].Rolls.Count, Is.EqualTo(1));
            Assert.That(actor.IsDestroyed || rival.IsDestroyed, Is.False);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(actor.IsDestroyed && rival.IsDestroyed, Is.True);
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void BenchmarkEightyUnitCombat(AttackMethod method)
        {
            var roster = Roster(MapSize.Large);
            for (int column = 1; column <= 40; column++)
            {
                int row = 5 + column % 2;
                Place(roster, Team.Allied, column, row, ability: column % 3 == 0 ? "LRM3/3/2" : null, damage: "4");
                Place(roster, Team.Enemy, column, row + 4, health: column % 4 == 0 ? (0, 2) : (5, 4));
            }
            var turn = Begin(roster, method);
            var policy = new CombatUtilityAi();
            policy.Choose(turn, CombatUtilityAi.NextAttacker(turn, Team.Allied), MovementPersonality.Balanced, false, out _);
            var times = new double[40];
            int attacks = 0;
            var clock = new Stopwatch();
            for (int i = 0; i < times.Length; i++)
            {
                var actor = CombatUtilityAi.NextAttacker(turn, Team.Allied);
                clock.Restart();
                var attack = policy.Choose(turn, actor, MovementPersonality.Balanced, false, out _);
                clock.Stop();
                times[i] = clock.Elapsed.TotalMilliseconds;
                Assert.That(attack.Commit(turn, actor), Is.True);
                if (attack.Target != null) attacks++;
            }
            Assert.That(CombatUtilityAi.NextAttacker(turn, Team.Allied), Is.Null);
            Assert.That(attacks, Is.GreaterThan(0));
            Array.Sort(times);
            TestContext.WriteLine(FormattableString.Invariant(
                $"AI 80 units / 816 hexes {method}: {attacks}/40 declarations, median {(times[19] + times[20]) / 2:F2} ms, worst {times[^1]:F2} ms"));
        }

        private static UnitRoster Roster(MapSize size = MapSize.Small) =>
            new(BattlefieldMap.Create(size, _ => new Tile("clear", 0)));

        private static UnitState Place(UnitRoster roster, Team team, int column, int row, string damage = "2",
            int skill = 4, (int Armor, int Structure)? health = null, string ability = null, HexDirection? facing = null)
        {
            var abilities = ability == null ? null : new[] { new AbilityTag(ability, "") };
            var profile = new UnitProfile("AIC", UnitKind.BattleMech, true, 0, skill, 2, 2, damage, damage, damage, 0, 6, 4, abilities);
            var definition = new UnitDefinition($"unit-{column}-{row}", $"Unit {column}-{row}", 10, profile);
            Assert.That(roster.TryPlace(definition, team, Hex.FromOffset(column, row),
                facing ?? (team == Team.Allied ? HexDirection.North : HexDirection.South), out var unit,
                durabilityOverride: health), Is.True);
            return unit;
        }

        private static BattleTurn Begin(UnitRoster roster, AttackMethod method = AttackMethod.Standard, Func<int> dice = null)
        {
            var initiative = new System.Collections.Generic.Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiative.Dequeue, method: method, combatDie: dice,
                optionalRules: OptionalBattleRules.None, battlefieldSupport: false);
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement)
            {
                var unit = MovementUtilityAi.NextMover(roster, turn.ActiveTeam.Value);
                Assert.That(unit, Is.Not.Null);
                Assert.That(turn.Hold(unit), Is.True);
            }
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Allied));
            return turn;
        }
    }
}
