using System;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicHexLayoutTests
    {
        [Test]
        public void AtlasKeepsEveryNamedSystemAndReservesNaturalCells()
        {
            var terra = new StrategicSystem { Id = "mekhq:system:Terra" };
            var near = new StrategicSystem { Id = "b", X = .1, Y = .2 };
            var far = new StrategicSystem { Id = "c", X = 10, Y = 1 };
            var connector = new StrategicSystem { Id = "connector", Connector = true, X = .1, Y = .2 };
            var systems = new[] { near, terra, far, connector };
            var layout = new StrategicHexLayout(systems);
            var again = new StrategicHexLayout(systems.Reverse());
            Assert.That(layout.Positions[terra.Id].Assigned, Is.EqualTo((0, 0)));
            Assert.That(layout.Positions[far.Id].Steps, Is.Zero);
            Assert.That(layout.Positions[near.Id].Steps, Is.EqualTo(1));
            Assert.That(layout.Positions[near.Id].Assigned, Is.EqualTo(again.Positions[near.Id].Assigned));
            Assert.That(layout.CollisionGroups, Is.EqualTo(1));
            Assert.That(layout.CollidingSystems, Is.EqualTo(2));
            Assert.That(layout.Occupied.Count, Is.EqualTo(3));
            Assert.That(layout.Point(connector), Is.EqualTo((.1, .2)));
            Assert.That((near.X, near.Y), Is.EqualTo((.1, .2)));
            var center = layout.Center(1, 0);
            Assert.That(Math.Sqrt(center.X * center.X + center.Y * center.Y), Is.EqualTo(10).Within(1e-10));
        }

        [Test]
        public void IsolatedWorldAndConnectorDoNotClaimEmptySpace()
        {
            var world = StrategicAtlasTests.World("world", 0, 0, StrategicCatalogTests.Fact("faction", 30250101, 0, "F"));
            var connector = StrategicAtlasTests.World("connector", 1, 0, StrategicCatalogTests.Fact("faction", 30250101, 0, "F"));
            connector.Connector = true;
            var catalog = new StrategicCatalog { Systems = new[] { world, connector }, Factions = new[] { new StrategicFaction
                { Id = "F", Name = "Test", Capital = "world" } } };
            var atlas = new StrategicAtlas(catalog);
            var snapshot = atlas.Snapshot(30250101);
            Assert.That(snapshot.Territory.Count, Is.EqualTo(1));
            Assert.That(snapshot.Capitals.ContainsKey(world.Id), Is.True);
            Assert.That(snapshot.Ownership[world.Id].Owners, Is.EqualTo(new[] { "F" }));
        }

        [Test]
        public void PoliticalCoverageJoinsTerritoryAtBoundsAndPreservesNamedEnclavesAndDisputes()
        {
            var f = StrategicCatalogTests.Fact("faction", 30250101, 0, "F");
            var e = StrategicCatalogTests.Fact("faction", 30250101, 0, "E");
            var mixed = StrategicCatalogTests.Fact("faction", 30250101, 0, "F", "E");
            var worlds = new[]
            {
                StrategicAtlasTests.World("A", 0, 0, f), StrategicAtlasTests.World("B", 4, -2, f),
                StrategicAtlasTests.World("E", 2, 0, e), StrategicAtlasTests.World("C", 1, 0, mixed),
                StrategicAtlasTests.World("D", 7, -3, e)
            };
            // Legacy coordinates never determine the live layout.
            worlds[1].Q = 777;
            var atlas = new StrategicAtlas(new StrategicCatalog { Systems = worlds,
                Factions = new[] { new StrategicFaction { Id = "F", Name = "F" }, new StrategicFaction { Id = "E", Name = "E" } } });
            var early = atlas.Snapshot(30241231);
            var later = atlas.Snapshot(30250101);
            Assert.That(early.Territory.Count, Is.EqualTo(worlds.Length));
            Assert.That(later.Territory.Count, Is.GreaterThan(early.Territory.Count));
            Assert.That(later.Territory[(2, -2)].Key, Is.EqualTo("F"));
            Assert.That(later.Territory[(2, 0)].Key, Is.EqualTo("E"));
            Assert.That(later.Territory[(1, 0)].State, Is.EqualTo(StrategicOwnership.Contested));
            Assert.That(later.Territory.ContainsKey((0, 9)), Is.False);
            Assert.That(atlas.Named[(4, -2)].Id, Is.EqualTo("B"));
        }
    }
}
