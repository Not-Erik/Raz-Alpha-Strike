using System.Collections;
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
        public IEnumerator ManualOppositionAndPhaseControlsAdvanceTwoTurns()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            var button = GameObject.Find("Phase action").GetComponent<Button>();
            view.SelectUnit(allied, 1);
            Assert.That(view.Movement.Active, Is.False);
            button.onClick.Invoke();
            Assert.That(view.Movement.Active, Is.True);
            view.SelectUnit(enemy, 2);
            Assert.That(view.Movement.Active, Is.False);
            Assert.That(button.interactable, Is.False);
            view.SelectUnit(allied, 3);
            button.onClick.Invoke();
            Assert.That(allied.State.HasActed, Is.True);
            view.SelectUnit(enemy, 4);
            Assert.That(view.Movement.Active, Is.True);
            button.onClick.Invoke();
            Assert.That(enemy.State.HasActed, Is.True);
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("Combat"));
            for (int i = 0; i < 5; i++) button.onClick.Invoke();
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("Turn 2 / Initiative"));
            Assert.That(enemy.State.HasActed || allied.State.HasActed, Is.False);
            button.onClick.Invoke();
            Assert.That(GameObject.Find("Turn and phase").GetComponent<Text>().text, Does.Contain("Turn 2 / Movement"));
        }
    }
}
