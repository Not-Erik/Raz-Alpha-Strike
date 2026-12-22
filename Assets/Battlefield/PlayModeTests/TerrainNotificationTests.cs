using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class TerrainNotificationTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        [UnityTest]
        public IEnumerator VegetationFollowsAuthoritativeTerrainAndKeepsPickingOnTheHex()
        {
            var catalog = Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (catalog?.Find("nature__star_woods_light") == null) Assert.Ignore("Local vegetation pack is not registered.");
            yield return SceneManager.LoadSceneAsync("Battlefield");
            OpenScenario("Terrain, retreat and command");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var map = CurrentMap(view);
            var terrain = GameObject.Find("Terrain vegetation").transform;
            Assert.That(terrain.childCount, Is.EqualTo(7));
            foreach (string type in new[] { "light-woods", "heavy-woods", "ultra-woods", "light-jungle", "heavy-jungle", "ultra-jungle" })
                Assert.That(terrain.Find(RazgrizTerrainCatalog.VegetationId(type)), Is.Not.Null, type);
            Assert.That(terrain.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(terrain.GetComponentsInChildren<Rigidbody>(true), Is.Empty);

            var hex = Hex.FromOffset(0, 0);
            ChangeTerrain(map, hex, new Tile("heavy-jungle", 2));
            var item = terrain.GetChild(terrain.childCount - 1);
            Assert.That(item.name, Is.EqualTo(RazgrizTerrainCatalog.VegetationId("heavy-jungle")));
            Assert.That(item.position.y, Is.EqualTo(2 * BattlefieldView.ElevationStep).Within(.001f));
            Assert.That(item.localScale, Is.EqualTo(Vector3.one * catalog.HorizontalScale));
            var lods = item.GetComponent<LODGroup>().GetLODs();
            Assert.That(lods.Select(lod => lod.screenRelativeTransitionHeight), Is.EqualTo(new[] { .22f, .08f, 0f }));
            var bounds = lods[0].renderers[0].bounds;
            foreach (var renderer in lods[0].renderers) bounds.Encapsulate(renderer.bounds);
            Assert.That(bounds.min.y, Is.EqualTo(item.position.y).Within(.01f));
            Assert.That(bounds.size.y, Is.EqualTo(4 * catalog.levelHeightUnits * catalog.HorizontalScale).Within(.01f));
            Assert.That(Physics.Raycast(item.position + Vector3.up * 10, Vector3.down, out var hit, 20, 1), Is.True);
            Assert.That(hit.transform, Is.EqualTo(Cell(hex)));

            ChangeTerrain(map, hex, new Tile("heavy-jungle", 1));
            Assert.That(item.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep).Within(.001f));
            ChangeTerrain(map, hex, new Tile("clear", 1));
            Assert.That(item.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(item == null, Is.True);
            Assert.That(terrain.childCount, Is.EqualTo(7));
        }

        [UnityTest]
        public IEnumerator ParallaxShowcaseRetainsDepthAndUsesSeparateRisersWithoutGrass()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            if (!view.StaticTerrainInstalled) Assert.Ignore("Local parallax terrain pack is not registered.");
            OpenScenario("Static terrain showcase");
            yield return null;
            var map = CurrentMap(view);
            Assert.That(map.Width * map.Height, Is.EqualTo(816));
            Assert.That(Object.FindAnyObjectByType<StaticMeadowView>(), Is.Null);
            var shallow = map[Hex.FromOffset(20, 8)];
            var deep = map[Hex.FromOffset(24, 8)];
            Assert.That(deep.WaterSurface, Is.EqualTo(shallow.WaterSurface));
            Assert.That(deep.WaterDepth, Is.GreaterThan(shallow.WaterDepth));
            Assert.That(map[Hex.FromOffset(43, 8)].TerrainId, Is.EqualTo("clear"));
            var desert = Cell(Hex.FromOffset(43, 8));
            Assert.That(desert.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(2));
            Assert.That(desert.GetComponent<MeshRenderer>().sharedMaterials.Select(material => material.name),
                Is.EqualTo(new[] { "Terrain Sand", "Terrain SandWall" }));
            var water = GameObject.Find("Water surface (20, 8)").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(water.GetTexture("_NormalMap").name, Is.EqualTo("WaterShallow_Normal"));

            ChangeTerrain(map, Hex.FromOffset(19, 8), new Tile("water", -1, rapidsFlow: HexDirection.North));
            var rapids = GameObject.Find("Water surface (19, 8)").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(rapids.GetTexture("_NormalMap").name, Is.EqualTo("Rapids_Normal"));
            Assert.That(rapids.GetColor("_WaterColor"), Is.EqualTo(water.GetColor("_WaterColor")));

            var library = Resources.Load<ParallaxTerrainLibrary>(ParallaxTerrainLibrary.ResourceKey);
            Assert.That(library.materials.Length, Is.EqualTo(39));
            var catalog = (IDictionary)typeof(BattlefieldView).GetField("terrains", PrivateInstance).GetValue(view);
            foreach (string terrain in catalog.Keys)
                Assert.That(library.materials.Any(entry => entry.id == BattlefieldView.SurfaceId(terrain, 0)), Is.True, terrain);
            foreach (int depth in new[] { 0, 1, 3, 6, 11, 16 })
                Assert.That(library.materials.Any(entry => entry.id == BattlefieldView.SurfaceId("water", depth)), Is.True);
        }

        [UnityTest]
        public IEnumerator CurrentMapRefreshesAndRetiredMapsReleaseTheView()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            Assert.That(typeof(BattlefieldView).GetMethod("OnTerrainChanged", PrivateInstance, null,
                new[] { typeof(Hex) }, null), Is.Null);
            var map = CurrentMap(view);
            var turn = CurrentTurn(view);
            var cell = Hex.FromOffset(0, 0);
            var initial = Cell(cell);
            var initialMaterial = initial.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(initial.GetComponent<MeshCollider>().sharedMesh, Is.Not.Null);
            AssertSubscriptions(view, map, turn, expected: 1);

            ChangeTerrain(map, cell, new Tile("crater", -1));
            Assert.That(initial.localPosition.y, Is.EqualTo(-BattlefieldView.ElevationStep));
            Assert.That(initial.GetComponent<MeshRenderer>().sharedMaterial, Is.Not.SameAs(initialMaterial));

            OpenScenario("River crossing scenario");
            yield return null;
            var riverMap = CurrentMap(view);
            var riverTurn = CurrentTurn(view);
            Assert.That(riverMap, Is.Not.SameAs(map));
            AssertSubscriptions(view, map, turn, expected: 0);
            AssertSubscriptions(view, riverMap, riverTurn, expected: 1);
            var current = Cell(cell);
            var before = current.localPosition;
            ChangeTerrain(map, cell, new Tile("crater", -2));
            Assert.That(current.localPosition, Is.EqualTo(before));

            ChangeTerrain(riverMap, cell, new Tile("water", -2, waterSurface: 0));
            var water = GameObject.Find("Water surface (0, 0)");
            Assert.That(water, Is.Not.Null);
            Assert.That(water.transform.localPosition.y, Is.Zero);
            Assert.That(water.GetComponent<MeshCollider>().sharedMesh, Is.Not.Null);
            Assert.That(current.localPosition.y, Is.EqualTo(-2 * BattlefieldView.ElevationStep));

            ChangeTerrain(riverMap, cell, new Tile("water", -3, waterSurface: 0));
            Assert.That(GameObject.Find("Water surface (0, 0)"), Is.SameAs(water));
            Assert.That(water.transform.localScale.y, Is.EqualTo(3 * BattlefieldView.ElevationStep));
            Assert.That(Object.FindObjectsByType<MeshRenderer>().Count(renderer => renderer.name == water.name), Is.EqualTo(1));
            var adjacent = Cell(Hex.FromOffset(1, 0));
            ChangeTerrain(riverMap, cell, new Tile("water", -24, waterSurface: 0));
            Assert.That(current.localPosition.y - current.localScale.y,
                Is.EqualTo(adjacent.localPosition.y - adjacent.localScale.y).Within(.001f));
            Assert.That(current.localScale.y, Is.GreaterThan(1f), "A deeper terrain update keeps continuous exterior walls.");
            Assert.That(water.transform.localPosition.y, Is.Zero);
            Assert.That(riverMap[cell].WaterDepth, Is.EqualTo(24));
            ChangeTerrain(riverMap, cell, new Tile("clear", 0));
            Assert.That(water.activeSelf, Is.False);

            Object.Destroy(view.gameObject);
            yield return null;
            Assert.That(view == null, Is.True);
            AssertSubscriptions(view, riverMap, riverTurn, expected: 0);
            Assert.DoesNotThrow(() => ChangeTerrain(riverMap, cell, new Tile("clear", 0)));
        }

        [UnityTest]
        public IEnumerator StructureNotificationsStillUpdateDestroyedViews()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            OpenScenario("River crossing scenario");
            yield return null;
            var river = CurrentMap(view);
            var bridge = river.Bridges.First();
            var bridgeHex = bridge.Footprint.First();
            var deck = GameObject.Find($"{bridge.Name} {bridgeHex.ToOffset()}");
            var water = GameObject.Find($"Water surface {bridgeHex.ToOffset()}");
            Assert.That(deck, Is.Not.Null);
            Assert.That(water, Is.Not.Null);
            var depth = river[bridgeHex].WaterDepth;
            typeof(BattleTurn).GetMethod("DamageBridge", PrivateInstance).Invoke(CurrentTurn(view),
                new object[] { bridge, bridge.Cf, "Bridge view regression", true });
            Assert.That(bridge.Collapsed, Is.True);
            Assert.That(deck.activeSelf, Is.False);
            Assert.That(water.activeSelf, Is.True);
            Assert.That(river[bridgeHex].WaterDepth, Is.EqualTo(depth));

            OpenScenario("Urban combat scenario");
            yield return null;
            var urban = CurrentMap(view);
            var building = urban.Buildings.First();
            var buildingHex = building.Footprint.First();
            var volume = GameObject.Find($"{building.Name} {buildingHex.ToOffset()}");
            var ground = Cell(buildingHex).GetComponent<MeshRenderer>();
            var material = ground.sharedMaterial;
            Assert.That(volume, Is.Not.Null);
            typeof(BattleTurn).GetMethod("DamageBuilding", PrivateInstance).Invoke(CurrentTurn(view),
                new object[] { building, building.Cf, "Building view regression", null, false, true });
            Assert.That(building.Collapsed, Is.True);
            Assert.That(volume.activeSelf, Is.False);
            Assert.That(urban[buildingHex].TerrainId, Is.EqualTo(building.Rubble));
            Assert.That(ground.sharedMaterial, Is.Not.SameAs(material));
        }

        private static BattlefieldMap CurrentMap(BattlefieldView view) =>
            (BattlefieldMap)typeof(BattlefieldView).GetField("map", PrivateInstance).GetValue(view);

        private static BattleTurn CurrentTurn(BattlefieldView view) =>
            ((BattlefieldUnits)typeof(BattlefieldView).GetField("units", PrivateInstance).GetValue(view)).Turn;

        private static Transform Cell(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return GameObject.Find($"Hex {column},{row}").transform;
        }

        private static void ChangeTerrain(BattlefieldMap map, Hex hex, Tile tile) =>
            typeof(BattlefieldMap).GetMethod("ChangeTerrain", PrivateInstance).Invoke(map, new object[] { hex, tile });

        private static void AssertSubscriptions(BattlefieldView view, BattlefieldMap map, BattleTurn turn, int expected)
        {
            Assert.That(SubscriberCount(view, map, "TerrainChanged"), Is.EqualTo(expected));
            Assert.That(SubscriberCount(view, turn, "BridgeChanged"), Is.EqualTo(expected));
            Assert.That(SubscriberCount(view, turn, "BuildingChanged"), Is.EqualTo(expected));
        }

        private static int SubscriberCount(BattlefieldView view, object publisher, string name)
        {
            var subscribers = (Delegate)publisher.GetType().GetField(name, PrivateInstance).GetValue(publisher);
            return subscribers?.GetInvocationList().Count(handler => ReferenceEquals(handler.Target, view)) ?? 0;
        }

        private static void OpenScenario(string name)
        {
            MainMenuTestNavigation.Open();
            GameObject.Find("Scenarios").GetComponent<Button>().onClick.Invoke();
            MainMenuTestNavigation.FilterScenario(name);
            GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        }
    }
}
