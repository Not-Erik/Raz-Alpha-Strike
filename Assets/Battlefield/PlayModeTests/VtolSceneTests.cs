using TMPro;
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
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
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
            Assert.That(GameObject.Find("Altitude readout").GetComponent<TMP_Text>().text, Does.Contain("Crash"));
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
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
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
            Assert.That(GameObject.Find("Altitude readout").GetComponent<TMP_Text>().text, Does.Contain("Land").And.Contain("6"));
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
        public IEnumerator HoldConfirmsUnchangedLandedAndAirborneStates()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var pieces = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None);
            var scout = pieces.Single(piece => piece.State.Definition.Id == "vtol-test");
            var utility = pieces.Single(piece => piece.State.Definition.Id == "vtol-support-test");
            var origin = scout.State.Position;
            view.SelectUnit(scout, 1);
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(GameObject.Find("Altitude readout").GetComponent<TMP_Text>().text, Does.Contain("Hold landed"));
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(scout.State.Position, Is.EqualTo(origin));
            Assert.That(scout.State.Altitude, Is.Null);
            Assert.That(scout.State.HasActed, Is.True);

            origin = utility.State.Position;
            view.SelectUnit(utility, 2);
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(GameObject.Find("Altitude readout").GetComponent<TMP_Text>().text, Does.Contain("Hold level 3"));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(utility.State.Position, Is.EqualTo(origin));
            Assert.That(utility.State.Altitude, Is.EqualTo(3));
            Assert.That(utility.State.HasActed, Is.True);
            Assert.That(utility.State.UsedVtolMovement, Is.False);
        }

        [UnityTest]
        public IEnumerator MixedAirliftBoardsFliesDropsArmorAndLandsToUnloadInfantry()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var pieces = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None);
            var carrier = pieces.Single(piece => piece.State.Definition.Id == "vtol-transport-test");
            var infantry = pieces.Single(piece => piece.State.Definition.Id == "vtol-infantry-test");
            var armor = pieces.Single(piece => piece.State.Definition.Id == "vtol-armor-test");
            var origin = carrier.State.Position;
            var map = BattlefieldMap.CreateGroundFixture();
            Assert.That(map[origin].Elevation, Is.EqualTo(2));
            Assert.That(carrier.State.Altitude, Is.Null);
            var aim = Camera.main.WorldToScreenPoint(MovementOverlay.Position(map, origin, BattlefieldView.ElevationStep));

            view.SelectUnit(infantry, 1);
            Assert.That(view.Hud.PressAction(7), Is.True);
            view.PressBoard(aim, 1, 2);
            Assert.That(infantry.State.Carrier, Is.SameAs(carrier.State));
            Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(armor, 3);
            Assert.That(view.Hud.PressAction(7), Is.True);
            view.PressBoard(aim, 1, 4);
            Assert.That(armor.State.Carrier, Is.SameAs(carrier.State));
            Assert.That(carrier.State.UsedInfantryCapacity, Is.EqualTo(7));
            Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(carrier, 5);
            var destination = carrier.State.Position.Neighbor(HexDirection.North);
            Click("Raise altitude");
            Click("Raise altitude");
            Assert.That(view.Movement.Plan.IsReachable(destination), Is.True);
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(carrier.State.Position, Is.EqualTo(destination));
            Assert.That(carrier.State.Altitude, Is.EqualTo(5));
            Assert.That(view.Hud.PressAction(8), Is.False);

            NextAlliedMovement(view, pieces.Length, 2);

            view.SelectUnit(carrier, 6);
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(view.Hud.PressAction(8), Is.True);
            var exit = destination.Neighbor(HexDirection.NorthEast);
            var landing = Camera.main.WorldToScreenPoint(MovementOverlay.Position(map, exit, BattlefieldView.ElevationStep));
            view.PressBoard(landing, 1, 7);
            Assert.That(armor.State.Position, Is.EqualTo(exit));
            Assert.That(armor.gameObject.activeSelf, Is.True);
            Assert.That(armor.State.DroppedThisTurn, Is.True);
            Assert.That(infantry.State.Carrier, Is.SameAs(carrier.State));

            NextAlliedMovement(view, pieces.Length, 3);
            view.SelectUnit(carrier, 8);
            Assert.That(view.Hud.PressAction(4), Is.True);
            for (int level = 5; level > 2; level--) Click("Lower altitude");
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(carrier.State.Altitude, Is.Null);
            Assert.That(carrier.State.Position, Is.EqualTo(destination));
            Assert.That(view.Hud.PressAction(8), Is.True);
            var groundExit = Camera.main.WorldToScreenPoint(MovementOverlay.Position(map, origin, BattlefieldView.ElevationStep));
            view.PressBoard(groundExit, 1, 9);
            Assert.That(infantry.State.Position, Is.EqualTo(origin));
            Assert.That(infantry.State.Carrier, Is.Null);
            Assert.That(infantry.gameObject.activeSelf, Is.True);
            Assert.That(view.Movement.Plan.Remaining, Is.EqualTo(3));
        }

        private static void NextAlliedMovement(BattlefieldView view, int count, int turn)
        {
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < 2 * count && !phase.text.Contains("End"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(phase.text, Does.Contain("End"));
            var phaseAction = Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
                .Single(button => button.name == "Phase action");
            for (int step = 0; step < 3 && phase.text.Contains("/ End"); step++) phaseAction.onClick.Invoke();
            Assert.That(phase.text, Does.Contain($"Turn {turn} / Movement"));
            if (!phase.text.Split('\n')[0].Contains("Allied")) Assert.That(view.CombatShortcut(true), Is.True);
        }

        [UnityTest]
        public IEnumerator SelectingTheAirborneModelDrawsItsActualAttackLine()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int slot = 0; slot < 21; slot++) Assert.That(view.CombatShortcut(true), Is.True);
            var utility = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None)
                .Single(piece => piece.State.Definition.Id == "vtol-support-test");
            var model = utility.transform.Find("Model pivot");
            var collider = model.GetComponent<BoxCollider>();
            Vector2 screen = Camera.main.WorldToScreenPoint(model.TransformPoint(collider.center));
            Assert.That(view.Hud.Contains(screen), Is.False);
            view.PressBoard(screen, 12, 6);
            Assert.That(GameObject.Find("Attack target").GetComponent<TMP_Text>().text, Is.EqualTo("VTL-AMP"));
            Assert.That(GameObject.Find("Modifier Target").GetComponent<HudHint>().Explanation, Does.Contain("Airborne +1"));
            var line = GameObject.Find("Combat sight line").GetComponent<LineRenderer>();
            Assert.That(line.enabled, Is.True);
            Assert.That(line.GetPosition(1).y, Is.EqualTo(4 * BattlefieldView.ElevationStep + UnitPiece.BaseHeight).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator TrackedFixtureShowsFlakOddsAndExpectedDamageAgainstAirborneVtol()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int slot = 0; slot < 21; slot++) Assert.That(view.CombatShortcut(true), Is.True);
            var pieces = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None);
            view.SelectUnit(pieces.Single(piece => piece.State.Definition.Id == "ground-tracked"), 5);
            var utility = pieces.Single(piece => piece.State.Definition.Id == "vtol-support-test");
            var collider = utility.transform.Find("Model pivot").GetComponent<BoxCollider>();
            Vector2 screen = Camera.main.WorldToScreenPoint(collider.transform.TransformPoint(collider.center));
            view.PressBoard(screen, 12, 6);
            string shot = GameObject.Find("Shot details").GetComponent<TMP_Text>().text;
            Assert.That(GameObject.Find("Attack target").GetComponent<TMP_Text>().text, Is.EqualTo("VTL-AMP"));
            Assert.That(shot, Does.Contain("FLK 1 on near miss").And.Contain("Avg"));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
