using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MapEditTests
    {
        [TestCase(MapSize.Small)]
        [TestCase(MapSize.Standard)]
        [TestCase(MapSize.Large)]
        public void BrushLineAndFillAreSeparateUndoTransactions(MapSize size)
        {
            var history = new MapEditHistory(MapDocument.Blank(size));
            var a = Hex.FromOffset(4, 4);
            var b = Hex.FromOffset(4, 9);
            history.Line(a, b, 1, MapBrush.Terrain, "woods", 0);
            history.Line(b, Hex.FromOffset(4, 10), 1, MapBrush.Terrain, "woods", 0);
            Assert.That(history.Finish(out string issue), Is.True, issue);
            int painted = history.Document.cells.Count(cell => cell.terrain == "woods");
            Assert.That(painted, Is.GreaterThan(12));
            history.Fill(a, "heavy-woods", 0);
            Assert.That(history.Finish(out issue), Is.True, issue);
            Assert.That(history.Document.cells.Count(cell => cell.terrain == "heavy-woods"), Is.EqualTo(painted));
            Assert.That(history.Undo(), Is.True);
            Assert.That(history.Document.cells.Count(cell => cell.terrain == "woods"), Is.EqualTo(painted));
            Assert.That(history.Undo() && !history.Dirty && history.Redo(), Is.True);
            history.Line(a, a, 0, MapBrush.Elevation, null, 1);
            Assert.That(history.Finish(out issue), Is.True, issue);
            Assert.That(history.CanRedo, Is.False);
        }

        [Test]
        public void ConnectedWaterRetainsDepthAndFailedBridgeChangesAreAtomic()
        {
            var edit = new MapEditHistory(MapDocument.Blank(MapSize.Small));
            var first = Hex.FromOffset(6, 5);
            var a = first.Neighbor(HexDirection.North);
            var b = a.Neighbor(HexDirection.North);
            var last = b.Neighbor(HexDirection.North);
            edit.Line(a, b, 0, MapBrush.Terrain, "water", 5);
            Assert.That(edit.Finish(out string issue), Is.True, issue);
            edit.Line(b, b, 0, MapBrush.WaterDepth, null, 12);
            Assert.That(edit.Finish(out issue), Is.True, issue);
            edit.Line(a, a, 0, MapBrush.Elevation, null, -1);
            Assert.That(edit.Finish(out issue), Is.True, issue);
            Assert.That(edit.Document.cells[edit.Document.Index(a)].Tile.WaterDepth, Is.EqualTo(5));
            Assert.That(edit.Document.cells[edit.Document.Index(b)].Tile.WaterDepth, Is.EqualTo(12));
            Assert.That(edit.Document.cells[edit.Document.Index(b)].waterSurface, Is.EqualTo(-1));
            Assert.That(edit.PlaceBridge(first, last, false, out issue), Is.True, issue);
            Assert.That(edit.SetBridgeDeck(a, 1, out issue), Is.True, issue);
            Assert.That(edit.SetBridgeDeck(a, 2, out issue), Is.False);
            Assert.That(issue, Does.Contain("ramps"));
            var map = edit.Document.Create(null, null, out _);
            Assert.That(map.BridgeAt(a).DeckLevel, Is.EqualTo(1));
            Assert.That(map[a].WaterDepth, Is.EqualTo(5));
            Assert.That(map[b].WaterDepth, Is.EqualTo(12));
            var rover = new UnitDefinition("roadtest", "Road test", 14, new UnitProfile("ROAD", UnitKind.CombatVehicle,
                true, 18, 4, 2, 1, "2", "2", "1", 0, 4, 2, motive: GroundMotive.Wheeled));
            var roster = new UnitRoster(map);
            Assert.That(roster.TryPlace(rover, Team.Allied, first, HexDirection.North, out var unit), Is.True);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Deck) && plan.LockWaypoint(b), Is.True);
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.OnBridgeDeck, Is.True);
        }

        [Test]
        public void RoadsConnectOnTheSameLevelAndBuildingsRetainTheirWholeFootprint()
        {
            var edit = new MapEditHistory(MapDocument.Blank(MapSize.Small));
            var a = Hex.FromOffset(3, 4);
            var b = a.Neighbor(HexDirection.North);
            edit.Line(a, b, 0, MapBrush.Road, null, 0);
            Assert.That(edit.Finish(out string issue), Is.True, issue);
            Assert.That(edit.Document.Roads()[a], Is.EqualTo(1));
            Assert.That(edit.Document.Roads()[b], Is.EqualTo(8));
            edit.Line(b, b, 0, MapBrush.Elevation, null, 1);
            Assert.That(edit.Finish(out issue), Is.True, issue);
            Assert.That(edit.Document.Roads(), Is.Empty);
            var c = Hex.FromOffset(9, 5);
            var d = c.Neighbor(HexDirection.NorthEast);
            var feature = new MapFeature { label = "Modular unit", kind = (int)BuildingKind.Medium, height = 1, cf = 4,
                cells = new[] { edit.Document.Index(c), edit.Document.Index(d) }, asset = "base", rotation = 4 };
            Assert.That(edit.Place(feature, out issue), Is.True, issue);
            Assert.That(edit.Place(feature, out issue), Is.False);
            Assert.That(edit.Stack(d, "upper", 1, out issue), Is.True, issue);
            var built = edit.Document.Create(null, null, out _);
            Assert.That(built.BuildingAt(d), Is.SameAs(built.BuildingAt(c)));
            Assert.That(built[d].BuildingHeight, Is.EqualTo(2));
            Assert.That(edit.Document.features.Single().rotation, Is.EqualTo(4));
            edit.Line(d, d, 0, MapBrush.Erase, null, 0);
            Assert.That(edit.Finish(out issue), Is.True, issue);
            Assert.That(edit.Document.features, Is.Empty);
            Assert.That(edit.Undo(), Is.True);
            Assert.That(edit.Document.features.Single().upper, Is.EqualTo("upper"));
        }

        [Test]
        public void ValidationRejectsDisconnectedEdges()
        {
            var edit = new MapEditHistory(MapDocument.Blank(MapSize.Small));
            edit.Line(Hex.FromOffset(0, 0), Hex.FromOffset(0, 16), 0, MapBrush.Terrain, "water", 3);
            Assert.That(edit.Finish(out string issue), Is.True, issue);
            Assert.That(ProceduralMapGenerator.ValidateEditedMap(edit.Document.Create(null, null, out var sites), null, sites),
                Does.Contain("west edge"));
        }
    }
}
