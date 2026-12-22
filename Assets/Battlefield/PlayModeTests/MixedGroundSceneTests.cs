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
    public sealed class MixedGroundSceneTests
    {
        [UnityTest]
        public IEnumerator MenuOpensMixedScenarioWithVehicleReadoutsAndRegressionMapRemainsAvailable()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Assert.That(Object.FindObjectsByType<UnitPiece>().Count(piece => piece.GetComponent<BoxCollider>() != null), Is.EqualTo(4));
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;

            var pieces = Object.FindObjectsByType<UnitPiece>().Where(piece => piece.GetComponent<BoxCollider>() != null).ToArray();
            Assert.That(pieces.Length, Is.EqualTo(21));
            var tank = pieces.Single(piece => piece.State.Definition.Id == "ground-tracked");
            var hover = pieces.Single(piece => piece.State.Definition.Profile.Motive == GroundMotive.Hover);
            var industrial = pieces.Single(piece => piece.State.Definition.Profile.Kind == UnitKind.IndustrialMech);
            Assert.That(tank.transform.Find("Model pivot/Hull"), Is.Not.Null);
            Assert.That(industrial.transform.Find("Model pivot/Cab"), Is.Not.Null);
            Assert.That(tank.transform.Find("Heat light"), Is.Null);
            Assert.That(industrial.transform.Find("Heat light"), Is.Not.Null);
            Assert.That(tank.GetComponent<BoxCollider>().size.y, Is.LessThan(industrial.GetComponent<BoxCollider>().size.y));
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Hud.ShowUnit(tank.State);
            view.Hud.RefreshActions();
            Assert.That(GameObject.Find("Heat counter"), Is.Null);
            Assert.That(GameObject.Find("Movement"), Is.Null);
            Assert.That(GameObject.Find("Action Jump"), Is.Null);
            Assert.That(GameObject.Find("Action Dfa"), Is.Null);
            Assert.That(GameObject.Find("Unit damage statistics").GetComponent<TMP_Text>().text, Does.Contain("3/2/1"));
            view.Hud.ShowUnit(hover.State);
            Assert.That(GameObject.Find("Unit damage statistics").GetComponent<TMP_Text>().text, Does.Contain("0*"));
            Assert.That(GameObject.Find("ARS"), Is.Not.Null);
            view.Hud.ShowUnit(industrial.State);
            Assert.That(GameObject.Find("Heat counter"), Is.Not.Null);
            Assert.That(GameObject.Find("MEL"), Is.Not.Null);

            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Small");
            Click("Small");
            yield return null;
            Assert.That(Object.FindObjectsByType<UnitPiece>().Count(piece => piece.GetComponent<BoxCollider>() != null), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator InfantryFixturesExposeOnlyApplicableReadoutsAndAntiMechAction()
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
            var infantry = pieces.Single(piece => piece.State.Definition.Id == "inf-test");
            var armor = pieces.Single(piece => piece.State.Definition.Id == "ba-test");
            Assert.That(infantry.transform.Find("Model pivot/Infantry helmet"), Is.Not.Null);
            Assert.That(armor.transform.Find("Model pivot/Suit helmet"), Is.Not.Null);
            Assert.That(armor.transform.Find("Front indicator"), Is.Null);
            view.SelectUnit(infantry, 1);
            Assert.That(GameObject.Find("Heat counter"), Is.Null);
            Assert.That(GameObject.Find("Armor counter"), Is.Null);
            Assert.That(GameObject.Find("Engine"), Is.Null);
            Assert.That(GameObject.Find("Action Charge"), Is.Null);
            Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(armor, 2);
            Assert.That(view.Movement.Mode, Is.EqualTo(MovementMode.Jump));
            Assert.That(GameObject.Find("Action Jump"), Is.Not.Null);
            Assert.That(GameObject.Find("Action Ground"), Is.Null);
            Assert.That(GameObject.Find("Action Dfa"), Is.Null);
            Assert.That(GameObject.Find("Armor counter"), Is.Not.Null);
            for (int slot = 1; slot < pieces.Length; slot++) Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(infantry, 3);
            Assert.That(view.ExecuteAction(BattleAction.Physical), Is.True);
            Assert.That(GameObject.Find("Firing mode").GetComponent<TMP_Text>().text, Is.EqualTo("Anti-Mech"));
            Assert.That(GameObject.Find("Required attack roll").GetComponent<TMP_Text>().text, Does.StartWith(HudIcons.Mark(HudIcon.Dice)));
        }

        [UnityTest]
        public IEnumerator TransportActionsBoardAndUnloadInfantryInThePlayableMixedFixture()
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
            var passenger = pieces.Single(piece => piece.State.Definition.Id == "inf-test");
            var carrier = pieces.Single(piece => piece.State.Definition.Id == "transport-test");
            var exit = passenger.State.Position;
            view.SelectUnit(passenger, 1);
            Assert.That(view.Hud.PressAction(7), Is.True);
            var aim = Camera.main.WorldToScreenPoint(carrier.transform.position + Vector3.up * 0.4f);
            view.PressBoard(aim, 1, 2);
            Assert.That(passenger.State.Carrier, Is.SameAs(carrier.State));
            Assert.That(passenger.gameObject.activeSelf, Is.False);
            Assert.That(carrier.State.UsedInfantryCapacity, Is.EqualTo(3));
            Assert.That(view.Hud.PressAction(7), Is.False);

            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < 2 * pieces.Length && !phase.text.Contains("End"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(phase.text, Does.Contain("End"));
            var phaseAction = Object.FindObjectsByType<Button>(FindObjectsInactive.Include)
                .Single(button => button.name == "Phase action");
            for (int step = 0; step < 3 && phase.text.Contains("/ End"); step++) phaseAction.onClick.Invoke();
            Assert.That(phase.text, Does.Contain("Turn 2 / Movement"));

            view.SelectUnit(carrier, 3);
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.Hud.PressAction(8), Is.True);
            var map = BattlefieldMap.CreateGroundFixture();
            var landing = Camera.main.WorldToScreenPoint(MovementOverlay.Position(map, exit, BattlefieldView.ElevationStep));
            view.PressBoard(landing, 1, 4);
            Assert.That(passenger.State.Carrier, Is.Null);
            Assert.That(passenger.gameObject.activeSelf, Is.True);
            Assert.That(passenger.State.Position, Is.EqualTo(exit));
            Assert.That(view.Movement.Plan.Remaining, Is.EqualTo(3));
            Assert.That(view.Hud.PressAction(9), Is.True);
            Assert.That(carrier.State.Passengers, Is.Empty);
        }

        [UnityTest]
        public IEnumerator MixedFixtureWeaponSelectorRefreshesAndDeclaresSpecialAttack()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < 21 && phase.text.Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(phase.text, Does.Contain("Combat"));
            var tank = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None)
                .Single(piece => piece.State.Definition.Id == "ground-tracked");
            view.SelectUnit(tank, 3);
            Assert.That(view.Hud.PressAction(1), Is.True);
            Assert.That(GameObject.Find("Cycle weapon"), Is.Not.Null);
            Assert.That(GameObject.Find("Overheat"), Is.Null, "The tracked tank has no OV.");
            string Mode() => GameObject.Find("Firing mode").GetComponent<TMP_Text>().text;
            var panel = GameObject.Find("Attack preview").GetComponent<RectTransform>();
            var selector = (RectTransform)panel.Find("Attack controls/Firing mode selector");
            Assert.That(panel.InverseTransformPoint(selector.TransformPoint(selector.rect.center)).x, Is.EqualTo(0).Within(0.01f));
            string first = Mode();
            Click("Previous firing mode");
            Assert.That(Mode(), Is.Not.EqualTo(first));
            Click("Next firing mode");
            Assert.That(Mode(), Is.EqualTo(first));
            string initialDamage = GameObject.Find("Predicted attack damage").GetComponent<TMP_Text>().text;
            Click("Cycle weapon");
            Assert.That(Mode(), Is.EqualTo("AC"));
            Assert.That(GameObject.Find("Predicted attack damage").GetComponent<TMP_Text>().text, Is.Not.EqualTo(initialDamage));
            Assert.That(GameObject.Find("Required attack roll").GetComponent<TMP_Text>().text, Does.StartWith(HudIcons.Mark(HudIcon.Dice)));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(GameObject.Find("Cycle weapon"), Is.Null);
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
