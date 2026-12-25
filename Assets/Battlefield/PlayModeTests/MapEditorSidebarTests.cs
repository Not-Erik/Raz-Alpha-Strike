using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class MapEditorSidebarTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator VegetationBrushUsesTerrainIdsAndPersistsRoundedWoodsThroughUndoAndReload()
        {
            var catalog = Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (catalog?.Find("nature__rounded_woods_heavy") == null) Assert.Ignore("Local vegetation pack is not registered.");
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var (view, sidebar) = Open();
            Invoke(view, "OpenDocument", MapDocument.Blank(MapSize.Small), true);
            string[] terrainIds = { "light-woods", "heavy-woods", "ultra-woods", "light-jungle", "heavy-jungle", "ultra-jungle" };
            for (int i = 0; i < terrainIds.Length; i++)
            {
                Paint(terrainIds[i], Hex.FromOffset(i + 3, 5));
                yield return null;
            }
            var root = GameObject.Find("Terrain vegetation").transform;
            Assert.That(root.childCount, Is.EqualTo(terrainIds.Length));
            foreach (string terrain in terrainIds)
                Assert.That(root.Find(RazgrizTerrainCatalog.VegetationId(terrain)), Is.Not.Null, terrain);

            var heavy = Hex.FromOffset(4, 5);
            Paint(MapEditorAssets.RoundedId("heavy-woods"), heavy);
            yield return null;
            Assert.That(Document(view).cells[Document(view).Index(heavy)].terrain, Is.EqualTo("heavy-woods"));
            Assert.That(Document(view).cells[Document(view).Index(heavy)].roundedWoods, Is.True);
            Assert.That(GameObject.Find("nature__rounded_woods_heavy"), Is.Not.Null);
            Click("Map editor Undo");
            yield return null;
            Assert.That(GameObject.Find("nature__dense_star_forest_l2"), Is.Not.Null);
            Click("Map editor Redo");
            yield return null;
            var saved = JsonUtility.FromJson<MapDocument>(JsonUtility.ToJson(Document(view)));
            Assert.That(saved.Create(null, null, out _)[heavy].TerrainId, Is.EqualTo("heavy-woods"));
            Invoke(view, "OpenDocument", saved, true);
            yield return null;
            Assert.That(GameObject.Find("nature__rounded_woods_heavy"), Is.Not.Null);
            Assert.That(GameObject.Find("Terrain vegetation").transform.childCount, Is.EqualTo(terrainIds.Length));

            void Paint(string asset, Hex hex)
            {
                sidebar.SelectAsset(asset);
                view.PressEditorHex(hex, 1);
                view.FinishEditorStroke();
            }
        }

        [UnityTest]
        public IEnumerator TabSelectionsAndSectionBoundsStayIndependentOfTools()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var (view, sidebar) = Open();
            var names = new[] { "Map Editor header", "Map Editor tools", "Map Editor context", "Map Editor tabs",
                "Asset families panel", "Asset variants panel", "Current selection panel" };
            var sizes = names.Select(name => GameObject.Find(name).GetComponent<RectTransform>().rect).ToArray();
            Click("Map editor Fill");
            sidebar.SelectAsset("water");
            Click("Map tab Objects");
            sidebar.SelectAsset("building-Light");
            Click("Map tab System");
            Click("Map tab Terrain");
            Assert.That(sidebar.Current.Id, Is.EqualTo("water"));
            Click("Map tab Objects");
            Assert.That(sidebar.Current.Id, Is.EqualTo("building-Light"));
            Assert.That(Tool(view), Is.EqualTo(MapEditorCommand.Fill));
            foreach (var (name, index) in names.Select((name, i) => (name, i)))
                Assert.That(GameObject.Find(name).GetComponent<RectTransform>().rect, Is.EqualTo(sizes[index]), name);
            Click("Map editor Validate");
            Assert.That(GameObject.Find("Map editor Validate").GetComponent<HudHint>().Explanation, Is.Not.Empty);

            sidebar.SelectAsset("water");
            Click("Map editor Draw");
            view.PressEditorHex(Hex.FromOffset(10, 7), 1);
            view.FinishEditorStroke();
            Assert.That(GameObject.Find("Map editor Validate").GetComponent<HudHint>().Explanation, Does.StartWith("Unvalidated"));
        }

        [UnityTest]
        public IEnumerator ShortcutsWorkAndTextFocusConsumesTheKeys()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var (view, _) = Open();
            var runtime = new SceneInputScope();
            var input = runtime.Input;
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                foreach (var (key, command) in new[] { (keyboard.eKey, MapEditorCommand.Erase), (keyboard.fKey, MapEditorCommand.Fill),
                    (keyboard.iKey, MapEditorCommand.Sample), (keyboard.hKey, MapEditorCommand.Elevation),
                    (keyboard.rKey, MapEditorCommand.Rotate), (keyboard.vKey, MapEditorCommand.Select), (keyboard.bKey, MapEditorCommand.Draw) })
                {
                    input.Press(key);
                    yield return null;
                    Assert.That(Tool(view), Is.EqualTo(command));
                    input.Release(key);
                    yield return null;
                }

                var name = GameObject.Find("Map name").GetComponent<TMP_InputField>();
                EventSystem.current.SetSelectedGameObject(name.gameObject);
                name.ActivateInputField();
                yield return null;
                Assert.That(name.isFocused, Is.True);
                input.Press(keyboard.eKey);
                yield return null;
                Assert.That(Tool(view), Is.EqualTo(MapEditorCommand.Draw));
                input.Release(keyboard.eKey);
                name.DeactivateInputField();
                EventSystem.current.SetSelectedGameObject(null);
                yield return null;

                var sidebar = (MapEditorView)typeof(BattlefieldView).GetField("mapEditor", Private).GetValue(view);
                sidebar.SelectAsset("water");
                var cell = Hex.FromOffset(10, 7);
                string before = Document(view).cells[Document(view).Index(cell)].terrain;
                view.PressEditorHex(cell, 1);
                view.FinishEditorStroke();
                yield return null;
                input.Press(keyboard.leftCtrlKey);
                input.Press(keyboard.zKey);
                yield return null;
                Assert.That(Document(view).cells[Document(view).Index(cell)].terrain, Is.EqualTo(before));
                input.Release(keyboard.zKey);
                yield return null;
                input.Press(keyboard.yKey);
                yield return null;
                Assert.That(Document(view).cells[Document(view).Index(cell)].terrain, Is.EqualTo("water"));
                input.Release(keyboard.yKey);
                input.Release(keyboard.leftCtrlKey);
            }
            finally { runtime.Dispose(); }
        }

        [UnityTest]
        public IEnumerator HoverMatchesBrushAndModularPlacementThenMovesBothHexes()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var (view, sidebar) = Open();
            Invoke(view, "OpenDocument", MapDocument.Blank(MapSize.Small), true);
            var origin = Hex.FromOffset(6, 6);
            Click("Next parameter 0");
            Hover(view, origin);
            Assert.That(Covered(view), Is.EqualTo(7));
            sidebar.SelectAsset("water");
            Click("Map editor Draw");
            view.PressEditorHex(origin, 1);
            view.FinishEditorStroke();
            Click("Map editor Fill");
            sidebar.SelectAsset("woods");
            Hover(view, origin);
            Assert.That(Covered(view), Is.EqualTo(7));
            Invoke(view, "OpenDocument", MapDocument.Blank(MapSize.Small), true);

            var catalog = Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            bool modules = catalog?.Find("residential_apartments__apartment_2_hex_ground_level")?.prefab != null;
            sidebar.SelectAsset(modules ? "residential_apartments__apartment_2_hex_ground_level" : "building-Light");
            Click("Map editor Draw");
            Hover(view, origin);
            Assert.That(GameObject.Find("Map placement ghost"), Is.Not.Null);
            Assert.That(Covered(view), Is.EqualTo(modules ? 2 : 1));
            view.PressEditorHex(origin, 1);
            if (modules)
            {
                sidebar.SelectAsset("urban_and_logistics_commercial_and_extensions__apartment_2_hex_matching_extension_l1");
                Hover(view, origin);
                Assert.That(Covered(view), Is.EqualTo(2));
                view.PressEditorHex(origin, 1);
                Assert.That(Document(view).features.Single().upper, Is.Not.Null);
            }
            var original = Document(view).features.Single().cells.ToArray();
            Click("Map editor Move");
            view.PressEditorHex(origin, 1);
            var next = Hex.FromOffset(10, 10);
            Hover(view, next);
            view.PressEditorHex(next, 1);
            var moved = Document(view).features.Single().cells;
            Assert.That(moved.Length, Is.EqualTo(original.Length));
            Assert.That(moved[0], Is.EqualTo(Document(view).Index(next)));
            Assert.That(moved, Is.Not.EqualTo(original));
            Click("Map editor Undo");
            Assert.That(Document(view).features.Single().cells, Is.EqualTo(original));
        }

        private static void Hover(BattlefieldView view, Hex at) => Invoke(view, "UpdateEditorPreview", at);
        private static int Covered(BattlefieldView view) =>
            ((System.Collections.Generic.HashSet<Hex>)typeof(BattlefieldView).GetField("previewCells", Private).GetValue(view)).Count;
        private static MapDocument Document(BattlefieldView view) =>
            ((MapEditHistory)typeof(BattlefieldView).GetField("editorHistory", Private).GetValue(view)).Document;
        private static MapEditorCommand Tool(BattlefieldView view) =>
            (MapEditorCommand)typeof(BattlefieldView).GetField("editorTool", Private).GetValue(view);
        private static object Invoke(BattlefieldView view, string name, params object[] arguments) =>
            typeof(BattlefieldView).GetMethod(name, Private).Invoke(view, arguments);

        private static (BattlefieldView View, MapEditorView Sidebar) Open()
        {
            MainMenuTestNavigation.Open(); Click("Editors"); Click("Map Editor");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var sidebar = (MapEditorView)typeof(BattlefieldView).GetField("mapEditor", Private).GetValue(view);
            return (view, sidebar);
        }

        private static void Click(string name)
        {
            var item = GameObject.Find(name);
            Assert.That(item, Is.Not.Null, name);
            item.GetComponent<Button>().onClick.Invoke();
        }
    }
}
