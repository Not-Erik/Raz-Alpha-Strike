using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicAtlasTests
    {
        [Test]
        public void TerraFlatTopPitchAndCustomPlacementUseOriginalCoordinates()
        {
            Assert.That(StrategicHex.Cell(0, 0), Is.EqualTo((0, 0)));
            foreach (var direction in StrategicHex.Directions)
            {
                var center = StrategicHex.Center(direction.Q, direction.R);
                Assert.That(StrategicHex.Squared(center.X, center.Y, 0, 0), Is.EqualTo(100).Within(1e-12));
                Assert.That(StrategicHex.Cell(center.X, center.Y), Is.EqualTo(direction));
            }
            var occupied = new HashSet<(int, int)> { (0, 0), (1, 0) };
            var nearest = StrategicHex.NearestFree(1.5, 3.25, occupied);
            Assert.That(nearest, Is.EqualTo((0, 1)));
            Assert.That(occupied, Has.Count.EqualTo(2));
        }

        [Test]
        public void TerritoryStaysBoundedAndNeverPaintsUnknownNamedClaims()
        {
            var terra = World("A", 0, 0, StrategicCatalogTests.Fact("faction", 30250101, 0, "F"));
            var unknown = World("B", 1, 0);
            var connector = World("Connector", 0, 0);
            connector.Connector = true;
            var partner = World("P", 3, -1, StrategicCatalogTests.Fact("faction", 30250101, 0, "F"));
            var atlas = new StrategicAtlas(new StrategicCatalog { Systems = new[] { terra, unknown, connector, partner },
                Factions = new[] { new StrategicFaction { Id = "F", Name = "Example", Capital = "A" } } });
            var snapshot = atlas.Snapshot(30250101);
            Assert.That(atlas.Named.Count, Is.EqualTo(3));
            Assert.That(snapshot.Territory[(1, 0)].State, Is.EqualTo(StrategicOwnership.Unknown));
            Assert.That(snapshot.Territory[(0, 1)].Owners, Is.EqualTo(new[] { "F" }));
            Assert.That(snapshot.Territory.ContainsKey((0, 7)), Is.False);
            Assert.That(snapshot.Capitals, Does.ContainKey("A"));
        }

        [Test]
        public void SearchFindsAnAliasAndShowsHistoricalNameOnlyAtItsDate()
        {
            var world = World("A", 0, 0, StrategicCatalogTests.Fact("name", 30250101, 0, "Renamed"));
            var atlas = new StrategicAtlas(new StrategicCatalog { Systems = new[] { world } });
            Assert.That(atlas.Search("renamed", 2).Single(), Is.SameAs(world));
            Assert.That(world.NameAt(30241231), Is.EqualTo("A"));
            Assert.That(world.NameAt(30250101), Is.EqualTo("Renamed"));
        }

        internal static StrategicSystem World(string id, int q, int r, params StrategicFact[] facts)
        {
            var point = StrategicHex.Center(q, r);
            return new StrategicSystem { Id = id, Name = id, X = point.X, Y = point.Y, Q = q, R = r, Primary = 0, Facts = facts };
        }
    }
}
