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
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario($"AI combat · {name}");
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

        [UnityTest]
        public IEnumerator CombinedArmsFixturesLoadAndAdvanceThroughEnemyActivation()
        {
            foreach (string name in new[] { "AI combat · Combined arms", "AI movement · Airlift and bridges" })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario(name);
                Click(name);
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                Assert.That(Object.FindObjectsByType<UnitPiece>().Any(piece =>
                    piece.State.Team == Team.Enemy && piece.State.Definition.Profile.IsVtol && piece.State.Definition.Transport.Infantry > 0), Is.True, name);
                for (int frame = 0; frame < 120 && phase.text.Contains("/ Movement"); frame++)
                {
                    if (phase.text.Contains("Allied")) view.CombatShortcut(true);
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("/ Combat"), name);
                for (int frame = 0; frame < 120 && phase.text.Contains("/ Combat"); frame++)
                {
                    if (phase.text.Contains("Allied")) Click("Phase action");
                    yield return null;
                }
                Assert.That(phase.text, Does.Not.Contain("/ Combat"), name);
            }
        }

        [UnityTest]
        public IEnumerator HeatFixturesExerciseCoolingAndFinishingThroughTheNormalPhaseControls()
        {
            foreach (bool cooling in new[] { true, false })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario(cooling ? "AI heat · Cooling and withdrawal" : "AI heat · Finishing and risk");
                Click(cooling ? "AI heat · Cooling and withdrawal" : "AI heat · Finishing and risk");
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Animation.Speed = PlaybackSpeed.Instant;
                var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
                var pieces = Object.FindObjectsByType<UnitPiece>();
                var actor = pieces.Select(piece => piece.State).First(unit => unit.Readout.Heat == HeatStage.Two);
                var shutDown = pieces.Select(piece => piece.State).SingleOrDefault(unit => unit.Readout.Heat == HeatStage.Shutdown);
                Assert.That(actor.Overheat, Is.EqualTo(2));
                Assert.That(shutDown != null, Is.EqualTo(cooling));
                for (int frame = 0; frame < 45 && phase.text.Contains("/ Movement"); frame++)
                {
                    if (!cooling || !phase.text.Contains("Enemy")) view.CombatShortcut(true);
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("/ Combat"));
                for (int frame = 0; frame < 45 && phase.text.Contains("/ Combat"); frame++)
                {
                    if (phase.text.Contains("Allied")) Click("Phase action");
                    yield return null;
                }
                Assert.That(phase.text, Does.Contain("/ End"));
                for (int frame = 0; frame < 15 && shutDown?.Readout.Heat == HeatStage.Shutdown; frame++) yield return null;
                if (cooling)
                {
                    Assert.That(shutDown.Readout.Heat, Is.EqualTo(HeatStage.Cool));
                    Assert.That(shutDown.Position, Is.EqualTo(Hex.FromOffset(10, 12)));
                }
            }
        }

        private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
            .Single(button => button.name == name && button.gameObject.activeInHierarchy).onClick.Invoke();
    }
}
