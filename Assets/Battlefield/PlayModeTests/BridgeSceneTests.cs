using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class BridgeSceneTests
    {
        [UnityTest]
        public IEnumerator RiverSurfaceUsesDepthPaletteAndUrbanScenarioRendersBothDecks()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Scenarios");
            Click("River crossing scenario");
            yield return null;
            var shallow = Surface(2);
            var medium = Surface(4);
            var dark = Surface(5);
            var deeper = Surface(7);
            Assert.That(CenterColor(shallow), Is.EqualTo(new Color32(0x82, 0xC6, 0xE5, 255)));
            Assert.That(CenterColor(medium).r, Is.InRange(0x17, 0x81));
            Assert.That(CenterColor(dark), Is.EqualTo(new Color32(0x16, 0x2F, 0x80, 255)));
            Assert.That(deeper.sharedMaterial, Is.SameAs(dark.sharedMaterial));
            Assert.That(medium.transform.position.y, Is.EqualTo(shallow.transform.position.y));
            Assert.That(deeper.transform.position.y, Is.EqualTo(shallow.transform.position.y));
            Assert.That(GameObject.Find("Hex 12,7").transform.position.y, Is.EqualTo(-16 * BattlefieldView.ElevationStep).Within(0.001f));
            Assert.That(GameObject.Find("River crossing (12, 8)").transform.position.y, Is.EqualTo(BattlefieldView.ElevationStep));

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Position.Equals(Hex.FromOffset(11, 7)));
            view.SelectUnit(atlas, 1);
            yield return null;
            Click("Bridge Deck");
            view.Movement.Press(Hex.FromOffset(13, 8), Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.OnBridgeDeck, Is.True);
            Assert.That(atlas.transform.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Hex 13,8").transform.localPosition.y, Is.EqualTo(-BattlefieldView.ElevationStep));

            Click("Menu");
            Click("Scenarios");
            Click("Urban overpass scenario");
            yield return null;
            Assert.That(GameObject.Find("Urban overpass (8, 6)").transform.position.y, Is.EqualTo(2 * BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Building skybridge (10, 9)").transform.position.y, Is.EqualTo(4 * BattlefieldView.ElevationStep));
        }

        private static MeshRenderer Surface(int row) => GameObject.Find($"Water surface (12, {row})").GetComponent<MeshRenderer>();
        private static Color32 CenterColor(MeshRenderer mesh) => mesh.sharedMaterial.GetColor("_WaterColor");
        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
