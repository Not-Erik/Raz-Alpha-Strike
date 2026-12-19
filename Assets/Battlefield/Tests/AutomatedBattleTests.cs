using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class AutomatedBattleTests
    {
        [TestCase(AttackMethod.Standard, MissionKind.Assault, AiTerrain.Open)]
        [TestCase(AttackMethod.MultipleAttackRolls, MissionKind.ObjectiveRaid, AiTerrain.Urban)]
        [TestCase(AttackMethod.DualFactor, MissionKind.Breakthrough, AiTerrain.Bridges)]
        public void SeededResultsMatchWithAndWithoutDiagnostics(AttackMethod method, MissionKind mission, AiTerrain terrain)
        {
            var first = Scenario(false);
            var second = Scenario(true);
            Assert.That(first.Status, Is.EqualTo(AutomatedBattleStatus.Completed), first.Detail);
            Assert.That(second.Status, Is.EqualTo(first.Status), second.Detail);
            Assert.That(first.RejectedCommands + second.RejectedCommands, Is.Zero);
            Assert.That(second.StateFingerprint, Is.EqualTo(first.StateFingerprint));
            Assert.That((second.Conclusion, second.AlliedVp, second.EnemyVp, second.Steps),
                Is.EqualTo((first.Conclusion, first.AlliedVp, first.EnemyVp, first.Steps)));

            AutomatedBattleResult Scenario(bool report)
            {
                var battle = AutomatedBattleFactory.Fixture(mission, Team.Enemy, 197u,
                    AiDifficulty.Easy, AiDifficulty.Expert, 8, terrain, method, turnLimit: 3);
                battle.Diagnostics = report;
                var messages = 0;
                battle.Decision += _ => messages++;
                while (battle.Step()) { }
                Assert.That(messages > 0, Is.EqualTo(report));
                Assert.That(battle.Performance.Calls(AiOperation.Movement), Is.Positive);
                Assert.That(battle.Performance.Calls(AiOperation.LineOfSight), Is.Positive);
                return battle.Result();
            }
        }

        [Test]
        public void PauseResumeAndTerminateDoNotIssueCommands()
        {
            var battle = AutomatedBattleFactory.Fixture(MissionKind.Assault, Team.Allied, 9,
                AiDifficulty.Normal, AiDifficulty.Normal, 8, AiTerrain.Open);
            var before = battle.Result();
            battle.Pause();
            Assert.That(battle.Step(), Is.False);
            Assert.That(battle.Status, Is.EqualTo(AutomatedBattleStatus.Paused));
            Assert.That(battle.Result().StateFingerprint, Is.EqualTo(before.StateFingerprint));
            battle.Resume();
            Assert.That(battle.Step(), Is.True);
            Assert.That(battle.Steps, Is.EqualTo(1));
            battle.Terminate();
            battle.Resume();
            Assert.That(battle.Step(), Is.False);
            Assert.That(battle.Status, Is.EqualTo(AutomatedBattleStatus.Terminated));
            Assert.That(battle.Steps, Is.EqualTo(1));
        }

        [Test]
        public void ExportsCompletedAndTerminatedBatchesWithPerformanceWithoutStartingExtraBattles()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(folder, "results.csv");
                var run = new AutomatedBatch(3, index => AutomatedBattleFactory.Fixture(MissionKind.IndividualDuel,
                    Team.Allied, (uint)index + 8, AiDifficulty.Normal, AiDifficulty.Hard, 2, AiTerrain.Open, turnLimit: 2));
                run.Run(path, (_, __) => run.Terminate());
                Assert.That(run.Finished, Is.EqualTo(1));
                Assert.That(run.Latest.Status, Is.EqualTo(AutomatedBattleStatus.Completed), run.Latest.Detail);
                Assert.That(File.ReadAllLines(path), Has.Length.EqualTo(2));
                Assert.That(File.ReadAllLines(Path.Combine(folder, "results_performance.csv")), Has.Length.EqualTo(7));
                Assert.That(File.ReadAllLines(path).Last(), Does.Contain("Normal,Hard,Completed"));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        }
    }
}
