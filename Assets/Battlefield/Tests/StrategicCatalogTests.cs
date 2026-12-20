using System;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicCatalogTests
    {
        [Test]
        public void HistoricalFactsPreserveEarlierFieldsAndIndependentBodyClaims()
        {
            var world = new StrategicSystem { Id = "fixture", Name = "Original", Primary = 0, Facts = new[]
            {
                Fact("name", 0, 0, "Original"), Fact("faction", 30250101, 0, "IND"),
                Fact("faction", 30280101, 0, "A"), Fact("faction", 30280101, 1, "B"),
                Fact("name", 30280101, 0, "Current"), Fact("faction", 30390101, 1, "ABN"),
                Fact("faction", 30500101, 0, "ABN"), Fact("faction", 31520101, 0, "C")
            } };
            Assert.That(world.Ownership(30241231).State, Is.EqualTo(StrategicOwnership.Unknown));
            Assert.That(world.Ownership(30250101).State, Is.EqualTo(StrategicOwnership.Independent));
            Assert.That(world.Ownership(30280101).State, Is.EqualTo(StrategicOwnership.Contested));
            Assert.That(world.Ownership(30280101).Owners, Is.EqualTo(new[] { "A", "B" }));
            Assert.That(world.Ownership(30390101).Owners, Is.EqualTo(new[] { "A" }));
            Assert.That(world.Ownership(30500101).State, Is.EqualTo(StrategicOwnership.Abandoned));
            Assert.That(world.Ownership(31520101).Owners, Is.EqualTo(new[] { "C" }));
            Assert.That(world.NameAt(30250101), Is.EqualTo("Original"));
            Assert.That(world.Names, Is.EquivalentTo(new[] { "Original", "Current" }));
        }

        [Test]
        public void InferredAndOptionalProceduralRatingsRemainDistinguishable()
        {
            var world = new StrategicSystem { Id = "fixture", Primary = 0,
                Facts = new[] { Fact("socioIndustrial", 30250101, 0, "A-C-B-B-A") } };
            Assert.That(world.Rating("technology", 30250101).Value, Is.EqualTo("5"));
            Assert.That(world.Rating("industry", 30250101).Value, Is.EqualTo("3"));
            Assert.That(world.Rating("industry", 30250101).Evidence, Is.EqualTo(StrategicEvidence.Inferred));
            Assert.That(world.Rating("wealth", 30250101), Is.Null);
            Assert.That(world.Rating("wealth", 30250101, true).Evidence, Is.EqualTo(StrategicEvidence.Procedural));
            Assert.That(world.Rating("wealth", 30250101, true).Value, Is.EqualTo(world.Rating("wealth", 30280101, true).Value));
            world.Connector = true;
            Assert.That(world.Rating("wealth", 30250101, true), Is.Null);
        }

        [Test]
        public void SchemaValidationRejectsDuplicateIdsAndImpossibleDates()
        {
            var system = new StrategicSystem { Id = "fixture", Name = "Example" };
            var catalog = new StrategicCatalog { Systems = new[] { system, system } };
            Assert.Throws<ArgumentException>(catalog.Validate);
            catalog.Systems = new[] { system };
            system.Facts = new[] { Fact("name", 30250229, 0, "Impossible") };
            Assert.Throws<ArgumentException>(catalog.Validate);
        }

        internal static StrategicFact Fact(string key, int date, int body, params string[] values) =>
            new() { Key = key, Date = date, Body = body, Values = values };
    }
}
