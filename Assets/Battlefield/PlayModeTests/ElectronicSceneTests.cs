using TMPro;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ElectronicSceneTests
    {
        [UnityTest]
        public IEnumerator MixedEmitterShowsOnlyBoundaryAndKeepsColorInEccm()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed ground scenario");
            Click("Mixed ground scenario");
            yield return null;

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var industrial = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Definition.Id == "ground-industrial");
            view.SelectUnit(industrial, 1);
            yield return null;
            var readout = GameObject.Find("Electronic readout").GetComponent<TMP_Text>();
            Assert.That(readout.text, Does.Contain("ECM · 6 hexes"));
            var mesh = GameObject.Find("ECM coverage").GetComponent<MeshFilter>().sharedMesh;
            var map = BattlefieldMap.CreateGroundFixture();
            int edges = 0;
            for (int row = 0; row < map.Height; row++)
            for (int col = 0; col < map.Width; col++)
            {
                var hex = Hex.FromOffset(col, row);
                if (!ElectronicRules.Covers(industrial.State, hex)) continue;
                for (int side = 0; side < 6; side++)
                {
                    var neighbor = hex.Neighbor((HexDirection)side);
                    if (!map.Contains(neighbor) || !ElectronicRules.Covers(industrial.State, neighbor)) edges++;
                }
            }
            Assert.That(mesh.vertexCount, Is.EqualTo(edges * 8));
            var expected = new Color32(0x67, 0xEA, 0xFF, 255);
            Assert.That(mesh.colors32, Does.Contain(expected));
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < 21 && phase.text.Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            for (int i = 0; i < 2 && phase.text.Contains("Combat"); i++) Click("Phase action");
            Assert.That(phase.text, Does.Contain("End"));
            view.SelectUnit(industrial, 2);
            yield return null;
            var eccm = GameObject.Find("Select ECCM").GetComponent<Button>();
            Assert.That(eccm.GetComponentInChildren<TMP_Text>(), Is.Null);
            Assert.That(eccm.GetComponentInChildren<HudIconGraphic>().Icon, Is.EqualTo(HudIcon.Eccm));
            Assert.That(eccm.GetComponent<HudHint>().Explanation, Does.Contain("ECCM"));
            Click("Select ECCM");
            Assert.That(industrial.State.ElectronicMode, Is.EqualTo(ElectronicMode.Eccm));
            view.SelectUnit(industrial, 3);
            yield return null;
            Assert.That(readout.text, Does.Contain("ECCM · 6 hexes"));
            Assert.That(mesh.colors32, Does.Contain(expected));
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
