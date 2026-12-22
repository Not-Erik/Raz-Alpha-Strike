using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ProceduralMapSceneTests
    {
        [UnityTest]
        public IEnumerator ShowcaseMenuLoadsThreePlayableSizesAndReturnsToTheHandcraftedBoard()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            foreach (var (label, size) in new[] { ("River valley", 16), ("Industrial district", 32), ("Alpine frontier", 48) })
            {
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario("Generated · " + label);
                Click("Generated · " + label);
                yield return null;
                var terrain = GameObject.Find("Terrain");
                Assert.That(terrain.GetComponentsInChildren<MeshCollider>().Count(item => item.name.StartsWith("Hex ")),
                    Is.EqualTo(size * 17), label);
                Assert.That(Object.FindObjectsByType<UnitPiece>().Any(), Is.True, label);
                Assert.That(terrain.GetComponentsInChildren<MeshRenderer>().Any(item => item.name.StartsWith("Street ")),
                    Is.True, label);
            }
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Assert.That(GameObject.Find("Terrain").GetComponentsInChildren<MeshCollider>().Count(item => item.name.StartsWith("Hex ")),
                Is.EqualTo(16 * 17));
        }

        [UnityTest]
        public IEnumerator ArmyBuilderPreviewCanRegenerateAndEnableTheProceduralSource()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Army Builder");
            Click("Map generation");
            yield return null;
            var pick = Object.FindObjectsByType<Button>().First(button =>
                button.GetComponentInChildren<HudText>()?.text == "Preview procedural map");
            pick.onClick.Invoke();
            var title = GameObject.Find("Generated map title").GetComponent<HudText>();
            Assert.That(title.text, Does.Contain("7301"));
            Assert.That(GameObject.Find("Generated map image").GetComponent<RawImage>().enabled, Is.True);
            Click("Regenerate map");
            Assert.That(title.text, Does.Contain("7302"));
            Click("Use generated map");
            Assert.That(GameObject.Find("Map generation").GetComponentInChildren<HudText>().text, Does.Contain("Procedural · 7302"));
        }

        private static void Click(string label)
        {
            var obj = GameObject.Find(label);
            Assert.That(obj, Is.Not.Null, label);
            obj.GetComponent<Button>().onClick.Invoke();
        }
    }
}
