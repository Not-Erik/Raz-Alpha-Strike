using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class TurnSceneTests
    {
        [UnityTest]
        public IEnumerator AutomaticInitiativeAndManualOppositionAdvanceTwoTurns()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            var button = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(b => b.name == "Phase action");
            view.SelectUnit(enemy, 1);
            Assert.That(view.Movement.Active, Is.False);
            Assert.That(button.gameObject.activeSelf, Is.True);
            Assert.That(button.interactable, Is.False);
            int time = 2;
            foreach (string name in new[] { "Allied Atlas", "Enemy Atlas", "Allied Atlas 2", "Enemy Atlas 5" })
            {
                var unit = GameObject.Find(name).GetComponent<UnitPiece>();
                view.SelectUnit(unit, time++);
                Assert.That(view.Movement.Active, Is.True);
                Assert.That(view.CombatShortcut(true), Is.True);
                Assert.That(unit.State.HasActed, Is.True);
            }
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("Combat"));
            for (int i = 0; i < 4; i++) Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("End"));
            for (int i = 0; i < 3; i++) button.onClick.Invoke();
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("Turn 2 / Movement"));
            Assert.That(enemy.State.HasActed || allied.State.HasActed, Is.False);
        }
    }
}
