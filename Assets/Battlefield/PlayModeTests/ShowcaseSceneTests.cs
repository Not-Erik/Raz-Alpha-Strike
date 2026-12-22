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
            MainMenuTestNavigation.Open();
            Assert.That(GameObject.Find("Street showcase"), Is.Null);
            Click("Scenarios");
            Click("Close drawer");
            Assert.That(GameObject.Find("Scenarios"), Is.Not.Null);
            Click("Scenarios");
            Click("Terrain Showcases");
            Canvas.ForceUpdateCanvases();
            AssertDistinctRows("Street showcase", "Water bridge showcase", "Urban bridge showcase");
            AssertDistinctRows("Street tiles scenario", "River crossing scenario", "Urban overpass scenario");
            Assert.That(GameObject.Find("Urban combat scenario"), Is.Null);
            Click("Street showcase");
            yield return null;
            var streets = Object.FindObjectsByType<MeshRenderer>().Where(r => r.name.StartsWith("Street (")).ToArray();
            Assert.That(streets.Length, Is.EqualTo(55));
            Assert.That(streets.Select(r => r.transform.localRotation).Distinct().Count(), Is.EqualTo(6));
            Assert.That(streets.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(), Is.EqualTo(13));
            AssertImportedStreet(GameObject.Find("Street (3, 4)"));
            Assert.That(GameObject.Find("Water surface (3, 12)"), Is.Not.Null);
            AssertPlayable();

            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Water bridge showcase");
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
            var atlas = Object.FindObjectsByType<UnitPiece>().Single(u => !u.IsMovementGhost && u.State.Position.Equals(Hex.FromOffset(11, 5)));
            Assert.That(atlas.transform.position.y, Is.EqualTo(BattlefieldView.ElevationStep));
            Assert.That(atlas.State.BridgeDeckLevel, Is.Null);
            view.SelectUnit(atlas, 1);
            var crossing = Hex.FromOffset(12, 6);
            Assert.That(view.Movement.Plan.ChooseDestinationElevation(crossing, 1), Is.True);
            Assert.That(view.Movement.Plan.IsReachable(crossing), Is.True);
            view.Animation.Speed = PlaybackSpeed.Instant;
            view.Movement.Press(crossing, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(atlas.State.OnBridgeDeck, Is.True);
            Assert.That(atlas.transform.position.y, Is.EqualTo(BattlefieldView.ElevationStep));

            if (view.Movement.Plan?.Unit.Team == Team.Enemy) Assert.That(view.CombatShortcut(true), Is.True);
            var mover = Object.FindObjectsByType<UnitPiece>().Single(u => !u.IsMovementGhost && u.State.Position.Equals(Hex.FromOffset(11, 9)));
            var rampHex = Hex.FromOffset(11, 10);
            var rampTop = GameObject.Find("Street (11, 10)").GetComponent<MeshRenderer>().bounds.max.y;
            view.SelectUnit(mover, 2);
            Assert.That(view.Movement.Plan.Unit, Is.SameAs(mover.State));
            view.Movement.Press(rampHex, Vector2.zero, 1, false);
            view.Animation.Speed = PlaybackSpeed.Normal;
            Assert.That(view.CombatShortcut(false), Is.True);
            view.Animation.Tick(.1f);
            view.Animation.Tick(.3f);
            Assert.That(mover.State.Position, Is.EqualTo(rampHex));
            Assert.That(mover.State.BridgeDeckLevel, Is.Null);
            Assert.That(mover.transform.position.y, Is.EqualTo(rampTop).Within(.0001f));
            Assert.That(mover.transform.up, Is.EqualTo(Vector3.up));

            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Urban bridge showcase");
            Click("Urban bridge showcase");
            yield return null;
            AssertImportedStreet(GameObject.Find("North elevated road (18, 5)"));
            AssertImportedStreet(GameObject.Find("Urban overpass (8, 6)"));
            AssertImportedStreet(GameObject.Find("Building skybridge (10, 9)"));
            var flatRoof = GameObject.Find("Street (9, 8)").GetComponent<MeshRenderer>();
            Assert.That(flatRoof.bounds.max.y, Is.EqualTo(4 * BattlefieldView.ElevationStep));
            Assert.That(flatRoof.GetComponent<MeshFilter>().sharedMesh.bounds.max.y, Is.Zero);
            AssertRamp("Street (6, 7)", "Urban overpass (7, 6)");
            Assert.That(GameObject.Find("Foundry (9, 9)"), Is.Not.Null);
            AssertPlayable();
        }

        private static void AssertDistinctRows(params string[] names)
        {
            var rows = names.Select(name => (RectTransform)GameObject.Find(name).transform).OrderByDescending(row => row.anchoredPosition.y).ToArray();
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
            Vector3 direction = deck.transform.position - approach.transform.position;
            direction.y = 0;
            direction.Normalize();
            var tangent = Vector3.Cross(Vector3.up, direction);
            var edgeA = Edge(approach, direction);
            var edgeB = Edge(deck, -direction);
            Assert.That(edgeA, Is.Not.Empty);
            Assert.That(edgeB, Is.Not.Empty);
            float lip = Mathf.Max(approach.transform.position.y, deck.transform.position.y);
            Assert.That(edgeA.Max(v => v.y), Is.EqualTo(lip).Within(0.0002f));
            Assert.That(edgeB.Max(v => v.y), Is.EqualTo(lip).Within(0.0002f));
            Assert.That(edgeA.Min(v => Vector3.Dot(v, tangent)), Is.EqualTo(edgeB.Min(v => Vector3.Dot(v, tangent))).Within(0.0002f));
            Assert.That(edgeA.Max(v => Vector3.Dot(v, tangent)), Is.EqualTo(edgeB.Max(v => Vector3.Dot(v, tangent))).Within(0.0002f));
            Assert.That(deck.sharedMesh.bounds.max.y, Is.Zero);
            var mesh = approach.sharedMesh;
            Assert.That(mesh.colors32.Any(color => color.Equals(StreetTiles.Marking)), Is.True);
            Assert.That(mesh.colors32.Any(color => color.Equals(StreetTiles.Curb)), Is.True);
            foreach (var point in mesh.vertices)
            {
                float expected = Mathf.InverseLerp(-StreetTiles.Apothem, StreetTiles.Apothem, point.z) * (lip - approach.transform.position.y);
                Assert.That(Mathf.Min(Mathf.Abs(point.y - expected), Mathf.Abs(point.y + StreetTiles.DeckThickness - expected)),
                    Is.LessThan(.0002f), "Top and underside must be single parallel planes.");
                Assert.That(Mathf.Abs(point.x), Is.LessThanOrEqualTo(StreetTiles.CurbHalfWidth));
            }
            Assert.That(mesh.bounds.min.z, Is.EqualTo(-StreetTiles.Apothem));
            Assert.That(mesh.bounds.max.z, Is.EqualTo(StreetTiles.Apothem));

            static Vector3[] Edge(MeshFilter filter, Vector3 toward) =>
                filter.sharedMesh.vertices.Select(filter.transform.TransformPoint)
                    .Where(v => Mathf.Abs(Vector3.Dot(v - filter.transform.position, toward) - StreetTiles.Apothem) < 0.0002f).ToArray();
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
