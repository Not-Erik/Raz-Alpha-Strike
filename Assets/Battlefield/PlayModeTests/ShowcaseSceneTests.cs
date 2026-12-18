using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ShowcaseSceneTests
    {
        [UnityTest]
        public IEnumerator MenuOpensEachShowcaseAndPreservesPreviousFixtures()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Assert.That(GameObject.Find("Street showcase"), Is.Null);
            Click("Scenarios");
            Click("Close drawer");
            Assert.That(GameObject.Find("Scenarios"), Is.Not.Null);
            Click("Scenarios");
            Canvas.ForceUpdateCanvases();
            AssertDistinctRows("Street showcase", "Water bridge showcase", "Urban bridge showcase");
            AssertDistinctRows("Street tiles scenario", "River crossing scenario", "Urban overpass scenario", "Urban combat scenario");
            Click("Street showcase");
            yield return null;
            var streets = Object.FindObjectsByType<MeshRenderer>().Where(r => r.name.StartsWith("Street (")).ToArray();
            Assert.That(streets.Length, Is.EqualTo(55));
            Assert.That(streets.Select(r => r.transform.localRotation).Distinct().Count(), Is.EqualTo(6));
            Assert.That(streets.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(), Is.EqualTo(13));
            AssertImportedStreet(GameObject.Find("Street (3, 4)"));
            Assert.That(GameObject.Find("Water surface (3, 12)"), Is.Not.Null);
            AssertPlayable();

            Click("Menu");
            Click("Scenarios");
            Click("Water bridge showcase");
            yield return null;
            var branch = GameObject.Find("Branching water deck (14, 8)");
            AssertImportedStreet(branch);
            AssertRamp("Street (11, 5)", "Branching water deck (12, 6)");
            AssertRamp("Street (17, 10)", "Deep water crossing (16, 11)");
            Assert.That(GameObject.Find("Deep water crossing (15, 11)").transform.position.y,
                Is.EqualTo(BattlefieldView.ElevationStep * 2));
            Assert.That(GameObject.Find("Hex 12,6").transform.position.y, Is.EqualTo(-BattlefieldView.ElevationStep));
            Assert.That(GameObject.Find("Hex 16,6").transform.position.y, Is.EqualTo(-16 * BattlefieldView.ElevationStep));
            AssertPlayable();
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(u => u.State.Position.Equals(Hex.FromOffset(11, 5)));
            view.SelectUnit(atlas, 1);
            Assert.That(view.Movement.Plan.SetBridgePreference(BridgeRoutePreference.Deck), Is.True);
            var crossing = Hex.FromOffset(12, 6);
            Assert.That(view.Movement.Plan.IsReachable(crossing), Is.True);
            view.Animation.Speed = PlaybackSpeed.Instant;
            view.Movement.Press(crossing, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.OnBridgeDeck, Is.True);

            Click("Menu");
            Click("Scenarios");
            Click("Urban bridge showcase");
            yield return null;
            AssertImportedStreet(GameObject.Find("North elevated road (18, 5)"));
            AssertImportedStreet(GameObject.Find("Urban overpass (8, 6)"));
            AssertImportedStreet(GameObject.Find("Building skybridge (10, 9)"));
            AssertRamp("Street (6, 7)", "Urban overpass (7, 6)");
            Assert.That(GameObject.Find("Foundry (9, 9)"), Is.Not.Null);
            AssertPlayable();
        }

        private static void AssertDistinctRows(params string[] names)
        {
            var rows = names.Select(name => (RectTransform)GameObject.Find(name).transform).ToArray();
            for (int i = 1; i < rows.Length; i++)
                Assert.That(rows[i - 1].anchoredPosition.y - rows[i].anchoredPosition.y, Is.GreaterThanOrEqualTo(rows[i - 1].rect.height));
        }

        private static void AssertImportedStreet(GameObject item)
        {
            Assert.That(item, Is.Not.Null);
            var library = Resources.Load<StreetTileLibrary>("Streets/StreetTileLibrary");
            if (library != null)
            {
                var mesh = item.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(library.Tiles.Any(tile => tile.Surface == mesh || tile.Deck == mesh), Is.True);
            }
            Assert.That(item.GetComponent<MeshRenderer>().sharedMaterial.shader.name, Is.EqualTo("AlphaStrike/StreetSurface"));
        }

        private static void AssertRamp(string approachName, string deckName)
        {
            var approach = GameObject.Find(approachName).GetComponent<MeshFilter>();
            var deck = GameObject.Find(deckName).GetComponent<MeshFilter>();
            Assert.That(approach.sharedMesh.name, Does.StartWith("Straight bridge ramp"));
            Assert.That(deck.sharedMesh.name, Does.StartWith("Straight bridge ramp"));
            Assert.That(Vector3.Dot(approach.transform.forward, deck.transform.forward), Is.EqualTo(-1).Within(0.0001f));
            var edgeA = Edge(approach);
            var edgeB = Edge(deck);
            Assert.That(edgeA.Length, Is.GreaterThan(0));
            foreach (var a in edgeA)
                Assert.That(edgeB.Any(b => Vector3.Distance(a, b) < 0.0001f), Is.True);

            static Vector3[] Edge(MeshFilter filter)
            {
                var vertices = filter.sharedMesh.vertices.Where(v => Mathf.Approximately(v.z, StreetTiles.Apothem)).ToArray();
                float top = vertices.Max(v => v.y);
                return vertices.Where(v => Mathf.Approximately(v.y, top)).Select(filter.transform.TransformPoint).ToArray();
            }
        }

        private static void AssertPlayable()
        {
            var units = Object.FindObjectsByType<UnitPiece>();
            Assert.That(units.Any(u => u.State.Team == Team.Allied), Is.True);
            Assert.That(units.Any(u => u.State.Team == Team.Enemy), Is.True);
            Assert.That(Object.FindAnyObjectByType<BattlefieldView>().Movement.Plan, Is.Not.Null);
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
