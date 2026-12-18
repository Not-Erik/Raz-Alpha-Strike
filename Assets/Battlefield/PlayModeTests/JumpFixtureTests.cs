using TMPro;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class JumpFixtureTests
    {
        [UnityTest]
        public IEnumerator AllFourAtlasesCanJumpThroughScenarioControls()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var names = new[] { "Allied Atlas", "Enemy Atlas", "Allied Atlas 2", "Enemy Atlas 5" };
            var landings = new[] { (6, 8), (10, 10), (13, 8), (15, 7) };
            var pieces = new UnitPiece[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                pieces[i] = GameObject.Find(names[i]).GetComponent<UnitPiece>();
                var definition = pieces[i].State.Definition;
                Assert.That(definition.Profile.IsPrototype, Is.True, names[i]);
                Assert.That(definition.GroundMove, Is.EqualTo(12), names[i]);
                Assert.That(definition.JumpMove, Is.EqualTo(12), names[i]);
            }
            for (int i = 0; i < pieces.Length; i++)
            {
                view.SelectUnit(pieces[i], i + 1);
                yield return null;
                Assert.That(GameObject.Find("Unit statistics").GetComponent<TMP_Text>().text,
                    Does.Contain($"{HudIcons.Mark(HudIcon.Movement)} 6{TacticalUnitCard.MovementSymbol}j"), names[i]);
                var jump = GameObject.Find("Action Jump");
                Assert.That(jump.GetComponent<HudHint>().Explanation, Does.StartWith("Jump"), names[i]);
                jump.GetComponent<Button>().onClick.Invoke();
                Assert.That(view.Movement.Mode, Is.EqualTo(MovementMode.Jump), names[i]);
                var (column, row) = landings[i];
                var target = Hex.FromOffset(column, row);
                view.Movement.Press(target, Vector2.zero, 1, false);
                Assert.That(view.Movement.Press(target, Vector2.zero, 1, false), Is.True, names[i]);
                view.Movement.Release(1, false);
                Assert.That(pieces[i].State.Position, Is.EqualTo(target), names[i]);
                Assert.That(pieces[i].State.Movement, Is.EqualTo(MovementMode.Jump), names[i]);
            }
        }
    }
}
