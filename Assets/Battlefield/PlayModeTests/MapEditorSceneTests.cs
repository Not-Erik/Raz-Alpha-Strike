using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MapEditorSceneTests
    {
        [Test]
        public void NamedMapSaveLoadDuplicateAndOverwriteAreVersionedAndSafe()
        {
            var path = Path.Combine(Application.temporaryCachePath, "MapTest-" + Guid.NewGuid().ToString("N"));
            var library = new MapLibrary(path, new[] { "clear", "water", "woods" });
            try
            {
                var history = new MapEditHistory(MapDocument.Blank(MapSize.Standard));
                var hex = Hex.FromOffset(4, 6);
                history.Line(hex, hex, 0, MapBrush.Terrain, "water", 12);
                Assert.That(history.Finish(out _), Is.True);
                library.Save(history.Document, "River run", null);
                var stored = library.Read("River run");
                Assert.That(stored.Document.version, Is.EqualTo(MapDocument.Version));
                Assert.That(stored.Document.cells[stored.Document.Index(hex)].Tile.WaterDepth, Is.EqualTo(12));
                Assert.Throws<IOException>(() => library.Save(history.Document, "River run", null));
                library.Save(stored.Document, "River copy", null);
                history.Undo();
                library.Save(history.Document, "River run", stored.Revision);
                Assert.That(library.Read("River run").Document.cells[stored.Document.Index(hex)].terrain, Is.EqualTo("clear"));
                Assert.That(library.Read("River copy").Document.cells[stored.Document.Index(hex)].terrain, Is.EqualTo("water"));
                Assert.Throws<IOException>(() => library.Save(stored.Document, "River run", stored.Revision));
                Assert.Throws<InvalidDataException>(() => library.Save(stored.Document, "../bad", null));
                File.WriteAllText(Path.Combine(path, "River copy.json"), "{\"version\":999,\"width\":16}");
                Assert.Throws<InvalidDataException>(() => library.Read("River copy"));
            }
            finally
            {
                if (Directory.Exists(path))
                {
                    foreach (var file in Directory.GetFiles(path)) File.Delete(file);
                    Directory.Delete(path);
                }
            }
        }

        [UnityTest]
        public IEnumerator EditorPaintingUndoRedoAndArmyBuilderRoundTripUseTheLiveScene()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Editors");
            Click("Map Editor");
            yield return null;
            var battlefield = Object.FindAnyObjectByType<BattlefieldView>();
            Assert.That(GameObject.Find("Map Editor HUD"), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<UnitPiece>(), Is.Empty);
            var at = Hex.FromOffset(10, 7);
            var sidebar = (MapEditorView)typeof(BattlefieldView).GetField("mapEditor",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(battlefield);
            sidebar.SelectAsset("water");
            battlefield.PressEditorHex(at, 1);
            battlefield.FinishEditorStroke();
            yield return null;
            Assert.That(GameObject.Find("Water surface (10, 7)"), Is.Not.Null);
            Click("Map editor Undo");
            yield return null;
            Assert.That(GameObject.Find("Water surface (10, 7)"), Is.Null);
            Click("Map editor Redo");
            yield return null;
            Assert.That(GameObject.Find("Water surface (10, 7)"), Is.Not.Null);
            Click("Map editor Menu");
            Click("Map editor Playtest");
            Assert.That(GameObject.Find("Army Builder view"), Is.Not.Null);
            Click("Close Army Builder");
            Assert.That(GameObject.Find("Map Editor HUD"), Is.Not.Null);
            Click("Map editor Menu");
            Click("Map editor Return");
            Assert.That(GameObject.Find("Unsaved map"), Is.Not.Null);
            Click("Map editor Cancel");
            Assert.That(GameObject.Find("Map Editor HUD"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator ArmyBattleDeploysOntoTheEditedMapAtItsOwnSize()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var edit = new MapEditHistory(MapDocument.Blank(MapSize.Standard));
            var hex = Hex.FromOffset(10, 7);
            edit.Line(hex, hex, 0, MapBrush.Terrain, "water", 6);
            Assert.That(edit.Finish(out _), Is.True);
            var profile = new UnitProfile("MAP", UnitKind.BattleMech, true, 18, 4, 2, 1, "2", "2", "1", 0, 4, 2);
            var unit = new UnitDefinition("MAP", "Playtest Mech", 12, profile);
            var force = new ArmyBattleForce(new[] { unit }, new BattlePilot[1], 0, Array.Empty<int>(), Array.Empty<CommandAbility>(),
                0, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[1]);
            var setup = new ArmyBattleSetup(force, force, null, MapSize.Small) { Edited = edit.Document.Copy() };
            Assert.That(view.StartArmyBattle(setup), Is.True);
            yield return null;
            Assert.That(GameObject.Find("Hex 31,16"), Is.Not.Null);
            Assert.That(GameObject.Find("Water surface (10, 7)"), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<UnitPiece>(), Has.Length.EqualTo(2));
        }

        private static void Click(string label)
        {
            var item = GameObject.Find(label);
            Assert.That(item, Is.Not.Null, label);
            item.GetComponent<Button>().onClick.Invoke();
        }
    }
}
