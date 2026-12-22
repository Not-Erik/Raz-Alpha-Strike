using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class MissionSceneTests
    {
        [UnityTest]
        public IEnumerator MissionFixtureCanAutomateEitherSideAndReturnToManual()
        {
            foreach (var aiSide in new[] { Team.Allied, Team.Enemy })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario("Mission · Breakthrough");
                Click("Mission · Breakthrough");
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                var before = Object.FindObjectsByType<UnitPiece>()
                    .Where(piece => piece.State.Team == aiSide).ToDictionary(piece => piece.State, piece => piece.State.Position);
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Click("Mission AI · Manual");
                if (aiSide == Team.Allied) Click("Mission AI · Enemy");
                Click("Menu");
                Assert.That(view.Hud.CloseOpenDrawer(), Is.True);
                for (int frame = 0; frame < 90 && phase.text.Contains("Movement"); frame++)
                {
                    if (!phase.text.Contains(aiSide.ToString())) Click("Phase action");
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("Combat"), aiSide.ToString());
                Assert.That(before.Any(entry => !entry.Key.Position.Equals(entry.Value)), Is.True, aiSide.ToString());
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Click($"Mission AI · {aiSide}");
                if (aiSide == Team.Enemy) Click("Mission AI · Allied");
                Assert.That(GameObject.Find("Mission AI · Manual"), Is.Not.Null);
            }
        }

        [UnityTest]
        public IEnumerator MissionMenuLoadsEveryTemplateWithObjectiveHudAndPlayableForces()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            foreach (var kind in MissionTemplates.All)
            {
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario("Mission · " + MissionTemplates.Title(kind));
                Click("Mission · " + MissionTemplates.Title(kind));
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                Click("Objective summary");
                var entries = GameObject.Find("Tactical drawer").GetComponentsInChildren<TMP_Text>();
                Assert.That(entries.Any(label => label.text.Contains(MissionTemplates.Title(kind))), Is.True, kind.ToString());
                Assert.That(entries.Any(label => label.text.Contains(" VP")), Is.True, kind.ToString());
                Click("Close drawer");
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                for (int step = 0; step < 12 && phase.text.Contains("Movement"); step++)
                {
                    Click("Phase action");
                    yield return null;
                }
                var sides = Object.FindObjectsByType<UnitPiece>().Select(piece => piece.State.Team).Distinct();
                if (kind is MissionKind.Pursuit or MissionKind.Retreat)
                {
                    // The pursuing force enters from the same edge at the start of turn two.
                    for (int step = 0; step < 12 && phase.text.StartsWith("Turn 1"); step++)
                    {
                        Click("Phase action");
                        yield return null;
                    }
                    sides = Object.FindObjectsByType<UnitPiece>().Select(piece => piece.State.Team).Distinct();
                }
                Assert.That(sides.Count(), Is.EqualTo(2), kind.ToString());
            }
        }

        [UnityTest]
        public IEnumerator ArmyBuilderBriefingShowsRolesAndKeepsStrikeIdentityHidden()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Army Builder");
            Click("Mission template");
            GameObject.Find("Filter options").GetComponent<TMP_InputField>().text = "Strike";
            Choose("Strike");
            Click("Mission roles");
            Choose("Enemy attacks");
            Click("Mission roles");
            Choose("Mission briefing and deployment");
            yield return null;
            var title = GameObject.Find("Mission title").GetComponent<HudText>();
            var briefing = GameObject.Find("Mission briefing text").GetComponent<HudText>();
            Assert.That(title.text, Does.Contain("Strike").And.Contain("8 turns"));
            Assert.That(briefing.text, Does.Contain("REDFOR · Attacker").And.Contain("BLUFOR · Defender"));
            Assert.That(briefing.text, Does.Not.Contain("Destroy the identified command site"));
            Assert.That(GameObject.Find("Mission deployment map").GetComponent<RawImage>().texture, Is.Not.Null);

            static void Choose(string label) => Object.FindObjectsByType<Button>().Single(button =>
                button.GetComponentInChildren<HudText>()?.text == label).onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator EndingAMissionOpensTheScrollableObjectiveResults()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var profile = new UnitProfile("RESULT", UnitKind.BattleMech, true, 20, 4, 2, 1,
                "1", "1", "0", 0, 4, 4);
            var unit = new UnitDefinition("result-test", "Result fixture", 10, profile);
            var force = new ArmyBattleForce(new[] { unit }, new BattlePilot[1], 0, System.Array.Empty<int>(),
                System.Array.Empty<CommandAbility>(), 0, new int[SupportRules.Count], System.Array.Empty<ForceGroup>(), new System.Guid?[1]);
            var mission = MissionTemplates.Create(MissionKind.Breakthrough, Team.Allied, ForceScale.Scale1, turns: 1);
            Assert.That(view.StartArmyBattle(new ArmyBattleSetup(force, force, mission, MapSize.Small)), Is.True);
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int i = 0; i < 36 && GameObject.Find("Mission results") == null; i++)
            {
                Click("Phase action");
                yield return null;
            }
            Assert.That(GameObject.Find("Mission result title").GetComponent<HudText>().text, Does.Contain("Breakthrough"));
            var details = GameObject.Find("Mission result text").GetComponent<HudText>();
            Assert.That(details.text, Does.Contain("BLUFOR").And.Contain("REDFOR").And.Contain("Potential salvage"));
            Assert.That(details.GetComponentInParent<ScrollRect>(), Is.Not.Null);
            Click("Close mission results");
            Assert.That(GameObject.Find("Mission results"), Is.Null);
        }

        private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
            .Single(button => button.name == name && button.gameObject.activeInHierarchy).onClick.Invoke();
    }
}
