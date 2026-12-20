using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MissionFrameworkTests
    {
        [Test]
        public void AllTemplatesGenerateValidDistinctObjectivesAndDeployments()
        {
            var values = new[] { 8, 8, 6, 8, 6, 10, 10, 8, 8, 10, 8 };
            foreach (var kind in MissionTemplates.All)
            {
                var mission = MissionTemplates.Create(kind, Team.Enemy, ForceScale.Scale1, seed: 719);
                if ((int)kind < values.Length) Assert.That(mission.TurnLimit, Is.EqualTo(values[(int)kind]), kind.ToString());
                var map = MissionBoard.Create(MapSize.Small, mission, null, out var sites);
                var roster = new UnitRoster(map);
                var turn = new BattleTurn(roster, 1);
                var live = turn.ConfigureMission(mission, sites);
                Assert.That(mission.Attacker, Is.EqualTo(Team.Enemy));
                Assert.That(live.VisibleObjectives(Team.Allied), Is.Not.Empty, kind.ToString());
                Assert.That(mission.Home(Team.Allied), Is.Not.EqualTo(mission.Home(Team.Enemy)));
            }
            Assert.That(MissionTemplates.Create(MissionKind.Defend, Team.Allied, ForceScale.Scale3).TurnLimit, Is.EqualTo(8));
            Assert.That(MissionTemplates.Create(MissionKind.Pushback, Team.Allied, ForceScale.Scale1).CanExit(Team.Enemy, HomeEdge.HighColumn, 5), Is.False);
            Assert.That(MissionTemplates.Create(MissionKind.Pushback, Team.Allied, ForceScale.Scale1).CanExit(Team.Enemy, HomeEdge.HighColumn, 8), Is.True);
        }

        [Test]
        public void LockstepAwardsAreEvaluatedTogetherAndEqualVpDraws()
        {
            var objective = new[]
            {
                new MissionObjective("a", "Allied control", Team.Allied, ObjectiveKind.Hold, 1, 12, site: "a", atDeadline: true),
                new MissionObjective("b", "Enemy control", Team.Enemy, ObjectiveKind.Hold, 1, 12, site: "b", atDeadline: true)
            };
            var roster = Board();
            var allied = Place(roster, Team.Allied, 5, 5);
            var enemy = Place(roster, Team.Enemy, 6, 9);
            var turn = Turn(roster);
            var mission = turn.ConfigureMission(new MissionDefinition(MissionKind.Defend, Team.Allied, ForceScale.Scale1, 1, objective),
                new[] { new MissionSite("a", "A", allied.Position), new MissionSite("b", "B", enemy.Position) });
            turn.RollInitiative();
            CompleteRound(roster, turn);
            Assert.That(mission.Score(Team.Allied), Is.EqualTo(12));
            Assert.That(mission.Score(Team.Enemy), Is.EqualTo(12));
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Draw));
        }

        [Test]
        public void ScanHidesTargetIdentityAndBlocksCorrectAttacksOnEachTurn()
        {
            var roster = Board();
            var scout = Place(roster, Team.Allied, 5, 5);
            var enemy = Place(roster, Team.Enemy, 5, 6);
            var turn = Turn(roster);
            var site = new MissionSite("blind", "Contact", Hex.FromOffset(6, 5), hidden: true);
            var objective = new MissionObjective("scan", "Identify contact", Team.Allied,
                ObjectiveKind.Scan, 1, 25, site: "blind", hidden: true);
            var mission = turn.ConfigureMission(new MissionDefinition(MissionKind.Recon, Team.Allied, ForceScale.Scale1, 3,
                new[] { objective }), new[] { site });
            Assert.That(mission.VisibleSites(Team.Allied), Is.Empty);
            Assert.That(mission.VisibleObjectives(Team.Allied), Is.Empty);
            Assert.That(turn.RollInitiative(), Is.True);
            HoldAll(roster, turn);
            Assert.That(mission.StartScan(scout, site.Hex), Is.True);
            Assert.That(mission.StartScan(scout, enemy), Is.False);
            Assert.That(turn.PreviewMelee(scout, enemy, out _), Is.False);
            Assert.That(turn.PreviewAttack(scout, enemy).Legal, Is.True);
            CompleteRound(roster, turn);
            Assert.That(mission.Score(Team.Allied), Is.Zero);
            turn.RollInitiative();
            HoldAll(roster, turn);
            Assert.That(turn.PreviewAttack(scout, enemy).Legal, Is.False);
            Assert.That(turn.PreviewMelee(scout, enemy, out _), Is.True);
            CompleteRound(roster, turn);
            Assert.That(mission.VisibleSites(Team.Allied).Single(), Is.SameAs(site));
            Assert.That(mission.Score(Team.Allied), Is.EqualTo(25));
        }

        [Test]
        public void DeploymentArrivesOnDesignatedTurnAndReinforcementsDoNotChangeStartingPv()
        {
            var roster = Board();
            var original = Place(roster, Team.Allied, 4, 0);
            Place(roster, Team.Enemy, 6, 9);
            var turn = Turn(roster);
            var mission = turn.ConfigureMission(MissionTemplates.Create(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1),
                new MissionSite[0]);
            Assert.That(mission.Queue(original.Definition, Team.Allied, HexDirection.North, null,
                new MissionDeployment(HomeEdge.LowRow, 2)), Is.True);
            turn.RollInitiative();
            Assert.That(mission.Results.Count, Is.EqualTo(2));
            CompleteRound(roster, turn);
            turn.RollInitiative();
            Assert.That(mission.Results.Count, Is.EqualTo(3));
            var reinforcement = mission.Results.Last();
            Assert.That(reinforcement.StartingDeployment, Is.False);
            Assert.That(reinforcement.Unit.Position.ToOffset().Row, Is.Zero);
            Assert.That(turn.IsPending(reinforcement.Unit), Is.True);
        }

        [TestCase(MissionKind.Pursuit, Team.Allied)]
        [TestCase(MissionKind.Retreat, Team.Enemy)]
        public void StaggeredChaseCountsTheActualOpeningRoster(MissionKind kind, Team attacker)
        {
            var definition = MissionTemplates.Create(kind, attacker, ForceScale.Scale1);
            var map = MissionBoard.Create(MapSize.Small, definition, null, out var sites);
            var roster = new UnitRoster(map);
            var turn = Turn(roster);
            var force = new SimulationForce(ProceduralMapTests.Force(3));
            BattleDeployment.Install(turn, force, force, definition, sites, reserveSupport: false);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.Mission.Results.All(entry => entry.Unit.Team == definition.Defender), Is.True);
            CompleteRound(roster, turn);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.Mission.Results.Count(entry => entry.Unit.Team == attacker && entry.StartingDeployment), Is.EqualTo(3));
            Assert.That(turn.Mission.FinalObjectives(), Is.Empty);
        }

        [Test]
        public void RetreatAiTreatsAnActiveScanTargetAsLessDisposable()
        {
            var roster = Board();
            var scanner = Place(roster, Team.Allied, 5, 5);
            var target = Place(roster, Team.Enemy, 5, 6);
            var turn = Turn(roster);
            var definition = MissionTemplates.Create(MissionKind.Retreat, Team.Allied, ForceScale.Scale1);
            var mission = turn.ConfigureMission(definition, new MissionSite[0]);
            Assert.That(turn.RollInitiative(), Is.True);
            HoldAll(roster, turn);
            var ai = new MissionCoordinator(turn, Team.Allied);
            ai.Guidance(scanner);
            double before = ai.AttackPriority(scanner, target);
            Assert.That(mission.StartScan(scanner, target), Is.True);
            Assert.That(ai.AttackPriority(scanner, target), Is.LessThan(before));
        }

        [Test]
        public void CargoLoadsAndExtractsAcrossBoundaryWithoutEndingByElimination()
        {
            var roster = Board();
            var mover = Place(roster, Team.Allied, 0, 5);
            Place(roster, Team.Enemy, 10, 8);
            var turn = Turn(roster);
            var site = new MissionSite("depot", "Depot", Hex.FromOffset(0, 6), cargo: true);
            var mission = turn.ConfigureMission(MissionTemplates.Create(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1),
                new[] { site });
            turn.RollInitiative();
            var plan = roster.BeginMovement(mover);
            Assert.That(turn.CommitMissionMove(plan, MissionMove.Load, mover.Facing), Is.True);
            Assert.That(mission.CargoOn(mover), Is.EqualTo(1));
            Assert.That(mover.GroundMove, Is.EqualTo(8));
            CompleteRound(roster, turn);
            turn.RollInitiative();
            Assert.That(turn.CommitMissionMove(roster.BeginMovement(mover), MissionMove.Extract, mover.Facing), Is.True);
            Assert.That(mission.Results.Single(entry => entry.Unit == mover).Departure, Is.EqualTo(MissionDeparture.Extracted));
            Assert.That(mission.ExtractedCargo(Team.Allied), Is.EqualTo(1));
            CompleteRound(roster, turn);
            Assert.That(mission.Score(Team.Allied), Is.GreaterThanOrEqualTo(100));
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Ongoing));
        }

        [Test]
        public void BoundaryExitNeedsTwoRemainingInchesAndInvalidDuelPopulationIsRejected()
        {
            var roster = Board();
            var mover = Place(roster, Team.Allied, 1, 5, 2);
            var defender = Place(roster, Team.Enemy, 12, 10);
            var turn = Turn(roster);
            turn.ConfigureMission(MissionTemplates.Create(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1), new MissionSite[0]);
            turn.RollInitiative();
            var plan = roster.BeginMovement(mover);
            Assert.That(plan.LockWaypoint(Hex.FromOffset(0, 5)), Is.True);
            Assert.That(plan.Remaining, Is.Zero);
            Assert.That(turn.CanMissionMove(plan, MissionMove.Extract), Is.False);
            Assert.That(MissionBoard.ValidateForces(MissionTemplates.Create(MissionKind.IndividualDuel, Team.Allied, ForceScale.Scale1),
                BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)),
                new[] { mover.Definition, mover.Definition }, new[] { defender.Definition }), Does.Contain("exactly one"));
        }

        [Test]
        public void SameEndPhaseThresholdCancelsRaceAndDestroyedUnitsRemainSalvageCandidates()
        {
            var roster = Board();
            var allied = Place(roster, Team.Allied, 5, 5, fragile: true);
            var enemy = Place(roster, Team.Enemy, 5, 6, fragile: true);
            var turn = Turn(roster);
            var mission = turn.ConfigureMission(MissionTemplates.Create(MissionKind.MeetingEngagement, Team.Allied, ForceScale.Scale1),
                new MissionSite[0]);
            turn.RollInitiative();
            HoldAll(roster, turn);
            Assert.That(turn.DeclareAttack(allied, enemy) && turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.DeclareAttack(enemy, allied) && turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Ongoing));
            CompleteRound(roster, turn);
            Assert.That(turn.Conclusion, Is.EqualTo(BattleConclusion.Draw));
            Assert.That(mission.VisibleObjectives(Team.Allied).Single(entry => entry.Id == "Afirst").Status, Is.EqualTo(ObjectiveStatus.Failed));
            Assert.That(mission.Results.All(entry => entry.Departure == MissionDeparture.Destroyed && entry.SalvageCandidate), Is.True);
        }

        [Test]
        public void DestroyedCargoCarrierLeavesARecoverableComponent()
        {
            var roster = Board();
            var carrier = Place(roster, Team.Allied, 5, 5, fragile: true);
            var attacker = Place(roster, Team.Enemy, 5, 6);
            var turn = Turn(roster);
            var site = new MissionSite("depot", "Depot", carrier.Position, cargo: true);
            var mission = turn.ConfigureMission(MissionTemplates.Create(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1), new[] { site });
            turn.RollInitiative();
            Assert.That(turn.CommitMissionMove(roster.BeginMovement(carrier), MissionMove.Load, carrier.Facing), Is.True);
            Assert.That(mission.GroundCargo(), Is.Empty);
            HoldAll(roster, turn);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.DeclareAttack(attacker, carrier), Is.True);
            CompleteRound(roster, turn);
            Assert.That(mission.Results.Single(entry => entry.Unit == carrier).Departure, Is.EqualTo(MissionDeparture.Destroyed));
            Assert.That(mission.GroundCargo().Single().Hex, Is.EqualTo(site.Hex));
        }

        private static UnitRoster Board() => new(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
        private static BattleTurn Turn(UnitRoster roster)
        {
            int i = 0;
            return new BattleTurn(roster, () => i++ % 4 < 2 ? 1 : 6, battlefieldSupport: false,
                optionalRules: OptionalBattleRules.None, combatDie: () => 6);
        }

        private static UnitState Place(UnitRoster roster, Team side, int col, int row, int move = 10, bool fragile = false)
        {
            var profile = new UnitProfile("TEST", UnitKind.BattleMech, true, 30, 4, 2, 1, "2", "2", "1", 0, 5, 4);
            var definition = new UnitDefinition($"m{col}-{row}", "Mission Test", move, profile);
            Assert.That(roster.TryPlace(definition, side, Hex.FromOffset(col, row),
                side == Team.Allied ? HexDirection.North : HexDirection.South, out var unit,
                durabilityOverride: fragile ? (0, 1) : null), Is.True);
            return unit;
        }

        private static void HoldAll(UnitRoster roster, BattleTurn turn)
        {
            while (turn.Phase == TurnPhase.Movement)
            {
                var unit = MovementUtilityAi.NextMover(roster, turn.ActiveTeam.Value);
                Assert.That(unit, Is.Not.Null);
                Assert.That(turn.Hold(unit), Is.True);
            }
        }

        private static void CompleteRound(UnitRoster roster, BattleTurn turn)
        {
            HoldAll(roster, turn);
            while (turn.Phase == TurnPhase.Combat)
                Assert.That(turn.FinishCombatSide(turn.ActiveTeam.Value), Is.True);
            for (int step = 0; step < 3 && turn.Phase == TurnPhase.End && turn.Conclusion == BattleConclusion.Ongoing; step++)
                Assert.That(turn.AdvanceEnd(), Is.True);
        }
    }
}
