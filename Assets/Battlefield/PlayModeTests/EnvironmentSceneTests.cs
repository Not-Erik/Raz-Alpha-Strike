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
    public sealed class EnvironmentSceneTests
    {
        [UnityTest]
        public IEnumerator EnvironmentIsOnByDefaultAndScenarioSwitchesRespectBothSettings()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(Caption("Environmental rules"), Does.Contain("Current: on"));
            Assert.That(GameObject.Find("Environmental conditions"), Is.Null);
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Storm and corrosion scenario");
            Click("Storm and corrosion scenario");
            yield return null;
            Assert.That(Caption("Environmental conditions"), Does.Contain("Night").And.Contain("Rain").And.Contain("Wind 4"));
            var overlay = GameObject.Find("Environmental hexes").GetComponent<MeshFilter>();
            Assert.That(overlay.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(GameObject.Find("Environmental conditions").GetComponent<Image>().raycastTarget, Is.False);

            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Click("Environmental rules");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Storm and corrosion scenario");
            Click("Storm and corrosion scenario");
            yield return null;
            Assert.That(GameObject.Find("Environmental conditions"), Is.Null);
            Assert.That(overlay.sharedMesh.vertexCount, Is.Zero);

            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Click("Environmental rules");
            Click("Fire and smoke");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Low gravity and fire scenario");
            Click("Low gravity and fire scenario");
            yield return null;
            Assert.That(Caption("Environmental conditions"), Does.Contain(0.7m.ToString("0.##")).And.Contain("Hot"));
            Assert.That(overlay.sharedMesh.vertexCount, Is.EqualTo(24), "Only the localized EMI perimeter remains.");

            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Click("Fire and smoke");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Low gravity and fire scenario");
            Click("Low gravity and fire scenario");
            yield return null;
            Assert.That(overlay.sharedMesh.vertexCount, Is.GreaterThan(24));
            var pieces = Object.FindObjectsByType<UnitPiece>();
            Assert.That(pieces.Any(piece => piece.State.GroundMove > piece.State.Definition.GroundMove), Is.True);
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static string Caption(string name) => GameObject.Find(name).GetComponentInChildren<TMP_Text>().text;
    }
}
