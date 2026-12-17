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
            Assert.That(Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None).Length, Is.EqualTo(4));
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;

            var pieces = Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None);
            Assert.That(pieces.Length, Is.EqualTo(10));
            var tank = pieces.Single(piece => piece.State.Definition.Profile.Motive == GroundMotive.Tracked);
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
            Assert.That(GameObject.Find("Unit damage statistics").GetComponent<Text>().text, Does.Contain("3/2/1"));
            view.Hud.ShowUnit(hover.State);
            Assert.That(GameObject.Find("Unit damage statistics").GetComponent<Text>().text, Does.Contain("0*"));
            Assert.That(GameObject.Find("ARS"), Is.Not.Null);
            view.Hud.ShowUnit(industrial.State);
            Assert.That(GameObject.Find("Heat counter"), Is.Not.Null);
            Assert.That(GameObject.Find("MEL"), Is.Not.Null);

            Click("Menu");
            Click("Small");
            yield return null;
            Assert.That(Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None).Length, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator InfantryFixturesExposeOnlyApplicableReadoutsAndAntiMechAction()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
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
            for (int slot = 1; slot < 10; slot++) Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(infantry, 3);
            Assert.That(view.ExecuteAction(BattleAction.Physical), Is.True);
            Assert.That(GameObject.Find("Shot details").GetComponent<Text>().text, Does.Contain("Anti-Mech").And.Contain("TN "));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
