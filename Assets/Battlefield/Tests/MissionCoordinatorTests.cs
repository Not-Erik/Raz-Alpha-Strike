using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MissionCoordinatorTests
    {
        private static readonly MissionKind[] Templates = MissionTemplates.All.ToArray();

        [TestCaseSource(nameof(Templates))]
        public void BothSidesCanActAcrossEachMission(MissionKind kind)
        {
            Play(kind, Team.Allied);
            Play(kind, Team.Enemy);
        }

        private static void Play(MissionKind kind, Team attackingSide)
        {
            var (roster, turn) = Scenario(kind, kind == MissionKind.IndividualDuel ? 2 : 8, MapSize.Small, attackingSide: attackingSide);
            var policies = new[] { new MissionCoordinator(turn, Team.Allied), new MissionCoordinator(turn, Team.Enemy) };
            var movement = new MovementUtilityAi();
            var combat = new CombatUtilityAi();
            var moves = new int[2];
            var fire = new int[2];
            int transitions = 0;
            while (turn.Number <= 3 && turn.Conclusion == BattleConclusion.Ongoing && transitions++ < 250)
            {
                var side = turn.ActiveTeam ?? Team.Allied;
                var ai = policies[(int)side];
                switch (turn.Phase)
                {
                    case TurnPhase.Initiative:
                        Assert.That(turn.RollInitiative(), Is.True, kind.ToString());
                        break;
                    case TurnPhase.Movement:
                        var unit = ai.NextMover();
                        Assert.That(unit, Is.Not.Null, kind.ToString());
                        var guide = ai.Guidance(unit);
                        Assert.That(guide, Is.Not.Null, kind.ToString());
                        var again = ai.Guidance(unit);
                        Assert.That((again.Duty, again.Anchor), Is.EqualTo((guide.Duty, guide.Anchor)));
                        var origin = unit.Position;
                        Assert.That(CommitMovement(turn, unit,
                            movement.Choose(roster, unit, MovementPersonality.Balanced, false, out _, guide: guide)), Is.True, kind.ToString());
                        ai.RecordMovement(unit, origin, guide);
                        moves[(int)side]++;
                        break;
                    case TurnPhase.Combat:
                        if (ai.TryScan(out _, out _)) break;
                        var shooter = ai.NextAttacker();
                        if (shooter == null)
                        {
                            Assert.That(turn.FinishCombatSide(side), Is.True, kind.ToString());
                            fire[(int)side]++;
                            break;
                        }
                        var shot = combat.Choose(turn, shooter, MovementPersonality.Balanced, false, out _,
                            objectivePriority: target => ai.AttackPriority(shooter, target));
                        Assert.That(ai.TryStructureAttack(shooter, shot.Utility) || shot.Commit(turn, shooter), Is.True, kind.ToString());
                        break;
                    case TurnPhase.End:
                        Assert.That(turn.AdvanceEnd(), Is.True, kind.ToString());
                        break;
                }
            }
            Assert.That(transitions, Is.LessThan(250), kind.ToString());
            Assert.That(moves, Has.All.GreaterThan(0), kind.ToString());
            Assert.That(fire, Has.All.GreaterThan(0), kind.ToString());
        }

        [Test]
        public void UnrevealedHeadquartersDoesNotChangeStrikeAssignmentsOrMovement()
        {
            var first = Plan(false);
            var second = Plan(true);
            Assert.That(first, Is.EqualTo(second));
            Assert.That(first.Duty, Is.EqualTo(MissionDuty.Scan));

            (MissionDuty Duty, Hex Anchor, Hex Destination, HexDirection Facing) Plan(bool flip)
            {
                var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
                var sites = new List<MissionSite>();
                for (int i = 0; i < 3; i++)
                {
                    var point = Hex.FromOffset(7 + i, 8);
                    var building = new BattlefieldBuilding("Neutral facility", BuildingKind.Medium, 2, new[] { point });
                    map.AddBuilding(building);
                    bool hidden = i == (flip ? 2 : 0);
                    sites.Add(new MissionSite(hidden ? "hq" : "facility-" + i, "Neutral facility", point, building, hidden));
                }
                var roster = new UnitRoster(map);
                var unit = Place(roster, Team.Allied, 7, 4, true);
                Place(roster, Team.Enemy, 10, 13);
                var turn = Begin(roster);
                var mission = turn.ConfigureMission(MissionTemplates.Create(MissionKind.Strike, Team.Allied, ForceScale.Scale1), sites);
                Assert.That(mission.VisibleObjectives(Team.Allied).Any(objective => objective.Id == "Ahid"), Is.False);
                turn.RollInitiative();
                var coordinator = new MissionCoordinator(turn, Team.Allied);
                var guide = coordinator.Guidance(unit);
                var order = new MovementUtilityAi().Choose(roster, unit, MovementPersonality.Balanced, false, out _, guide: guide);
                return (guide.Duty, guide.Anchor, order.Plan?.Destination ?? unit.Position, order.Facing);
            }
        }

        [Test]
        public void CargoRecoveryAndExtractionUseAuthoritativeMovementActions()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var carrier = Place(roster, Team.Allied, 0, 5);
            var enemy = Place(roster, Team.Enemy, 12, 12);
            var turn = Begin(roster);
            var mission = turn.ConfigureMission(new MissionDefinition(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1, 5,
                new[] { new MissionObjective("delivery", "Extract cargo", Team.Allied, ObjectiveKind.DeliverCargo, 1, 100) }),
                new[] { new MissionSite("depot", "Depot", Hex.FromOffset(0, 6), cargo: true) });
            var ai = new MissionCoordinator(turn, Team.Allied);
            var movement = new MovementUtilityAi();
            turn.RollInitiative();
            var guide = ai.Guidance(carrier);
            var order = movement.Choose(roster, carrier, MovementPersonality.Balanced, true, out var notes, guide: guide);
            Assert.That(order.MissionAction, Is.EqualTo(MissionMove.Load), notes);
            Assert.That(CommitMovement(turn, carrier, order), Is.True);
            Assert.That(mission.CargoOn(carrier), Is.EqualTo(1));
            Assert.That(turn.Hold(enemy), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied) && turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd() && turn.AdvanceEnd() && turn.AdvanceEnd() && turn.RollInitiative(), Is.True);
            guide = ai.Guidance(carrier);
            order = movement.Choose(roster, carrier, MovementPersonality.Balanced, false, out _, guide: guide);
            Assert.That(order.MissionAction, Is.EqualTo(MissionMove.Extract));
            Assert.That(CommitMovement(turn, carrier, order), Is.True);
            Assert.That(mission.ExtractedCargo(Team.Allied), Is.EqualTo(1));
            Assert.That(mission.Results.Single(entry => entry.Unit == carrier).Departure, Is.EqualTo(MissionDeparture.Extracted));
        }

        [TestCase(Team.Allied)]
        [TestCase(Team.Enemy)]
        public void PursuitCutoffLeadsVisibleRunnerTowardItsExit(Team attacker)
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var pursuer = Place(roster, attacker, 3, 8);
            var runner = Place(roster, attacker == Team.Allied ? Team.Enemy : Team.Allied, 6, 8);
            var turn = Begin(roster);
            turn.ConfigureMission(MissionTemplates.Create(MissionKind.Pursuit, attacker, ForceScale.Scale1),
                Array.Empty<MissionSite>());
            turn.RollInitiative();
            var guide = new MissionCoordinator(turn, attacker, difficulty: AiDifficulty.Hard).Guidance(pursuer);
            Assert.That(guide.Duty, Is.EqualTo(MissionDuty.Intercept));
            Assert.That(guide.ObjectiveId, Is.EqualTo("Aprevent"));
            Assert.That(guide.Anchor.ToOffset().Column, Is.GreaterThan(runner.Position.ToOffset().Column));
        }

        [Test]
        public void PendingScanIsReservedAndNoPreviewConsumesCombatDice()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var scanner = Place(roster, Team.Allied, 5, 7, true);
            var second = Place(roster, Team.Allied, 6, 7, true);
            var target = Place(roster, Team.Enemy, 5, 9);
            int combatDice = 0;
            var turn = Begin(roster, () => { combatDice++; return 6; });
            turn.ConfigureMission(new MissionDefinition(MissionKind.Recon, Team.Allied, ForceScale.Scale1, 5,
                new[] { new MissionObjective("scan", "Scan unit", Team.Allied, ObjectiveKind.Scan, 1, 100) }),
                Array.Empty<MissionSite>());
            turn.RollInitiative();
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(MovementUtilityAi.NextMover(roster, turn.ActiveTeam.Value)), Is.True);
            var ai = new MissionCoordinator(turn, Team.Allied);
            Assert.That(ai.TryScan(out var chosen, out _), Is.True);
            Assert.That(chosen == scanner || chosen == second, Is.True);
            Assert.That(ai.TryScan(out _, out _), Is.False);
            Assert.That(combatDice, Is.Zero);
            Assert.That(target.IsDestroyed, Is.False);
        }

        [Test]
        public void AUnitWithACombatAssignmentCanTakeAnOpportunisticLegalScan()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var scanner = Place(roster, Team.Allied, 5, 7);
            var target = Place(roster, Team.Enemy, 5, 8);
            var turn = Begin(roster);
            var mission = turn.ConfigureMission(new MissionDefinition(MissionKind.Retreat, Team.Allied, ForceScale.Scale1, 6,
                new[] { new MissionObjective("attack", "Engage the retreating force", Team.Allied, ObjectiveKind.Eliminate, 1, 400),
                    new MissionObjective("scan", "Scan unit", Team.Allied, ObjectiveKind.Scan, 1, 10) }), Array.Empty<MissionSite>());
            turn.RollInitiative();
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(MovementUtilityAi.NextMover(roster, turn.ActiveTeam.Value)), Is.True);
            var ai = new MissionCoordinator(turn, Team.Allied);
            Assert.That(ai.Guidance(scanner).Duty, Is.EqualTo(MissionDuty.Intercept));
            Assert.That(mission.CanScan(scanner, target), Is.True);
            Assert.That(ai.TryScan(out var chosen, out _), Is.True);
            Assert.That(chosen, Is.SameAs(scanner));
            Assert.That(ai.TryScan(out _, out _), Is.False);
        }

        [TestCase(24)]
        [TestCase(48)]
        [TestCase(80)]
        public void MissionWorkload(int count) => TestContext.WriteLine(Benchmark(count, AttackMethod.Standard, true));

        private static string Benchmark(int count, AttackMethod method, bool coordinated)
        {
            var (roster, turn) = Scenario(MissionKind.Breakthrough, count, MapSize.Large, method);
            var ai = coordinated ? new MissionCoordinator(turn, Team.Allied) : null;
            var movement = new MovementUtilityAi();
            var combat = new CombatUtilityAi();
            var movementSamples = new List<double>();
            var combatSamples = new List<double>();
            var selected = NextMover();
            movement.Choose(roster, selected, MovementPersonality.Balanced, false, out _, guide: ai?.Guidance(selected));
            var clock = new Stopwatch();
            while (turn.Phase == TurnPhase.Movement)
            {
                if (turn.ActiveTeam == Team.Enemy)
                {
                    turn.Hold(MovementUtilityAi.NextMover(roster, Team.Enemy));
                    continue;
                }
                clock.Restart();
                var unit = NextMover();
                var guide = ai?.Guidance(unit);
                var order = movement.Choose(roster, unit, MovementPersonality.Balanced, false, out _, guide: guide);
                clock.Stop();
                movementSamples.Add(clock.Elapsed.TotalMilliseconds);
                var from = unit.Position;
                Assert.That(CommitMovement(turn, unit, order), Is.True);
                ai?.RecordMovement(unit, from, guide);
            }
            var first = NextAttacker();
            if (first != null) combat.Choose(turn, first, MovementPersonality.Balanced, false, out _);
            while (true)
            {
                clock.Restart();
                var unit = NextAttacker();
                if (unit == null) break;
                var order = combat.Choose(turn, unit, MovementPersonality.Balanced, false, out _,
                    objectivePriority: ai == null ? null : target => ai.AttackPriority(unit, target));
                clock.Stop();
                combatSamples.Add(clock.Elapsed.TotalMilliseconds);
                Assert.That(order.Commit(turn, unit), Is.True);
            }
            return FormattableString.Invariant(
                $"{count} units, {method}, coordinator {coordinated}: Movement {Read(movementSamples)}; Combat {Read(combatSamples)}");

            UnitState NextMover() => ai != null ? ai.NextMover() : MovementUtilityAi.NextMover(roster, Team.Allied);
            UnitState NextAttacker() => ai != null ? ai.NextAttacker() : CombatUtilityAi.NextAttacker(turn, Team.Allied);

            string Read(List<double> samples)
            {
                samples.Sort();
                int n = samples.Count;
                return n == 0 ? "no decisions" : FormattableString.Invariant(
                    $"{n} decisions, median {(samples[(n - 1) / 2] + samples[n / 2]) / 2:F2} ms, worst {samples[^1]:F2} ms");
            }
        }

        private static bool CommitMovement(BattleTurn turn, UnitState unit, MovementUtilityAi.Order order)
        {
            if (order.Plan == null) return turn.Hold(unit);
            if (order.MissionAction.HasValue) return turn.CommitMissionMove(order.Plan, order.MissionAction.Value, order.Facing);
            if (order.Carrier != null) return turn.Embark(order.Plan, order.Carrier, order.Bay);
            if (order.Contact != null) return order.Plan.CommitAttackApproach(order.Approach, order.Contact);
            return order.Plan.Confirm(order.Facing);
        }

        private static (UnitRoster Roster, BattleTurn Turn) Scenario(MissionKind kind, int size, MapSize mapSize,
            AttackMethod method = AttackMethod.Standard, Team attackingSide = Team.Allied)
        {
            var definition = MissionTemplates.Create(kind, attackingSide, ForceScale.Scale1);
            var map = MissionBoard.Create(mapSize, definition, null, out var sites);
            var roster = new UnitRoster(map);
            var turn = Begin(roster, method: method);
            for (int i = 0; i < size / 2; i++)
            {
                Place(roster, Team.Allied, i + 1, 4, i % 3 == 1, i % 4 == 3);
                Place(roster, Team.Enemy, i + 1, 12, i % 3 == 1, i % 4 == 3);
            }
            var mission = turn.ConfigureMission(definition, sites);
            mission.SelectCommander(MovementUtilityAiTestCommander(roster, Team.Allied));
            mission.SelectCommander(MovementUtilityAiTestCommander(roster, Team.Enemy));
            Assert.That(turn.RollInitiative(), Is.True);
            return (roster, turn);

            UnitState MovementUtilityAiTestCommander(UnitRoster board, Team side)
            {
                Assert.That(board.TryGet(Hex.FromOffset(1, side == Team.Allied ? 4 : 12), out var commander), Is.True);
                return commander;
            }
        }

        private static BattleTurn Begin(UnitRoster roster, Func<int> combat = null, AttackMethod method = AttackMethod.Standard)
        {
            int calls = 0;
            return new BattleTurn(roster, () => calls++ % 4 < 2 ? 1 : 6, method: method, combatDie: combat,
                battlefieldSupport: false, optionalRules: OptionalBattleRules.None);
        }

        private static UnitState Place(UnitRoster roster, Team side, int column, int row, bool probe = false, bool infantry = false)
        {
            var tags = probe ? new[] { new AbilityTag("PRB", "") } : null;
            var profile = new UnitProfile("4E2", infantry ? UnitKind.BattleArmor : UnitKind.BattleMech,
                true, 20, 4, infantry ? 1 : 2, 1, "3", "2", "1", 1, 7, 5, tags,
                motive: infantry ? GroundMotive.Foot : GroundMotive.Mech);
            var definition = new UnitDefinition($"u{column}-{row}", "Mission policy fixture", infantry ? 6 : 12, profile);
            Assert.That(roster.TryPlace(definition, side, Hex.FromOffset(column, row),
                side == Team.Allied ? HexDirection.North : HexDirection.South, out var unit), Is.True);
            return unit;
        }
    }
}
