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
                Click("Menu");
                Click("Scenarios");
                Click("Mission · Breakthrough");
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                var before = Object.FindObjectsByType<UnitPiece>()
                    .Where(piece => piece.State.Team == aiSide).ToDictionary(piece => piece.State, piece => piece.State.Position);
                Click("Menu");
                Click("Mission AI · Manual");
                if (aiSide == Team.Allied) Click("Mission AI · Enemy");
                Assert.That(view.Hud.CloseOpenDrawer(), Is.True);
                for (int frame = 0; frame < 90 && phase.text.Contains("Movement"); frame++)
                {
                    if (!phase.text.Contains(aiSide.ToString())) Click("Phase action");
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("Combat"), aiSide.ToString());
                Assert.That(before.Any(entry => !entry.Key.Position.Equals(entry.Value)), Is.True, aiSide.ToString());
                Click("Menu");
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
                Click("Menu");
                Click("Scenarios");
                Click("Mission · " + MissionTemplates.Title(kind));
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var label = GameObject.Find("Objective summary").GetComponentInChildren<TMP_Text>();
                Assert.That(label.text, Does.Contain(MissionTemplates.Title(kind)).And.Contain("VP"), kind.ToString());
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

        private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
            .Single(button => button.name == name && button.gameObject.activeInHierarchy).onClick.Invoke();
    }
}
