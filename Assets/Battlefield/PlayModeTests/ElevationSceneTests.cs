using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ElevationSceneTests
    {
        [UnityTest]
        public IEnumerator DefaultRouteUsesAllowanceBeforeSecondClimb()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            GameObject.Find("Phase action").GetComponent<Button>().onClick.Invoke();
            PickUnit(view, unit);
            Vector2 shelf = ScreenAt(view, 10, 7, 0.36f);
            Vector2 ridge = ScreenAt(view, 11, 7, 0.72f);
            Assert.That(view.PressBoard(shelf, 1, 4), Is.False, "First press locks the waypoint.");
            Assert.That(GameObject.Find("Action hint").GetComponent<Text>().text, Does.Contain("0″ left"));
            Assert.That(view.PressBoard(ridge, 1, 5), Is.False);
            Assert.That(view.PressBoard(shelf, 1, 6), Is.True, "The second climb must leave the locked shelf unchanged.");
            view.ReleaseBoard(shelf, 1);
            Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(10, 7)));
            Assert.That(unit.transform.position.y, Is.EqualTo(0.36f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ElevationTestStartsTraverseBothDirectionsThroughScenePicking()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            for (int level = 1; level <= 2; level++)
            {
                GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
                GameObject.Find($"Elevation level {level}").GetComponent<Button>().onClick.Invoke();
                yield return null;

                var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
                int from = 9 + level;
                int destinationLevel = 3 - level;
                int destination = 9 + destinationLevel;
                Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(from, 7)));
                Assert.That(unit.transform.position.y, Is.EqualTo(level * 0.36f).Within(0.001f));
                GameObject.Find("Phase action").GetComponent<Button>().onClick.Invoke();
            PickUnit(view, unit);
                Vector2 target = ScreenAt(view, destination, 7, destinationLevel * 0.36f);
                Assert.That(view.Hud.Contains(target), Is.False);
                Assert.That(view.PressBoard(target, 1, 4), Is.False);
                Assert.That(GameObject.Find("Action hint").GetComponent<Text>().text, Does.Contain("6″ left"));
                Assert.That(view.PressBoard(target, 1, 5), Is.True);
                Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(from, 7)));
                view.ReleaseBoard(target, 1);
                Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(destination, 7)));
                Assert.That(unit.transform.position.y, Is.EqualTo(destinationLevel * 0.36f).Within(0.001f));
            }
        }

        [UnityTest]
        public IEnumerator StandardDefaultDeploymentCanReachLevelTwoWithTwelveInches()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Standard").GetComponent<Button>().onClick.Invoke();
            yield return null;
            var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(14, 7)));
            Assert.That(unit.State.Definition.GroundMove, Is.EqualTo(12));
            GameObject.Find("Phase action").GetComponent<Button>().onClick.Invoke();
            PickUnit(view, unit);
            Vector2 target = ScreenAt(view, 12, 6, 0.72f);
            Assert.That(view.PressBoard(target, 1, 4), Is.False);
            Assert.That(GameObject.Find("Action hint").GetComponent<Text>().text, Does.Contain("0″ left"));
            Assert.That(view.PressBoard(target, 1, 5), Is.True);
            view.ReleaseBoard(target, 1);
            Assert.That(unit.State.Position, Is.EqualTo(Hex.FromOffset(12, 6)));
            Assert.That(unit.transform.position.y, Is.EqualTo(0.72f).Within(0.001f));
        }

        private static void PickUnit(BattlefieldView view, UnitPiece unit)
        {
            var screen = Camera.main.WorldToScreenPoint(unit.transform.position + Vector3.up * 0.52f);
            Assert.That(view.Hud.Contains(screen), Is.False);
            view.PressBoard(screen, 1, 2);
            Assert.That(view.Movement.Active, Is.True);
        }

        private static Vector2 ScreenAt(BattlefieldView view, int column, int row, float expectedHeight)
        {
            var cell = view.transform.Find($"Terrain/Hex {column},{row}");
            Assert.That(cell.position.y, Is.EqualTo(expectedHeight).Within(0.001f));
            return Camera.main.WorldToScreenPoint(cell.position);
        }
    }
}
