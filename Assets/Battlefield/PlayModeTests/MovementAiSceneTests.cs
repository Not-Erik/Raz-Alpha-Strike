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
    public sealed class MovementAiSceneTests
    {
        [UnityTest]
        public IEnumerator EachScenarioUsesEnemyMovementAndHandsControlBackInCombat()
        {
            foreach (string scenario in new[] { "Open", "Urban", "Mixed units", "Bridges" })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario($"AI movement · {scenario}");
                Click($"AI movement · {scenario}");
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                yield return null;

                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                var units = Object.FindObjectsByType<UnitPiece>();
                var enemies = units.Where(piece => piece.State.Team == Team.Enemy && piece.State.GroundMove > 0).ToArray();
                var original = enemies.Select(piece => piece.State.Position).ToArray();
                Assert.That(enemies, Is.Not.Empty, scenario);
                for (int i = 0; i < 75 && phase.text.Contains("Movement"); i++)
                {
                    if (phase.text.Contains("Allied"))
                        Assert.That(view.CombatShortcut(true), Is.True, scenario);
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("Combat"), scenario);
                Assert.That(enemies.All(piece => piece.State.HasActed), Is.True, scenario);
                if (scenario == "Open")
                    Assert.That(enemies.Where((piece, index) => !piece.State.Position.Equals(original[index])), Is.Not.Empty);
                string combat = phase.text;
                yield return null;
                Assert.That(phase.text, Is.EqualTo(combat), "Phase 4A must leave attack selection manual.");
            }
        }

        private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
            .Single(button => button.name == name && button.gameObject.activeInHierarchy).onClick.Invoke();
    }
}
