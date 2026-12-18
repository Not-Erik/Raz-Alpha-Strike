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
        public IEnumerator UrbanFixtureCreatesBuildingGeometryAndSupportsGroundToRoofControls()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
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
            var outside = Hex.FromOffset(6, 10);
            Assert.That(view.Movement.Plan.IsReachable(outside), Is.True);
            view.Movement.Press(outside, Vector2.zero, 1, false);
            Click("Roof movement");
            Assert.That(view.Movement.Plan.PreviewBuildingLevel(warehouse), Is.EqualTo(2));
            view.Movement.Press(warehouse, Vector2.zero, 1, false);
            Assert.That(view.Movement.Plan.BuildingLevelLocked, Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
            Assert.That(atlas.State.BuildingFloor, Is.EqualTo(2));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
