using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class StreetSceneTests
    {
        [Test]
        public void EveryPortMaskResolvesToSixtyDegreeRotations()
        {
            for (int mask = 1; mask < 64; mask++)
            {
                var (variant, rotation) = StreetTiles.Resolve(mask);
                Assert.That(StreetTiles.Rotate(StreetTiles.Variants[variant], rotation), Is.EqualTo(mask));
            }
            Assert.That(StreetTiles.Variants.Count, Is.EqualTo(13));
        }

        [Test]
        public void ImportedAndNativeTilePortsMatchTheSameEdgeContract()
        {
            var library = Resources.Load<StreetTileLibrary>("Streets/StreetTileLibrary");
            if (library != null) Assert.That(library.Tiles.Count, Is.EqualTo(13));
            for (int i = 0; i < StreetTiles.Variants.Count; i++)
            {
                int mask = StreetTiles.Variants[i];
                var builder = new StreetMeshBuilder();
                StreetTiles.Fallback(mask, builder);
                var native = builder.Build(mask, "Test connector");
                try
                {
                    Validate(native, mask);
                    if (library != null) Validate(library.Tiles[i], mask);
                }
                finally
                {
                    Object.DestroyImmediate(native.Surface);
                    Object.DestroyImmediate(native.Deck);
                }
            }
        }

        [UnityTest]
        public IEnumerator FixturesKeepTerrainUnderStreetAndLeaveBridgeCornersOpen()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Street tiles scenario");
            Click("Street tiles scenario");
            yield return null;
            Assert.That(Object.FindObjectsByType<MeshRenderer>().Count(renderer => renderer.name.StartsWith("Street (")), Is.EqualTo(55));
            var water = GameObject.Find("Water surface (3, 12)");
            var street = GameObject.Find("Street (3, 12)");
            Assert.That(street.transform.position.y, Is.EqualTo(water.transform.position.y));
            Assert.That(street.GetComponent<MeshCollider>(), Is.Null);
            var paint = street.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(paint.shader.isSupported, Is.True);
            Assert.That(paint.GetFloat("_Street"), Is.EqualTo(1));
            Assert.That((Color32)water.GetComponent<MeshRenderer>().sharedMaterial.GetColor("_WaterColor"),
                Is.EqualTo(new Color32(0x16, 0x2f, 0x80, 255)));

            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("River crossing scenario");
            Click("River crossing scenario");
            yield return null;
            var deck = GameObject.Find("River crossing (12, 8)");
            Assert.That(deck.transform.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep));
            Assert.That(deck.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_Street"), Is.Zero);
            Assert.That(deck.GetComponent<MeshCollider>().sharedMesh.bounds.max.y, Is.Zero);
            Assert.That(deck.GetComponent<MeshCollider>().sharedMesh, Is.SameAs(deck.GetComponent<MeshFilter>().sharedMesh));
            Assert.That(deck.transform.Find("Street grade face"), Is.Null);
            Assert.That(GameObject.Find("Water surface (12, 8)").transform.localPosition.y, Is.Zero);
        }

        private static void Validate(StreetTileLibrary.TileMesh tile, int mask)
        {
            Assert.That(tile.Ports, Is.EqualTo(mask));
            Assert.That(tile.Surface.bounds.max.y, Is.Zero);
            Assert.That(tile.Surface.bounds.min.y, Is.Zero);
            Assert.That(tile.Deck.bounds.max.y, Is.Zero);
            Assert.That(tile.Deck.bounds.min.y, Is.EqualTo(-StreetTiles.DeckThickness).Within(0.0001f));
            Assert.That(tile.Deck.GetIndexCount(0) / 3, Is.LessThan(2000));
            if (mask == 1) Assert.That(tile.Surface.bounds.min.z, Is.GreaterThan(-0.55f), "Dead-end scenery must be removed.");
            var points = tile.Surface.vertices;
            for (int side = 0; side < 6; side++)
            {
                var normal = StreetTiles.Direction(side);
                var tangent = new Vector3(normal.z, 0, -normal.x);
                var edge = points.Where(p => StreetTiles.OnEdge(p, p, side)).ToArray();
                if ((mask & (1 << side)) == 0) Assert.That(edge, Is.Empty, $"Closed port {side} in mask {mask}");
                else
                {
                    Assert.That(edge.Min(p => Vector3.Dot(tangent, p)), Is.EqualTo(-StreetTiles.CurbHalfWidth).Within(0.0002f));
                    Assert.That(edge.Max(p => Vector3.Dot(tangent, p)), Is.EqualTo(StreetTiles.CurbHalfWidth).Within(0.0002f));
                }
                Assert.That(points.Max(p => Vector3.Dot(normal, p)), Is.LessThanOrEqualTo(StreetTiles.Apothem + 0.0002f));
            }
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
