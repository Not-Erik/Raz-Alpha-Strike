using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class AutomatedBattleSceneTests
    {
        [UnityTest]
        public IEnumerator ArmyPlaybackRunsBothSidesAndAcceptsPauseResumeAndTerminate()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = UnityEngine.Object.FindAnyObjectByType<BattlefieldView>();
            var left = Force();
            var right = Force();
            var mission = MissionTemplates.Create(MissionKind.TeamDuel, Team.Enemy, ForceScale.Scale1, turns: 4);
            Assert.That(view.StartArmyBattle(new ArmyBattleSetup(left, right, mission, MapSize.Small,
                new ArmyAutomation(ArmyPlayback.Accelerated, AiDifficulty.Easy, AiDifficulty.Expert, 808, 1))), Is.True);
            Assert.That(view.Animation.Speed, Is.EqualTo(PlaybackSpeed.Quadruple));
            Assert.That(view.CombatShortcut(true), Is.False);
            yield return null;
            Click("Menu");
            Click("Pause or resume AI");
            int before = ReadActivePositions();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Assert.That(ReadActivePositions(), Is.EqualTo(before));
            Click("Pause or resume AI");
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int frame = 0; frame < 14 && ReadActivePositions() == before; frame++) yield return null;
            Assert.That(ReadActivePositions(), Is.Not.EqualTo(before));
            Click("Menu");
            Click("Terminate automated battle");
            yield return null;
            Assert.That(view.CombatShortcut(true), Is.False);

            static ArmyBattleForce Force()
            {
                var profile = new UnitProfile("AUT-TEST", UnitKind.BattleMech, true, 21, 4, 2, 1,
                    "3", "2", "1", 0, 12, 8);
                var def = new UnitDefinition("automation-test", "Test Mech", 12, profile);
                return new ArmyBattleForce(new[] { def, def }, new BattlePilot[2], 0, Array.Empty<int>(),
                    Array.Empty<CommandAbility>(), 0, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[2]);
            }

            static int ReadActivePositions() => UnityEngine.Object.FindObjectsByType<UnitPiece>()
                .Sum(piece => piece.State.Position.Q * 37 + piece.State.Position.R);

            static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        }
    }
}
