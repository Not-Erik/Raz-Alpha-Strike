using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class BattlefieldTests
    {
        [Test]
        public void NeighborsAreDistinctAndOppositesReturnToOrigin()
        {
            var origin = new Hex(-3, 7);
            var neighbors = new HashSet<Hex>();
            for (int i = 0; i < 6; i++)
            {
                Hex next = origin.Neighbor((HexDirection)i);
                Assert.That(neighbors.Add(next), Is.True);
                Assert.That(origin.Distance(next), Is.EqualTo(1));
                Assert.That(next.Neighbor((HexDirection)((i + 3) % 6)), Is.EqualTo(origin));
            }
            Assert.That(origin.Distance(new Hex(1, 3)), Is.EqualTo(4));
            Assert.That(origin.Distance(new Hex(-1, 11)), Is.EqualTo(6));
        }

        [Test]
        public void FlatTopConversionRoundTripsPositiveAndNegativeCoordinates()
        {
            for (int col = -5; col <= 5; col++)
            for (int row = -5; row <= 5; row++)
            {
                Hex hex = Hex.FromOffset(col, row);
                Assert.That(hex.ToOffset(), Is.EqualTo((col, row)));
                var (x, z) = hex.ToPlane();
                Assert.That(Hex.FromPlane(x + 0.2, z - 0.2), Is.EqualTo(hex));
            }
            var northeast = new Hex(0, 0).Neighbor(HexDirection.NorthEast).ToPlane();
            Assert.That(northeast.X, Is.EqualTo(1.5));
            Assert.That(northeast.Z, Is.EqualTo(Math.Sqrt(3) / 2).Within(1e-9));
        }

        [TestCase(MapSize.Small, 272)]
        [TestCase(MapSize.Standard, 544)]
        [TestCase(MapSize.Large, 816)]
        public void RectangularBoundsAndFixturesAreDeterministic(MapSize size, int count)
        {
            var first = BattlefieldMap.CreateFixture(size);
            var second = BattlefieldMap.CreateFixture(size);
            Assert.That(first.Height, Is.EqualTo(17));
            Assert.That(first.Width, Is.EqualTo((int)size));
            Assert.That(first.Count, Is.EqualTo(count));
            var kinds = new HashSet<string>();
            for (int col = -1; col <= first.Width; col++)
            for (int row = -1; row <= first.Height; row++)
            {
                var hex = Hex.FromOffset(col, row);
                bool inside = col >= 0 && col < first.Width && row >= 0 && row < first.Height;
                Assert.That(first.Contains(hex), Is.EqualTo(inside));
                if (!inside) continue;
                Assert.That(first[hex].TerrainId, Is.EqualTo(second[hex].TerrainId));
                Assert.That(first[hex].Elevation, Is.EqualTo(second[hex].Elevation));
                kinds.Add(first[hex].TerrainId);
            }
            Assert.That(kinds, Is.EquivalentTo(new[] {"clear", "woods", "rough", "water"}));
            Assert.That(first[Hex.FromOffset(3, 2)].Elevation, Is.EqualTo(-1));
            Assert.That(first[Hex.FromOffset(11, 6)].Elevation, Is.EqualTo(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = first[Hex.FromOffset(-1, 0)]; });
        }
    }
}
