using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class VtolSceneTests
    {
        [UnityTest]
        public IEnumerator AltitudeControlsAndFlightAnimationKeepBaseOnTerrain()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var scout = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None).Single(piece => piece.State.Definition.Id == "vtol-test");
            var utility = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None).Single(piece => piece.State.Definition.Id == "vtol-support-test");
            Assert.That(utility.State.Altitude, Is.EqualTo(3));
            Assert.That(utility.transform.localPosition.y, Is.Zero);
            Assert.That(utility.transform.Find("Model pivot").position.y, Is.EqualTo(3 * BattlefieldView.ElevationStep).Within(0.001f));
            Assert.That(utility.transform.Find("Model pivot/Rotor"), Is.Not.Null);

            view.SelectUnit(scout, 5);
            Assert.That(GameObject.Find("VTOL altitude controls"), Is.Not.Null);
            Assert.That(GameObject.Find("Action Jump"), Is.Null);
            Assert.That(view.PhysicalShortcut(), Is.False);
            Assert.That(view.Movement.Plan.FlightAltitude, Is.EqualTo(1));
            Click("Raise altitude");
            Assert.That(view.Movement.Plan.FlightAltitude, Is.EqualTo(2));
            Click("Lower altitude");
            Click("Lower altitude");
            Assert.That(view.Movement.Plan.FlightAltitude, Is.Zero);
            Assert.That(GameObject.Find("Toggle landing"), Is.Null);
            var pond = Hex.FromOffset(6, 4);
            Assert.That(view.Movement.Plan.IsReachable(pond), Is.False);
            Assert.That(view.Movement.Plan.CanPreviewFlight(pond), Is.True);
            view.Movement.Hover(pond, Vector2.zero, false);
            Assert.That(GameObject.Find("Altitude readout").GetComponent<Text>().text, Does.Contain("Crash"));
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(view.Movement.VerticalOnly, Is.True);
            Assert.That(view.Movement.Plan.CanPreviewFlight(pond), Is.False);
            Click("Raise altitude");
            Click("Raise altitude");

            var origin = scout.State.Position;
            Assert.That(view.Movement.Plan.WaypointCount, Is.Zero);
            Assert.That(scout.State.Altitude, Is.Null);
            view.Animation.Speed = PlaybackSpeed.Normal;
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(scout.State.Altitude, Is.EqualTo(2));
            Assert.That(scout.State.Position, Is.EqualTo(origin));
            Assert.That(scout.State.UsedVtolMovement, Is.True);
            Assert.That(view.Animation.Busy, Is.True);
            Assert.That(GameObject.Find("VTOL altitude controls"), Is.Null);
            yield return new WaitUntil(() => !view.Animation.Busy);
            Assert.That(scout.transform.localPosition.y, Is.Zero);
            Assert.That(scout.transform.Find("Model pivot").position.y, Is.EqualTo(2 * BattlefieldView.ElevationStep).Within(0.001f));
            Assert.That(view.Movement.Plan?.Unit, Is.Not.SameAs(scout.State));
        }

        [UnityTest]
        public IEnumerator HoldLandsAtTerrainLevelAndSecondClickConfirmsOnce()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            Assert.That(view.CombatShortcut(true), Is.True);
            var utility = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None)
                .Single(piece => piece.State.Definition.Id == "vtol-support-test");
            view.SelectUnit(utility, 5);
            Assert.That(view.Hud.PressAction(4), Is.True);
            for (int level = 3; level > 0; level--) Click("Lower altitude");
            Assert.That(view.Movement.Plan.FlightAltitude, Is.Zero);
            Assert.That(GameObject.Find("Altitude readout").GetComponent<Text>().text, Does.Contain("Land").And.Contain("6"));
            Assert.That(GameObject.Find("Lower altitude").GetComponent<Button>().interactable, Is.False);

            var origin = utility.State.Position;
            Vector2 baseScreen = Camera.main.WorldToScreenPoint(utility.transform.position + Vector3.up * UnitPiece.BaseHeight);
            Assert.That(view.PressBoard(baseScreen, 1, 6), Is.False);
            Assert.That(utility.State.Altitude, Is.EqualTo(3));
            Assert.That(view.PressBoard(baseScreen, 1, 6.1f), Is.True);
            view.ReleaseBoard(baseScreen, 1);
            Assert.That(utility.State.Altitude, Is.Null);
            Assert.That(utility.State.Position, Is.EqualTo(origin));
            Assert.That(utility.State.UsedVtolMovement, Is.True);
            Assert.That(utility.State.Readout.Armor, Is.EqualTo(utility.State.MaxArmor));
            view.ReleaseBoard(baseScreen, 1);
            Assert.That(utility.State.Altitude, Is.Null);
        }

        [UnityTest]
        public IEnumerator SelectingTheAirborneModelDrawsItsActualAttackLine()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int slot = 0; slot < 10; slot++) Assert.That(view.CombatShortcut(true), Is.True);
            var utility = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None)
                .Single(piece => piece.State.Definition.Id == "vtol-support-test");
            var model = utility.transform.Find("Model pivot");
            var collider = model.GetComponent<BoxCollider>();
            Vector2 screen = Camera.main.WorldToScreenPoint(model.TransformPoint(collider.center));
            Assert.That(view.Hud.Contains(screen), Is.False);
            view.PressBoard(screen, 12, 6);
            Assert.That(GameObject.Find("Shot details").GetComponent<Text>().text, Does.Contain("VTL-AMP").And.Contain("Airborne +1"));
            var line = GameObject.Find("Combat sight line").GetComponent<LineRenderer>();
            Assert.That(line.enabled, Is.True);
            Assert.That(line.GetPosition(1).y, Is.EqualTo(4 * BattlefieldView.ElevationStep + UnitPiece.BaseHeight).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator TrackedFixtureShowsFlakOddsAndExpectedDamageAgainstAirborneVtol()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int slot = 0; slot < 10; slot++) Assert.That(view.CombatShortcut(true), Is.True);
            var pieces = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None);
            view.SelectUnit(pieces.Single(piece => piece.State.Definition.Id == "ground-tracked"), 5);
            var utility = pieces.Single(piece => piece.State.Definition.Id == "vtol-support-test");
            var collider = utility.transform.Find("Model pivot").GetComponent<BoxCollider>();
            Vector2 screen = Camera.main.WorldToScreenPoint(collider.transform.TransformPoint(collider.center));
            view.PressBoard(screen, 12, 6);
            string shot = GameObject.Find("Shot details").GetComponent<Text>().text;
            Assert.That(shot, Does.Contain("VTL-AMP").And.Contain("FLK 1 on near miss").And.Contain("Avg"));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
