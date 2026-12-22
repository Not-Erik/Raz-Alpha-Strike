using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class BattleCheckpointTests
    {
        [TestCase(MissionKind.Retreat, AttackMethod.Standard)]
        [TestCase(MissionKind.ObjectiveRaid, AttackMethod.MultipleAttackRolls)]
        [TestCase(MissionKind.Pushback, AttackMethod.DualFactor)]
        public void RestoredBattleContinuesWithIdenticalOutcomes(MissionKind mission, AttackMethod method)
        {
            var uninterrupted = AutomatedBattleFactory.Fixture(mission, Team.Allied, 6041,
                AiDifficulty.Normal, AiDifficulty.Hard, 8, AiTerrain.Urban, method);
            for (int step = 0; step < 200; step++)
            {
                Assert.That(uninterrupted.Step(), Is.True, uninterrupted.Result().Detail);
                if (uninterrupted.Turn.Number >= 2 && uninterrupted.Turn.CanCheckpoint) break;
            }
            Assert.That(uninterrupted.Turn.CanCheckpoint, Is.True);
            var graph = BattleCheckpointCodec.CaptureText(uninterrupted.Turn, uninterrupted);
            var loaded = BattleCheckpointCodec.RestoreText(graph, typeof(BattleTurn), typeof(AutomatedBattle));
            var turn = (BattleTurn)loaded[0];
            var resumed = (AutomatedBattle)loaded[1];
            Assert.That(resumed.Turn, Is.SameAs(turn));
            turn.ReconnectCheckpoint();
            resumed.ReconnectCheckpoint(null, unit => unit.DeploymentGroup, null);
            Assert.That(resumed.Result().StateFingerprint, Is.EqualTo(uninterrupted.Result().StateFingerprint));
            while (uninterrupted.Step()) { }
            while (resumed.Step()) { }
            var expected = uninterrupted.Result();
            var actual = resumed.Result();
            Assert.That(actual.Status, Is.EqualTo(AutomatedBattleStatus.Completed), actual.Detail);
            Assert.That(actual.StateFingerprint, Is.EqualTo(expected.StateFingerprint));
            Assert.That(actual.Conclusion, Is.EqualTo(expected.Conclusion));
            Assert.That(actual.AlliedVp, Is.EqualTo(expected.AlliedVp));
            Assert.That(actual.EnemyVp, Is.EqualTo(expected.EnemyVp));
            Assert.That(actual.Steps, Is.EqualTo(expected.Steps));
        }

        [UnityTest]
        public IEnumerator BattleMenuSavesLoadsConfirmsAndPreservesCorruptSlots()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var hud = Field<PrototypeHud>(view, "hud");
            string folder = Path.Combine(Path.GetTempPath(), "AlphaStrike-BattleSave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new BattleSaveStore(folder);
                typeof(BattlefieldView).GetField("battleSaves", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(view, store);
                typeof(BattlefieldView).GetField("autosavesEnabled", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(view, false);
                typeof(PrototypeHud).GetField("battleSaves", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hud, store);
                typeof(PrototypeHud).GetField("campaignStore", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(hud, new CampaignFileStore(Path.Combine(folder, "Campaigns")));
                var mission = MissionTemplates.Create(MissionKind.MeetingEngagement, Team.Enemy, ForceScale.Scale1);
                var unit = PrototypeUnitData.Load("PrototypeAtlas");
                var forces = new ArmyBattleForce(new[] { unit }, new BattlePilot[1], -1, Array.Empty<int>(),
                    Array.Empty<CommandAbility>(), 0, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[1]);
                Assert.That(view.StartArmyBattle(new ArmyBattleSetup(forces, forces, mission, MapSize.Small,
                    new ArmyAutomation(ArmyPlayback.Manual, AiDifficulty.Normal, AiDifficulty.Normal, 94531, 1, false, false))
                    { Mode = TacticalMode.Sandbox }), Is.True);
                var before = Field<BattlefieldUnits>(view, "units").Turn;
                Click("Menu");
                Click("Battle saves");
                Click("Save battle slot");
                string path = Path.Combine(folder, "Battle.battle.json");
                Assert.That(File.Exists(path), Is.True, Field<string>(hud, "battleSaveStatus"));
                string original = store.Revision("Battle");
                Click("Save battle slot");
                Assert.That(store.Revision("Battle"), Is.EqualTo(original));
                Click("Cancel battle save change");
                Click("Load battle Battle");
                var restored = Field<BattlefieldUnits>(view, "units").Turn;
                Assert.That(restored, Is.Not.SameAs(before));
                Assert.That(restored.AlliedRoll, Is.EqualTo(before.AlliedRoll));
                Assert.That(restored.EnemyRoll, Is.EqualTo(before.EnemyRoll));
                Assert.That(restored.Remaining, Is.EqualTo(before.Remaining));
                Assert.That(restored.CheckpointUnits.Count, Is.EqualTo(before.CheckpointUnits.Count));

                string damaged = Path.Combine(folder, "Latest.battle.json");
                File.WriteAllText(damaged, "corrupt");
                File.SetLastWriteTimeUtc(damaged, File.GetLastWriteTimeUtc(path).AddMinutes(1));
                MainMenuTestNavigation.Open();
                Click("Continue");
                var continued = Field<BattlefieldUnits>(view, "units").Turn;
                Assert.That(continued, Is.Not.SameAs(restored));
                Assert.That(continued.Number, Is.EqualTo(restored.Number));
                Assert.That(continued.Remaining, Is.EqualTo(restored.Remaining));
                Assert.That(File.ReadAllText(damaged), Is.EqualTo("corrupt"));
                MainMenuTestNavigation.Open();
                Click("Load Game");
                Click("Battle Saves");
                Assert.That(GameObject.Find("Save battle slot"), Is.Null);
                Click("Delete battle Latest");
                Click("Confirm battle save change");
                Assert.That(File.Exists(damaged), Is.False);
                Assert.That(store.Revision("Battle"), Is.EqualTo(original));
            }
            finally { Directory.Delete(folder, true); }

            static void Click(string name)
            {
                var item = GameObject.Find(name);
                Assert.That(item, Is.Not.Null, name);
                var button = item.GetComponent<Button>();
                Assert.That(button.interactable, Is.True, name);
                button.onClick.Invoke();
            }

            static T Field<T>(object instance, string name) => (T)instance.GetType()
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
        }

        [Test]
        public void CheckpointRejectsAnUnregisteredType()
        {
            var graph = ("{\"roots\":[0],\"objects\":[{\"type\":\"System.IO.FileInfo\",\"value\":{}}]}");
            Assert.Throws<System.IO.InvalidDataException>(() => BattleCheckpointCodec.RestoreText(graph, typeof(BattleTurn)));
        }
    }
}
