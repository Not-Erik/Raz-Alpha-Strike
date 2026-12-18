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
        public IEnumerator StaticShowcaseKeepsPhysicalDepthAndFixedGrassDensity()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            if (!view.StaticTerrainInstalled) Assert.Ignore("Local static terrain pack is not registered.");
            OpenScenario("Static terrain showcase");
            yield return null;
            var map = CurrentMap(view);
            var meadow = Object.FindAnyObjectByType<StaticMeadowView>();
            int eligible = 0;
            for (int row = 0; row < map.Height; row++)
                for (int column = 0; column < map.Width; column++)
                    if (StaticMeadowView.Eligible(map, Hex.FromOffset(column, row), true)) eligible++;
            Assert.That(map.Width * map.Height, Is.EqualTo(816));
            Assert.That(meadow.Instances, Is.EqualTo(96 * eligible));
            Assert.That(meadow.Batches, Is.GreaterThan(0).And.LessThan(eligible));
            var shallow = map[Hex.FromOffset(20, 8)];
            var deep = map[Hex.FromOffset(24, 8)];
            Assert.That(deep.WaterSurface, Is.EqualTo(shallow.WaterSurface));
            Assert.That(deep.WaterDepth, Is.GreaterThan(shallow.WaterDepth));
            Assert.That(map[Hex.FromOffset(43, 8)].TerrainId, Is.EqualTo("clear"));

            OpenScenario("Street showcase");
            yield return null;
            var streets = CurrentMap(view);
            var roads = (System.Collections.IDictionary)typeof(BattlefieldView).GetField("streetLayout", PrivateInstance).GetValue(view);
            eligible = 0;
            for (int row = 0; row < streets.Height; row++)
                for (int column = 0; column < streets.Width; column++)
                {
                    var hex = Hex.FromOffset(column, row);
                    if (!roads.Contains(hex) && StaticMeadowView.Eligible(streets, hex, false)) eligible++;
                }
            Assert.That(roads.Count, Is.GreaterThan(0));
            Assert.That(Object.FindAnyObjectByType<StaticMeadowView>().Instances, Is.EqualTo(96 * eligible));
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
            foreach (string button in new[] { "Menu", "Scenarios", name })
                GameObject.Find(button).GetComponent<Button>().onClick.Invoke();
        }
    }
}
