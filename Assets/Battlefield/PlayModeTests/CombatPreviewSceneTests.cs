using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class CombatPreviewSceneTests
    {
        [UnityTest]
        public IEnumerator CombatClickPreviewsWithoutDeclaringOrChangingState()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            var button = GameObject.Find("Phase action").GetComponent<Button>();
            button.onClick.Invoke();
            view.SelectUnit(allied, 1);
            button.onClick.Invoke();
            view.SelectUnit(enemy, 2);
            button.onClick.Invoke();
            view.SelectUnit(allied, 3);
            var screen = Camera.main.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.52f);
            Assert.That(view.Hud.Contains(screen), Is.False);
            view.PressBoard(screen, 1, 4);
            var text = GameObject.Find("Shot details").GetComponent<Text>().text;
            Assert.That(text, Does.Contain("TN ").And.Contain("/36"));
            Assert.That(GameObject.Find("Combat sight line").GetComponent<LineRenderer>().enabled, Is.True);
            Assert.That(enemy.State.Readout.Armor, Is.EqualTo(enemy.State.Definition.Profile.Armor));
            button.onClick.Invoke();
            Assert.That(GameObject.Find("Attack preview"), Is.Null);
        }
    }
}
