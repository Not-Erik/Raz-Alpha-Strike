using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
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
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("River crossing scenario");
            Click("River crossing scenario");
            yield return null;
            var exterior = Surface(0).GetComponent<MeshFilter>().sharedMesh;
            var interior = Surface(2).GetComponent<MeshFilter>().sharedMesh;
            Assert.That(exterior.bounds.min.y, Is.EqualTo(-1));
            Assert.That(exterior.bounds.max.y, Is.Zero);
            Assert.That(interior.bounds.min.y, Is.Zero);
            Assert.That(Surface(0).GetComponent<MeshCollider>().sharedMesh.bounds.min.y, Is.Zero);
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
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(piece =>
                !piece.IsMovementGhost && piece.State.Position.Equals(Hex.FromOffset(11, 7)));
            view.SelectUnit(atlas, 1);
            yield return null;
            Assert.That(GameObject.Find("Bridge Deck"), Is.Null);
            Assert.That(view.Movement.Plan.ChooseDestinationElevation(Hex.FromOffset(13, 8), 1), Is.True);
            view.Movement.Press(Hex.FromOffset(13, 8), Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.OnBridgeDeck, Is.True);
            Assert.That(atlas.transform.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Hex 13,8").transform.localPosition.y, Is.EqualTo(-BattlefieldView.ElevationStep));

            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban overpass scenario");
            Click("Urban overpass scenario");
            yield return null;
            Assert.That(GameObject.Find("Urban overpass (8, 6)").transform.position.y, Is.EqualTo(2 * BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Building skybridge (10, 9)").transform.position.y, Is.EqualTo(4 * BattlefieldView.ElevationStep));
        }

        [UnityTest]
        public IEnumerator ElevationActionAndPhysicalKeyCycleTheLockedDestinationWithoutConfirming()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban overpass scenario");
            Click("Urban overpass scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(piece =>
                !piece.IsMovementGhost && piece.State.Position.Equals(Hex.FromOffset(6, 7)));
            view.SelectUnit(atlas, 1);
            Assert.That(GameObject.Find("Bridge Below"), Is.Null);
            Assert.That(GameObject.Find("Destination elevation"), Is.Null);
            var action = GameObject.Find("Action Elevation").GetComponent<Button>();
            Assert.That(action.transform.Find("Hotkey").GetComponent<HudText>().text, Is.EqualTo("'"));
            action.onClick.Invoke();
            action.onClick.Invoke();

            var hex = Hex.FromOffset(7, 6);
            Assert.That(view.Movement.Press(hex, Vector2.zero, 1, false), Is.False);
            Assert.That(view.Movement.Plan.LockedBridge[^1].Altitude, Is.EqualTo(2));
            var ink = new MaterialPropertyBlock();
            var deck = GameObject.Find("Urban overpass (7, 6)").GetComponent<MeshRenderer>();
            deck.GetPropertyBlock(ink);
            Assert.That(ink.GetFloat("_DeckReach"), Is.EqualTo(1));
            Assert.That(action.transform.parent.name, Is.EqualTo("Battle actions"));
            var before = view.Movement.Plan.LockedBridge[^1].Altitude;
            var expected = before.HasValue ? (int?)null : 2;
            Vector2 buttonCenter = action.transform.TransformPoint(((RectTransform)action.transform).rect.center);
            Assert.That(view.Hud.Contains(buttonCenter), Is.True);
            Assert.That(view.PressBoard(buttonCenter, 1, 1.1f), Is.False);
            action.onClick.Invoke();
            Assert.That(view.Movement.Plan.LockedBridge[^1].Altitude, Is.EqualTo(expected));

            // Use a test input runtime so Editor focus cannot reroute or disable the synthetic keyboard.
            var runtime = new SceneInputScope();
            var input = runtime.Input;
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                input.Press(keyboard.backquoteKey);
                yield return null;
                Assert.That(view.Movement.Plan.LockedBridge[^1].Altitude, Is.EqualTo(before));

                InputSystem.Update();
                yield return null;
                Assert.That(view.Movement.Plan.LockedBridge[^1].Altitude, Is.EqualTo(before),
                    "Holding the physical key must not cycle again.");
                input.Release(keyboard.backquoteKey);
            }
            finally { runtime.Dispose(); }

            Assert.That(atlas.State.Position, Is.EqualTo(Hex.FromOffset(6, 7)));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.Position, Is.EqualTo(hex));
            Assert.That(atlas.State.BridgeDeckLevel, Is.EqualTo(before));
        }

        [UnityTest]
        public IEnumerator UrbanShowcaseCanMoveOntoUpperDeckAboveTheOverpass()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban bridge showcase");
            Click("Urban bridge showcase");
            yield return null;
            Assert.That(GameObject.Find("Urban overpass (8, 6)").transform.position.y, Is.EqualTo(2 * BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Upper crossing (8, 6)").transform.position.y, Is.EqualTo(4 * BattlefieldView.ElevationStep));
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(piece => piece.State.Position.Equals(Hex.FromOffset(8, 8)));
            view.SelectUnit(atlas, 1);
            var hex = Hex.FromOffset(8, 6);
            Assert.That(view.Movement.Plan.ChooseDestinationElevation(hex, 4), Is.True);
            view.Movement.Press(hex, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.BridgeDeckLevel, Is.EqualTo(4));
            Assert.That(atlas.transform.position.y, Is.EqualTo(4 * BattlefieldView.ElevationStep));
        }

        private static MeshRenderer Surface(int row) => GameObject.Find($"Water surface (12, {row})").GetComponent<MeshRenderer>();
        private static Color32 CenterColor(MeshRenderer mesh) => mesh.sharedMaterial.GetColor("_WaterColor");
        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
