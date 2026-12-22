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
    public sealed class BattlefieldSupportSceneTests
    {
        [UnityTest]
        public IEnumerator BspScenarioPurchasesAndReactsWithoutSpendingTheSelectedPilotsAction()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(Caption("Battlefield support"), Does.Contain("Current: on"));
            Assert.That(Caption("BSP test budget"), Does.Contain("12 per side"));
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("BSP and pilot test scenario");
            Click("BSP and pilot test scenario");
            yield return null;
            Assert.That(Caption("Battlefield support preview"), Does.Contain("Allied").And.Contain("12 remaining"));
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Hud.Inspect("Urban terrain · Elevation 2\nCover available", null);
            var terrain = (RectTransform)GameObject.Find("Terrain inspector").transform;
            var support = (RectTransform)GameObject.Find("Battlefield support controls").transform;
            Assert.That(support.parent, Is.SameAs(terrain.parent));
            Assert.That(-support.anchoredPosition.y, Is.GreaterThanOrEqualTo(terrain.rect.height + 4));
            foreach (string name in new[] { "Previous", "Next", "Buy", "Refund", "Ready" })
            {
                var button = GameObject.Find("BSP " + name).GetComponent<Button>();
                var buttonRect = (RectTransform)button.transform;
                Assert.That(buttonRect.anchoredPosition.x + buttonRect.rect.width, Is.LessThanOrEqualTo(support.rect.width));
                Assert.That(-buttonRect.anchoredPosition.y + buttonRect.rect.height, Is.LessThanOrEqualTo(support.rect.height));
            }
            Click("BSP Next");
            Click("BSP Previous");
            Click("BSP Buy");
            Assert.That(Caption("Battlefield support preview"), Does.Contain("10 remaining"));
            Click("BSP Refund");
            Assert.That(Caption("Battlefield support preview"), Does.Contain("12 remaining"));
            Click("BSP Buy");
            Click("BSP Ready");
            Assert.That(Caption("Battlefield support preview"), Does.Contain("Enemy").And.Contain("12 remaining"));
            for (int i = 0; i < (int)BattlefieldSupport.LightAirCover; i++) Click("BSP Next");
            Click("BSP Buy");
            Click("BSP Ready");
            yield return null;

            var pieces = Object.FindObjectsByType<UnitPiece>();
            var attacker = pieces.Single(piece => piece.State.Definition.Id == "spa-40");
            var target = pieces.Single(piece => piece.State.Definition.Id == "spa-55");
            Assert.That(attacker.State.HasSpa(PilotAbility.HumanTro), Is.True);
            for (int i = 0; i < pieces.Length && Caption("Turn and phase").Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            yield return null;

            Assert.That(Caption("Turn and phase"), Does.Contain("Combat").And.Contain("Allied"));
            Click("BSP Aim");
            var screen = Camera.main.WorldToScreenPoint(target.transform.position + Vector3.up * 0.5f);
            view.PressBoard(screen, 1, 1);
            Assert.That(Caption("Battlefield support preview"), Does.Contain("TN 5").And.Contain("1 damage"));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(Caption("Battlefield support preview"), Does.Contain("Enemy defense").And.Contain("Light TN 3"));
            Assert.That(view.CombatShortcut(true), Is.False);
            Click("BSP Light cover");
            Assert.That(attacker.State.HumanTroSpent, Is.False);
            Assert.That(Caption("Turn and phase"), Does.Contain("Combat").And.Contain("Allied"));
            Assert.That(GameObject.Find("BSP Light cover"), Is.Null);
        }

        [UnityTest]
        public IEnumerator DetailedLogDefaultsOnAndRetainsTheMenuPreferenceAcrossBattles()
        {
            const string key = "AlphaStrike.DetailedCombatLog";
            bool hadValue = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                yield return SceneManager.LoadSceneAsync("Battlefield");
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Hud.RecordBattleEvent("Recorded attack", null, "Intermediate calculation");
                view.Hud.RecordBattleEvent(null, null, "Detailed-only result");
                Click("Toggle combat log");
                var dock = GameObject.Find("Recent combat log");
                var rect = (RectTransform)dock.transform;
                var size = rect.sizeDelta;
                var recent = dock.GetComponentInChildren<TMP_Text>();
                Assert.That(recent.fontSize, Is.EqualTo(12.75f));
                Assert.That(recent.text, Does.Contain("Detailed-only result"));
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Assert.That(Caption("Detailed combat log"), Does.Contain("on"));
                Click("Detailed combat log");
                Assert.That(Caption("Detailed combat log"), Does.Contain("off"));
                Assert.That(PlayerPrefs.GetInt(key), Is.Zero);
                Assert.That(rect.sizeDelta, Is.EqualTo(size));
                Assert.That(recent.fontSize, Is.EqualTo(12.75f));
                Assert.That(recent.text, Does.Contain("Recorded attack").And.Not.Contain("Detailed-only result"));
                Click("Menu");
                Click("Log");
                var entries = Object.FindObjectsByType<TMP_Text>().Where(text => text.name == "Entry").ToArray();
                Assert.That(entries.Any(text => text.text == "Recorded attack" && text.fontSize == 12.75f), Is.True);
                Assert.That(entries.Any(text => text.text.Contains("Intermediate calculation")), Is.False);

                yield return SceneManager.LoadSceneAsync("Battlefield");
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Assert.That(Caption("Detailed combat log"), Does.Contain("off"));
                Click("Detailed combat log");
                Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(1));
            }
            finally
            {
                if (hadValue) PlayerPrefs.SetInt(key, saved);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static string Caption(string name)
        {
            var control = GameObject.Find(name);
            Assert.That(control, Is.Not.Null, name);
            return control.GetComponentInChildren<TMP_Text>().text;
        }
    }
}
