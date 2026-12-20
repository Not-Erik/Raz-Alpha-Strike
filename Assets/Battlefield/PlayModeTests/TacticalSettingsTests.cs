using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class TacticalSettingsTests
    {
        [Test]
        public void SettingsRoundTripAndNormalizeDisplayAndRenderingValues()
        {
            var value = new TacticalSettings { width = 2560, height = 1440, window = FullScreenMode.Windowed,
                master = -.5f, sfx = .42f, renderScale = .85f, msaa = 6, pointer = 50, attack = AttackMethod.DualFactor };
            var restored = TacticalSettings.Decode(JsonUtility.ToJson(value));
            Assert.That(restored.width, Is.EqualTo(2560));
            Assert.That(restored.height, Is.EqualTo(1440));
            Assert.That(restored.window, Is.EqualTo(FullScreenMode.Windowed));
            Assert.That(restored.master, Is.Zero);
            Assert.That(restored.sfx, Is.EqualTo(.42f));
            Assert.That(restored.renderScale, Is.EqualTo(.85f));
            Assert.That(restored.msaa, Is.EqualTo(1));
            Assert.That(restored.pointer, Is.EqualTo(3));
            Assert.That(restored.attack, Is.EqualTo(AttackMethod.DualFactor));
        }

        [Test]
        public void DisplayPreviewKeepsLastCommittedDimensionsUntilConfirmed()
        {
            var data = new TacticalSettings();
            var preview = new DisplayConfirmation();
            preview.Start(data, 1600, 900, FullScreenMode.Windowed, 32);
            Assert.That(preview.Committed(data).width, Is.EqualTo(1920));
            Assert.That(preview.Expired(46.99f), Is.False);
            Assert.That(preview.Expired(47), Is.True);
            preview.Revert(data);
            Assert.That(data.width, Is.EqualTo(1920));
            Assert.That(data.window, Is.EqualTo(FullScreenMode.FullScreenWindow));
            preview.Start(data, 1600, 900, FullScreenMode.Windowed, 60);
            preview.Keep();
            Assert.That(preview.Pending, Is.False);
            Assert.That(preview.Committed(data).width, Is.EqualTo(1600));
        }

        [UnityTest]
        public IEnumerator MainMenuOpensEditorsAndDisplayConfirmation()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Editors");
            Assert.That(GameObject.Find("Map Editor"), Is.Not.Null);
            Assert.That(GameObject.Find("Scenario Editor"), Is.Not.Null);
            Assert.That(GameObject.Find("Database Editor"), Is.Not.Null);
            Click("Close drawer");
            Click("Settings");
            Click("Display");
            Click("Display window mode");
            Assert.That(GameObject.Find("Keep display changes"), Is.Not.Null);
            Click("Revert display changes");
            Assert.That(GameObject.Find("Display window mode"), Is.Not.Null);

            static void Click(string name)
            {
                var control = GameObject.Find(name);
                Assert.That(control, Is.Not.Null, name);
                control.GetComponent<Button>().onClick.Invoke();
            }
        }
    }
}
