using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class UnitRosterTests
    {
        private readonly UnitDefinition atlas = new UnitDefinition("atlas", "Atlas");

        [Test]
        public void PlacementRejectsOccupiedOutOfBoundsAndInvalidFacing()
        {
            var roster = NewRoster();
            var hex = Hex.FromOffset(3, 4);
            Assert.That(roster.TryPlace(atlas, Team.Allied, hex, HexDirection.North, out var unit), Is.True);
            Assert.That(roster.TryPlace(atlas, Team.Enemy, hex, HexDirection.South, out _), Is.False);
            Assert.That(roster.TryPlace(atlas, Team.Enemy, Hex.FromOffset(16, 0), HexDirection.South, out _), Is.False);
            Assert.That(roster.TryPlace(atlas, Team.Enemy, Hex.FromOffset(15, 0), (HexDirection)6, out _), Is.False);
            Assert.That(roster.TryGet(hex, out var occupant), Is.True);
            Assert.That(occupant, Is.SameAs(unit));
        }

        [Test]
        public void RetainsEachOfTheSixFacings()
        {
            var roster = NewRoster();
            for (int index = 0; index < 6; index++)
            {
                var facing = (HexDirection)index;
                Assert.That(roster.TryPlace(atlas, Team.Enemy, Hex.FromOffset(index, 0), facing, out var unit), Is.True);
                Assert.That(unit.Facing, Is.EqualTo(facing));
                Assert.That(unit.Definition, Is.SameAs(atlas));
            }
        }

        [Test]
        public void SelectionAcceptsOnlyLocalUnitsAndCanClear()
        {
            var roster = NewRoster();
            var other = NewRoster();
            var hex = Hex.FromOffset(1, 1);
            roster.TryPlace(atlas, Team.Allied, hex, HexDirection.North, out var unit);
            other.TryPlace(atlas, Team.Enemy, hex, HexDirection.NorthWest, out var foreign);
            Assert.That(roster.Select(unit), Is.True);
            Assert.That(roster.Select(foreign), Is.False);
            Assert.That(roster.Selected, Is.SameAs(unit));
            Assert.That(roster.Select(null), Is.True);
            Assert.That(roster.Selected, Is.Null);
        }

        private static UnitRoster NewRoster() => new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
    }
}
