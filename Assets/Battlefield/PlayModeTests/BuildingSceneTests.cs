using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class BuildingSceneTests
    {
        [UnityTest]
        public IEnumerator UrbanFixtureCreatesBuildingGeometryAndSupportsRoofAsAnOrdinaryWaypoint()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban combat scenario");
            Click("Urban combat scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var warehouse = Hex.FromOffset(7, 10);
            var volume = GameObject.Find($"Warehouse {warehouse.ToOffset()}");
            Assert.That(volume, Is.Not.Null);
            Assert.That(volume.GetComponent<Collider>().enabled, Is.True);
            Assert.That(volume.transform.localScale.y, Is.EqualTo(2 * BattlefieldView.ElevationStep).Within(0.01));
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Position.Equals(Hex.FromOffset(5, 9)));
            view.SelectUnit(atlas, 1);
            Assert.That(view.Movement.Plan.IsReachable(warehouse), Is.True);
            Assert.That(GameObject.Find("Roof movement"), Is.Null);
            Assert.That(GameObject.Find("Interior floor"), Is.Null);
            Assert.That(view.Movement.Plan.PreviewBuildingLevel(warehouse), Is.EqualTo(2));
            view.Movement.Press(warehouse, Vector2.zero, 1, false);
            Assert.That(view.Movement.Plan.BuildingLevelLocked, Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
            Assert.That(atlas.State.BuildingFloor, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator LoadOpensAnInteriorRouteWithoutACompatibleCarrier()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban combat scenario");
            Click("Urban combat scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var infantry = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Position.Equals(Hex.FromOffset(5, 10)));
            var interior = Hex.FromOffset(7, 10);
            view.SelectUnit(infantry, 1);
            Assert.That(view.ExecuteAction(BattleAction.Load), Is.True);
            Assert.That(view.Movement.Plan.BuildingEntry, Is.True);
            Assert.That(view.Movement.Plan.IsReachable(interior), Is.True);
            Assert.That(view.Movement.Plan.IsReachable(Hex.FromOffset(6, 10)), Is.False);
            view.Movement.Press(interior, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(infantry.State.BuildingPosition, Is.EqualTo(BuildingPosition.Interior));
            Assert.That(infantry.State.BuildingFloor, Is.EqualTo(1));
            Assert.That(infantry.State.Carrier, Is.Null);
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
