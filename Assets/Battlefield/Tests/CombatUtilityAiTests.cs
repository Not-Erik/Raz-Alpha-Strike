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
        public void FinishingFireUsesLegalOverheatAndExactPreviewOdds(AttackMethod method)
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7, skill: 2, overheat: 2);
            var target = Place(roster, Team.Enemy, 5, 9, health: (1, 3));
            int rolls = 0;
            var turn = Begin(roster, method, () => { rolls++; return 6; });
            var ai = new CombatUtilityAi();
            var order = ai.Choose(turn, actor, MovementPersonality.Aggressive, true, out var log);
            Assert.That(order.Target, Is.SameAs(target));
            Assert.That(order.Overheat, Is.EqualTo(2));
            var forecast = turn.PreviewAttack(actor, target, 2);
            Assert.That(order.ExpectedDamage, Is.EqualTo(forecast.Outcome(method).ExpectedDamage).Within(1e-9));
            Assert.That(log, Does.Contain("OV 0:").And.Contain("OV 1:").And.Contain("OV 2:").And.Contain("shutdown"));
            Assert.That(actor.Readout.Heat, Is.EqualTo(HeatStage.Cool));
            Assert.That(order.Commit(turn, actor), Is.True);
            Assert.That(rolls, Is.Zero);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults[0].Declaration.Overheat, Is.EqualTo(2));
        }

        [Test]
        public void ShutdownTradeoffDistinguishesPersonalitiesWithoutChangingTheRules()
        {
            var roster = Roster();
            var actor = Place(roster, Team.Allied, 5, 7, skill: 2, heat: HeatStage.Two, overheat: 2);
            Place(roster, Team.Enemy, 5, 9, health: (1, 3));
            var turn = Begin(roster);
            var ai = new CombatUtilityAi();
            var aggressive = ai.Choose(turn, actor, MovementPersonality.Aggressive, true, out var log);
            var balanced = ai.Choose(turn, actor, MovementPersonality.Balanced, false, out _);
            var defensive = ai.Choose(turn, actor, MovementPersonality.Defensive, false, out _);
            Assert.That(aggressive.Overheat, Is.EqualTo(2));
            Assert.That(balanced.Overheat, Is.InRange(defensive.Overheat, aggressive.Overheat));
            Assert.That(defensive.Overheat, Is.LessThan(aggressive.Overheat));
            Assert.That(log, Does.Contain("shutdown 100"));
            Assert.That(aggressive.Commit(turn, actor), Is.True);
            Assert.That(actor.Readout.Heat, Is.EqualTo(HeatStage.Two));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HotUnitCoolsRatherThanTakingALowValueShot(bool shutdown)
        {
            var roster = Roster();
            var heat = shutdown ? HeatStage.Shutdown : HeatStage.Three;
            var actor = Place(roster, Team.Allied, 5, 4, skill: 6, heat: heat, overheat: 2);
            var enemy = Place(roster, Team.Enemy, 5, 11);
            var turn = Begin(roster);
            if (shutdown)
                Assert.That(CombatUtilityAi.NextAttacker(turn, Team.Allied), Is.Null);
            else
            {
                Assert.That(turn.PreviewAttack(actor, enemy).Legal, Is.True);
                var order = new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Defensive, true, out var log);
                Assert.That(order.Target, Is.Null);
                Assert.That(log, Does.Contain("Pass/melee cooling: heat 0"));
                Assert.That(order.Commit(turn, actor), Is.True);
            }
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.SkipAttack(enemy), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(actor.Readout.Heat, Is.EqualTo(HeatStage.Cool));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HeatForecastUsesEngineWaterAndEndTimingEvenOnAMiss(bool water)
        {
            var position = Hex.FromOffset(5, 7);
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(position) && water
                ? new Tile("water", -1) : new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var actor = Place(roster, Team.Allied, 5, 7, skill: 5, heat: HeatStage.Two, overheat: 2, engine: 1);
            var enemy = Place(roster, Team.Enemy, 5, 9, health: (6, 4));
            var turn = Begin(roster, dice: () => 1);
            var expectedHeat = water ? HeatStage.Three : HeatStage.Shutdown;
            new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Balanced, true, out var log);
            Assert.That(log, Does.Contain($"OV 1: heat {(int)expectedHeat} before external HT"));
            Assert.That(turn.DeclareAttack(actor, enemy, 1), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults[0].TargetDamage, Is.Zero);
            Assert.That(turn.SkipAttack(enemy), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(actor.Readout.Heat, Is.EqualTo(expectedHeat));
        }

        [Test]
        public void LongRangeCannotUseOverheatWithoutOvl()
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0),
                new BattlefieldEnvironment(true, temperature: BattlefieldTemperature.Hot)));
            var actor = Place(roster, Team.Allied, 5, 1, skill: 2, overheat: 2, heat: HeatStage.Two);
            var enemy = Place(roster, Team.Enemy, 5, 15);
            var turn = Begin(roster);
            var preview = turn.PreviewAttack(actor, enemy);
            Assert.That(preview.Legal, Is.True);
            Assert.That(preview.Range, Is.EqualTo(WeaponRange.Long));
            Assert.That(turn.MaxOverheat(actor, preview), Is.Zero);
            Assert.That(new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Aggressive, true, out var log).Overheat, Is.Zero);
            Assert.That(log, Does.Not.Contain("OV 1:"));
        }

        [Test]
        public void HotFireForecastAddsTheTemperatureSurcharge()
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0),
                new BattlefieldEnvironment(true, temperature: BattlefieldTemperature.Hot)));
            var actor = Place(roster, Team.Allied, 5, 7, skill: 2, overheat: 2, heat: HeatStage.Two);
            Place(roster, Team.Enemy, 5, 9);
            var turn = Begin(roster);
            new CombatUtilityAi().Choose(turn, actor, MovementPersonality.Balanced, true, out var log);
            Assert.That(log, Does.Contain("OV 1: heat 4 before external HT"));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void IncomingHtForecastAddsProbabilityWithoutReadingCombatRolls(AttackMethod method)
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var actor = Place(roster, Team.Allied, 5, 7, heat: HeatStage.Three, overheat: 2);
            var enemy = Place(roster, Team.Enemy, 5, 9, ability: "HT1/1/0");
            var turn = Begin(roster, method, () => throw new InvalidOperationException("Heat forecast consumed combat RNG."));
            var preview = CombatGeometry.Preview(map, enemy, actor);
            var ai = new CombatUtilityAi();
            ai.Choose(turn, actor, MovementPersonality.Balanced, true, out var log);
            var chance = FormattableString.Invariant($"shutdown {preview.PointHitChance:P0}");
            Assert.That(log, Does.Match($"OV 0: heat 3 before external HT, mean [0-9.]+, {chance}"));
            Assert.That(ai.Choose(turn, actor, MovementPersonality.Balanced, true, out _, _ => false).Target, Is.Null);
            Assert.That(actor.Readout.Heat, Is.EqualTo(HeatStage.Three));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void BenchmarkEightyUnitCombat(AttackMethod method)
            => TestContext.WriteLine(BenchmarkCombat(80, method, false));

        [TestCase(24, AttackMethod.Standard)]
        [TestCase(48, AttackMethod.Standard)]
        [TestCase(80, AttackMethod.Standard)]
        [TestCase(24, AttackMethod.MultipleAttackRolls)]
        [TestCase(48, AttackMethod.MultipleAttackRolls)]
        [TestCase(80, AttackMethod.MultipleAttackRolls)]
        [TestCase(24, AttackMethod.DualFactor)]
        [TestCase(48, AttackMethod.DualFactor)]
        [TestCase(80, AttackMethod.DualFactor)]
        public void BenchmarkOverheatDecisions(int count, AttackMethod method)
            => TestContext.WriteLine(BenchmarkCombat(count, method, true));

        private static string BenchmarkCombat(int count, AttackMethod method, bool overheat)
        {
            var roster = Roster(MapSize.Large);
            int side = count / 2;
            for (int column = 1; column <= side; column++)
            {
                int row = 5 + column % 2;
                Place(roster, Team.Allied, column, row, ability: column % 3 == 0 ? "LRM3/3/2" : null, damage: "4",
                    overheat: overheat ? 2 : 0, heat: overheat ? (HeatStage)(column % 4) : HeatStage.Cool);
                Place(roster, Team.Enemy, column, row + 4, health: column % 4 == 0 ? (0, 2) : (5, 4),
                    ability: overheat && column % 5 == 0 ? "HT1/1/0" : null);
            }
            var turn = Begin(roster, method);
            var policy = new CombatUtilityAi();
            policy.Choose(turn, CombatUtilityAi.NextAttacker(turn, Team.Allied), MovementPersonality.Balanced, false, out _);
            var times = new double[side];
            int attacks = 0, hotShots = 0;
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
                if (attack.Overheat > 0) hotShots++;
            }
            Assert.That(CombatUtilityAi.NextAttacker(turn, Team.Allied), Is.Null);
            Assert.That(attacks, Is.GreaterThan(0));
            Array.Sort(times);
            return FormattableString.Invariant(
                $"AI combat {count} units / 816 hexes {method}, OV workload {overheat}: {attacks}/{side} declarations, {hotShots} with OV, median {(times[side / 2 - 1] + times[side / 2]) / 2:F2} ms, worst {times[^1]:F2} ms");
        }

        private static UnitRoster Roster(MapSize size = MapSize.Small) =>
            new(BattlefieldMap.Create(size, _ => new Tile("clear", 0)));

        private static UnitState Place(UnitRoster roster, Team team, int column, int row, string damage = "2",
            int skill = 4, (int Armor, int Structure)? health = null, string ability = null, HexDirection? facing = null,
            HeatStage heat = HeatStage.Cool, int overheat = 0, int engine = 0)
        {
            var abilities = ability == null ? null : new[] { new AbilityTag(ability, "") };
            var profile = new UnitProfile("AIC", UnitKind.BattleMech, true, 0, skill, 2, 2, damage, damage, damage, overheat, 6, 4, abilities);
            var definition = new UnitDefinition($"unit-{column}-{row}", $"Unit {column}-{row}", 10, profile);
            Assert.That(roster.TryPlace(definition, team, Hex.FromOffset(column, row),
                facing ?? (team == Team.Allied ? HexDirection.North : HexDirection.South), out var unit,
                snapshot: new UnitReadout(profile, health?.Armor ?? profile.Armor, health?.Structure ?? profile.Structure, heat, engine),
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
