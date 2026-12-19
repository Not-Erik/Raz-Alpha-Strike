using System;
using System.Diagnostics;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CombinedArmsAiTests
    {
        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void PaintUsesLegalSpotterAndDoesNotRollUntilCommit(AttackMethod method)
        {
            var roster = Board();
            var observer = Place(roster, Team.Allied, 5, 7, "TAG", "PRB");
            var shooter = Place(roster, Team.Allied, 6, 6, "IF3", "LRM3/3/3", ammo: SpecialMunitions.SemiGuided);
            var target = Place(roster, Team.Enemy, 5, 11);
            int rolls = 0;
            var turn = Begin(roster, method, () => { rolls++; return 6; });
            ReachCombat(roster, turn);
            var policy = new CombinedArmsAi();
            var order = policy.ChooseSupport(turn, observer, MovementPersonality.Balanced, true, out var log);
            var repeat = policy.ChooseSupport(turn, observer, MovementPersonality.Balanced, false, out _);
            Assert.That(order.Kind, Is.EqualTo(CombinedArmsAi.SupportKind.Tag));
            Assert.That(order.Target, Is.SameAs(target));
            Assert.That(repeat.Target, Is.SameAs(target));
            Assert.That(log, Does.Contain("ms"));
            Assert.That(rolls, Is.Zero);
            Assert.That(order.Commit(turn), Is.True);
            Assert.That(order.Commit(turn), Is.False);
            Assert.That(rolls, Is.EqualTo(2));
            Assert.That(turn.TagResult(observer, target), Is.True);
            var attack = turn.PreviewAttack(shooter, target, 0, mode: WeaponMode.SemiGuidedIndirect);
            Assert.That(attack.Spotter, Is.SameAs(observer));
            Assert.That(attack.AmmunitionTolerance, Is.EqualTo(2));
        }

        [Test]
        public void ArtyForecastPenalizesFriendlyUnitsInBlast()
        {
            var safe = Scenario(false);
            var unsafeShot = Scenario(true);
            Assert.That(safe.Kind, Is.EqualTo(CombinedArmsAi.SupportKind.Artillery));
            Assert.That(unsafeShot.Kind, Is.EqualTo(CombinedArmsAi.SupportKind.None));

            CombinedArmsAi.SupportOrder Scenario(bool friendInBlast)
            {
                var roster = Board();
                var gun = Place(roster, Team.Allied, 5, 5, "ART-LTC1");
                Place(roster, Team.Enemy, 5, 9);
                Place(roster, Team.Allied, 5, friendInBlast ? 10 : 4);
                var turn = Begin(roster);
                ReachCombat(roster, turn);
                var ai = new CombinedArmsAi();
                return ai.ChooseSupport(turn, gun, MovementPersonality.Defensive, false, out _);
            }
        }

        [Test]
        public void DelayedHomingUsesFreshTagAndAuthoritativeGuidance()
        {
            var roster = Board(MapSize.Standard);
            var gun = Place(roster, Team.Allied, 2, 8, "ART-AIS1");
            var observer = Place(roster, Team.Allied, 23, 8, "LTAG");
            var target = Place(roster, Team.Enemy, 25, 9);
            var turn = Begin(roster, combat: () => 6);
            ReachCombat(roster, turn);
            Assert.That(turn.DeclareArtillery(gun, 0, target.Position, homing: true), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied) && turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd() && turn.AdvanceEnd() && turn.AdvanceEnd() && turn.RollInitiative(), Is.True);
            ReachCombat(roster, turn);
            var ai = new CombinedArmsAi();
            Assert.That(ai.ChooseHoming(turn, Team.Allied).Kind, Is.EqualTo(CombinedArmsAi.SupportKind.None));
            var tag = ai.ChooseSupport(turn, observer, MovementPersonality.Balanced, false, out _, designationOnly: true);
            Assert.That(tag.Target, Is.SameAs(target));
            Assert.That(tag.Commit(turn), Is.True);
            var guidance = ai.ChooseHoming(turn, Team.Allied);
            Assert.That(guidance.Target, Is.SameAs(target));
            Assert.That(guidance.Commit(turn), Is.True);
            Assert.That(guidance.Commit(turn), Is.False);
        }

        [Test]
        public void QuietStealthEmitterSwitchesOnlyDuringEnd()
        {
            var roster = Board();
            var emitter = Place(roster, Team.Allied, 1, 2, "STL", "AECM");
            Place(roster, Team.Enemy, 15, 16);
            int roll = 0;
            var turn = new BattleTurn(roster, () => roll++ < 2 ? 1 : 6, battlefieldSupport: false,
                optionalRules: OptionalBattleRules.ActiveStealth);
            turn.RollInitiative();
            var ai = new CombinedArmsAi();
            Assert.That(emitter.StealthActive, Is.True);
            Assert.That(ai.TryElectronicMode(turn, emitter, false, out _), Is.False);
            ReachCombat(roster, turn);
            Assert.That(turn.FinishCombatSide(Team.Allied) && turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd() && turn.AdvanceEnd(), Is.True);
            Assert.That(ai.TryElectronicMode(turn, emitter, true, out var log), Is.True);
            Assert.That(emitter.StealthActive, Is.False);
            Assert.That(ElectronicRules.SuiteCount(emitter), Is.EqualTo(2));
            Assert.That(log, Does.Contain("active STL False"));
            Assert.That(ai.TryElectronicMode(turn, emitter, false, out _), Is.False);
        }

        [Test]
        public void ChargeRequiresCompletedTargetAndDoesNotConsumePreviewRng()
        {
            var roster = Board();
            var target = Place(roster, Team.Enemy, 5, 10);
            var attacker = Place(roster, Team.Allied, 5, 7, damage: "0");
            var turn = Begin(roster, enemyFirst: true);
            Assert.That(turn.Hold(target), Is.True);
            var ai = new MovementUtilityAi(special: new CombinedArmsWeights { physicalRisk = 0, physicalMargin = 0 });
            var order = ai.Choose(roster, attacker, MovementPersonality.Aggressive, false, out _);
            Assert.That(order.Contact, Is.SameAs(target));
            Assert.That(order.Plan.Mode, Is.EqualTo(MovementMode.Ground));
            Assert.That(order.Plan.CommitAttackApproach(order.Approach, target), Is.True);
            Assert.That(attacker.Position.Distance(target.Position), Is.EqualTo(1));
            Assert.That(attacker.MovementAttackIntent, Is.EqualTo(PhysicalAttackIntent.Charge));
            Assert.That(order.Plan.CommitAttackApproach(order.Approach, target), Is.False);
        }

        [Test]
        public void PassengerBoardsBeforeCarrierAndUsesInternalVtolCapacity()
        {
            var roster = Board();
            var carrier = Place(roster, Team.Allied, 5, 5, "IT4", kind: UnitKind.Vtol,
                motive: GroundMotive.Vtol, move: 16);
            var troop = Place(roster, Team.Allied, 5, 6, "CAR4", "XMEC", kind: UnitKind.BattleArmor,
                motive: GroundMotive.Foot, move: 0, jump: 6, damage: "0");
            Place(roster, Team.Enemy, 13, 14);
            var turn = Begin(roster);
            Assert.That(MovementUtilityAi.NextMover(roster, Team.Allied), Is.SameAs(troop));
            var order = new MovementUtilityAi().Choose(roster, troop, MovementPersonality.Balanced, false, out _);
            Assert.That(order.Carrier, Is.SameAs(carrier));
            Assert.That(order.Bay, Is.EqualTo(TransportBay.Infantry));
            Assert.That(turn.Embark(order.Plan, carrier, order.Bay), Is.True);
            Assert.That(carrier.UsedInfantryCapacity, Is.EqualTo(4));
            Assert.That(carrier.ExternalPassenger, Is.Null);
            var flight = roster.BeginMovement(carrier, verticalOnly: true);
            Assert.That(flight.SetFlightAltitude(2), Is.True);
            Assert.That(flight.LockWaypoint(carrier.Position), Is.True);
            Assert.That(flight.LockDestination() && flight.Confirm(carrier.Facing), Is.True);
            Assert.That(carrier.Airborne, Is.True);
            Assert.That(turn.DismountCarrier, Is.Null);
        }

        [TestCase(24)]
        [TestCase(48)]
        [TestCase(80)]
        public void MixedSupportBenchmark(int count) => TestContext.WriteLine(BenchmarkSupport(count));

        private static string BenchmarkSupport(int count)
        {
            var roster = Board(MapSize.Large);
            var actors = new UnitState[count / 2];
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i] = i % 3 == 0 ? Place(roster, Team.Allied, i + 1, 5, "ART-AIS2") :
                    Place(roster, Team.Allied, i + 1, 5, "TAG", "PRB", "IF2");
                Place(roster, Team.Enemy, i + 1, 11);
            }
            var turn = Begin(roster);
            ReachCombat(roster, turn);
            var policy = new CombinedArmsAi();
            policy.ChooseSupport(turn, actors[0], MovementPersonality.Balanced, false, out _);
            int choices = 0;
            var times = new double[actors.Length];
            var clock = new Stopwatch();
            for (int i = 0; i < actors.Length; i++)
            {
                clock.Restart();
                var order = policy.ChooseSupport(turn, actors[i], MovementPersonality.Balanced, false, out _);
                clock.Stop();
                times[i] = clock.Elapsed.TotalMilliseconds;
                if (order.Kind != CombinedArmsAi.SupportKind.None) choices++;
            }
            Array.Sort(times);
            Assert.That(choices, Is.GreaterThan(0));
            return FormattableString.Invariant(
                $"Support {count} units / 816 hexes: {choices}/{actors.Length} useful orders, median {(times[actors.Length / 2 - 1] + times[actors.Length / 2]) / 2:F2} ms, worst {times[^1]:F2} ms");
        }

        private static UnitRoster Board(MapSize size = MapSize.Small) =>
            new(BattlefieldMap.Create(size, _ => new Tile("clear", 0)));

        private static UnitState Place(UnitRoster roster, Team team, int column, int row, string first = null,
            string second = null, string third = null, UnitKind kind = UnitKind.BattleMech, GroundMotive motive = GroundMotive.Mech,
            int move = 10, int jump = 0, string damage = "3", SpecialMunitions ammo = SpecialMunitions.None)
        {
            var tags = new System.Collections.Generic.List<AbilityTag>();
            foreach (string tag in new[] { first, second, third })
                if (tag != null) tags.Add(new AbilityTag(tag, ""));
            var profile = new UnitProfile("AI-4D", kind, true, 0, 2, 2, 2, damage, damage, damage, 0, 6, 4, tags.ToArray(), motive: motive);
            Assert.That(roster.TryPlace(new UnitDefinition($"ai-{column}-{row}", "AI test", move, profile, jumpMove: jump, munitions: ammo),
                team, Hex.FromOffset(column, row), team == Team.Allied ? HexDirection.North : HexDirection.South, out var unit), Is.True);
            return unit;
        }

        private static BattleTurn Begin(UnitRoster roster, AttackMethod method = AttackMethod.Standard,
            Func<int> combat = null, bool enemyFirst = false)
        {
            int rolls = 0;
            var turn = new BattleTurn(roster, () => (rolls++ / 2 % 2 == 0) != enemyFirst ? 1 : 6,
                method: method, combatDie: combat ?? (() => throw new InvalidOperationException("AI preview consumed RNG.")),
                optionalRules: OptionalBattleRules.None, battlefieldSupport: false);
            Assert.That(turn.RollInitiative(), Is.True);
            return turn;
        }

        private static void ReachCombat(UnitRoster roster, BattleTurn turn)
        {
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(MovementUtilityAi.NextMover(roster, turn.ActiveTeam.Value)), Is.True);
        }
    }
}
