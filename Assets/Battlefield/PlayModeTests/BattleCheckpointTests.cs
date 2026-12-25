using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    [SetUpFixture]
    public sealed class PlayerDataTestIsolation
    {
        private string directory, strategicPath;

        [OneTimeSetUp]
        public void IsolatePlayerData()
        {
            directory = Path.Combine(Path.GetTempPath(), "AlphaStrike-PlayMode-" + Guid.NewGuid().ToString("N"));
            strategicPath = Environment.GetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA");
            Directory.CreateDirectory(directory);
            string mappings = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_MECH_MAPPINGS");
            if (File.Exists(mappings))
            {
                string paint = Path.Combine(directory, "MiniaturePaint");
                Directory.CreateDirectory(paint);
                File.Copy(mappings, Path.Combine(paint, "GameplayMappings.json"));
            }
            PlayerData.BeginTestScope(directory);
            Environment.SetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA", Path.Combine(directory, "StrategicData"));
        }

        [OneTimeTearDown]
        public void RestorePlayerData()
        {
            Environment.SetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA", strategicPath);
            PlayerData.EndTestScope();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    public sealed class BattleCheckpointTests
    {
        [Test]
        public void TestDataAndPreferencesDoNotFallBackToThePlayerProfile()
        {
            const string key = "AlphaStrike.Animation";
            int? previous = PlayerData.HasKey(key) ? PlayerData.GetInt(key) : null;
            try
            {
                PlayerData.DeleteKey(key);
                Assert.That(PlayerData.GetInt(key, 713), Is.EqualTo(713));
                PlayerData.SetInt(key, 714);
                PlayerData.Save();
                Assert.That(PlayerData.GetInt(key), Is.EqualTo(714));
                Assert.That(PlayerData.Root, Is.Not.EqualTo(Application.persistentDataPath));
                Assert.That(MechGameplayVisuals.PaintRoot, Is.EqualTo(Path.Combine(PlayerData.Root, "MiniaturePaint")));
                Assert.That(StrategicOverrides.PathName, Is.EqualTo(Path.Combine(PlayerData.Root, "StrategicData", StrategicOverrides.Name)));
            }
            finally
            {
                if (previous.HasValue) PlayerData.SetInt(key, previous.Value);
                else PlayerData.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator DestroyingOneUiModuleLeavesTheOtherMouseActionsLive()
        {
            using var input = new SceneInputScope();
            var mouse = InputSystem.AddDevice<Mouse>();
            var first = BattlefieldUiInput.Create("First test input", null);
            var second = BattlefieldUiInput.Create("Second test input", null);
            // Exercise both action-monitor sets without registering competing UI dispatchers.
            first.GetComponent<EventSystem>().enabled = false;
            second.GetComponent<EventSystem>().enabled = false;
            try
            {
                var firstModule = first.GetComponent<InputSystemUIInputModule>();
                var secondModule = second.GetComponent<InputSystemUIInputModule>();
                Assert.That(secondModule.actionsAsset, Is.Not.SameAs(firstModule.actionsAsset));
                input.Set(mouse.position, new Vector2(30, 30));
                yield return null;
                Assert.That(secondModule.point.action.ReadValue<Vector2>(), Is.EqualTo(new Vector2(30, 30)));
                Object.Destroy(first);
                yield return null;
                input.Set(mouse.position, new Vector2(80, 90));
                yield return null;
                Assert.That(secondModule.point.action.enabled, Is.True);
                Assert.That(secondModule.point.action.ReadValue<Vector2>(), Is.EqualTo(new Vector2(80, 90)));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (first != null) Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [UnityTest]
        public IEnumerator AutomaticBattleCheckpointIsIsolatedFromThePlayerDirectory()
        {
            string directory = Path.Combine(PlayerData.Root, "Battles");
            Assert.That(PlayerData.Root, Is.Not.EqualTo(Application.persistentDataPath));
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            typeof(BattlefieldView).GetField("autosavesEnabled", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(view, true);
            var unit = PrototypeUnitData.Load("PrototypeAtlas");
            var forces = new ArmyBattleForce(new[] { unit }, new BattlePilot[1], -1, Array.Empty<int>(),
                Array.Empty<CommandAbility>(), 0, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[1]);
            Assert.That(view.StartArmyBattle(new ArmyBattleSetup(forces, forces,
                MissionTemplates.Create(MissionKind.MeetingEngagement, Team.Enemy, ForceScale.Scale1), MapSize.Small,
                new ArmyAutomation(ArmyPlayback.Manual, AiDifficulty.Normal, AiDifficulty.Normal, 94531, 1, false, false))
                { Mode = TacticalMode.Sandbox }), Is.True);
            yield return null;
            yield return null;
            Assert.That(File.Exists(Path.Combine(directory, "Autosave.battle.json")), Is.True);
        }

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
                var slot = GameObject.Find("Load battle Latest").GetComponentInChildren<TMPro.TMP_Text>();
                Assert.That(slot.overflowMode, Is.EqualTo(TMPro.TextOverflowModes.Ellipsis));
                Assert.That(slot.textWrappingMode, Is.EqualTo(TMPro.TextWrappingModes.NoWrap));
                Assert.That(slot.text, Is.EqualTo("Latest"));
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
        public void InvalidLengthSlotsCanBeDeletedWithRevisionProtection()
        {
            string folder = Path.Combine(Path.GetTempPath(), "AlphaStrike-BattleSave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                const string name = "Damaged";
                string path = Path.Combine(folder, name + ".battle.json");
                var store = new BattleSaveStore(folder);
                File.WriteAllBytes(path, Array.Empty<byte>());
                string emptyRevision = store.Revision(name);
                Assert.That(emptyRevision, Is.Not.Null);
                using (var file = File.OpenWrite(path)) file.SetLength(32 * 1024 * 1024 + 1);
                Assert.Throws<IOException>(() => store.Delete(name, emptyRevision));
                store.Delete(name, store.Revision(name));
                Assert.That(File.Exists(path), Is.False);
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void CheckpointRejectsAnUnregisteredType()
        {
            var graph = ("{\"roots\":[0],\"objects\":[{\"type\":\"System.IO.FileInfo\",\"value\":{}}]}");
            Assert.Throws<System.IO.InvalidDataException>(() => BattleCheckpointCodec.RestoreText(graph, typeof(BattleTurn)));
        }
    }

    // InputTestFixture replaces InputSystem's global runtime. Suspend action monitors
    // before switching runtimes and restore only after the original runtime is back.
    internal sealed class SceneInputScope : IDisposable
    {
        private readonly InputTestFixture input = new();
        private readonly InputSystemUIInputModule[] modules;

        internal SceneInputScope()
        {
            modules = Array.FindAll(Object.FindObjectsByType<InputSystemUIInputModule>(), module => module.isActiveAndEnabled);
            foreach (var module in modules) module.enabled = false;
            input.Setup();
        }

        internal InputTestFixture Input => input;
        internal void Set<T>(InputControl<T> control, T value) where T : struct => input.Set(control, value);

        public void Dispose()
        {
            input.TearDown();
            foreach (var module in modules)
                if (module != null) module.enabled = true;
        }
    }
}
