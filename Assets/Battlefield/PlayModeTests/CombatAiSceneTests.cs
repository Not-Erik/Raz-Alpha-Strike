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
    public sealed class CombatAiSceneTests
    {
        [UnityTest]
        public IEnumerator BothCombatFixturesProgressEnemyCombatWithoutManualCommands()
        {
            foreach (string name in new[] { "Target priority", "Mixed and melee" })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                Click("Menu");
                Click("Scenarios");
                Click($"AI combat · {name}");
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                for (int step = 0; step < 12 && phase.text.Contains("/ Movement"); step++)
                {
                    Assert.That(view.CombatShortcut(true), Is.True, name);
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("/ Combat"), name);
                Assert.That(phase.text, Does.Contain("Allied"), name);
                var targets = Object.FindObjectsByType<UnitPiece>().Where(piece => piece.State.Team == Team.Allied)
                    .Select(piece => piece.State).ToArray();
                var before = targets.Sum(unit => unit.Readout.Armor + unit.Readout.Structure);
                Click("Phase action");
                for (int frame = 0; frame < 30 && phase.text.Contains("/ Combat"); frame++) yield return null;
                Assert.That(phase.text, Does.Not.Contain("/ Combat"), name);
                Assert.That(targets.Sum(unit => unit.Readout.Armor + unit.Readout.Structure), Is.LessThan(before), name);
            }
        }

        private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
            .Single(button => button.name == name && button.gameObject.activeInHierarchy).onClick.Invoke();
    }
}
