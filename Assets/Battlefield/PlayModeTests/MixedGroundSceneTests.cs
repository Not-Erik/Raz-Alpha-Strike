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
            Assert.That(pieces.Length, Is.EqualTo(6));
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

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
