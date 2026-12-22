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
    public sealed class PilotAbilitySceneTests
    {
        [UnityTest]
        public IEnumerator SpaSetupAndContextualChoicesUseActualFixtureState()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(Caption("Special pilot abilities"), Does.Contain("on").And.Contain("Current: on"));
            Click("Special pilot abilities");
            Assert.That(Caption("Special pilot abilities"), Does.Contain("off").And.Contain("Current: on"));
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Pilot ability test scenario");
            Click("Pilot ability test scenario");
            yield return null;
            Assert.That(Fixture("spa-40").State.HasSpa(PilotAbility.HumanTro), Is.False);

            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(Caption("Special pilot abilities"), Does.Contain("Current: off"));
            Click("Special pilot abilities");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Pilot ability test scenario");
            Click("Pilot ability test scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var specialist = Fixture("spa-40");
            var sword = Fixture("spa-42");
            Assert.That(specialist.State.HasSpa(PilotAbility.HumanTro), Is.True);
            foreach (var piece in Object.FindObjectsByType<UnitPiece>().Where(piece => piece.State.Definition.Id.StartsWith("spa-")))
                Assert.That(piece.State.Definition.Profile.PilotTraining.Restriction, Is.Null, piece.name);
            for (int i = 0; i < 24 && Caption("Turn and phase").Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(specialist, 1);
            Assert.That(view.HandleTab(), Is.True);
            Assert.That(Caption("Pilot ability choice"), Does.Contain("Human TRO").And.Contain("ready"));
            Click("Pilot ability choice");
            Assert.That(Caption("Pilot ability choice"), Does.Contain("armed"));
            Assert.That(specialist.State.HumanTroSpent, Is.False);
            Click("Cancel target");
            Assert.That(specialist.State.HumanTroSpent, Is.False);
            Assert.That(view.HandleTab(), Is.True);
            Click("Pilot ability choice");
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(specialist.State.HumanTroSpent, Is.True);

            view.SelectUnit(sword, 2);
            Assert.That(view.PhysicalShortcut(), Is.True);
            Assert.That(Caption("Pilot ability choice"), Does.Contain("Swordsman").And.Contain("+1 damage"));
            Click("Pilot ability choice");
            Assert.That(Caption("Pilot ability choice"), Does.Contain("critical"));
            Assert.That(view.CombatShortcut(false), Is.True);
        }

        private static UnitPiece Fixture(string id) =>
            Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Definition.Id == id);

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static string Caption(string name) => GameObject.Find(name).GetComponentInChildren<TMP_Text>().text;
    }
}
