using System;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class TacticalReadoutTests
    {
        [TestCase(20)]
        [TestCase(40)]
        [TestCase(96)]
        public void HealthCapacityComesFromDefinition(int capacity)
        {
            var profile = Profile(capacity);
            var definition = new UnitDefinition("fixture", "Fixture", 12, profile);
            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            Assert.That(roster.TryPlace(definition, Team.Allied, new Hex(0, 0), HexDirection.North, out var full), Is.True);
            Assert.That(full.Readout.Armor, Is.EqualTo(capacity));
            Assert.That(full.Readout.Structure, Is.EqualTo(capacity + 5));
            var snapshot = new UnitReadout(profile, capacity - 2, capacity + 1, HeatStage.Shutdown);
            Assert.That(roster.TryPlace(definition, Team.Allied, new Hex(0, 1), HexDirection.North, out var damaged,
                snapshot), Is.True);
            Assert.That(damaged.Readout.Armor, Is.EqualTo(capacity - 2));
            Assert.That(damaged.Readout.Structure, Is.EqualTo(capacity + 1));
            Assert.That(roster.BeginMovement(damaged), Is.Null);
            Assert.Throws<ArgumentOutOfRangeException>(() => new UnitReadout(profile, capacity + 1, 0));
        }

        [Test]
        public void BattleMechCriticalLimitsDistinguishTerminalEngineHitsFromUncappedCounters()
        {
            var profile = Profile(40);
            var result = new UnitReadout(profile, 38, 12, HeatStage.Three, engine: 2, fireControl: 7, movement: 8, weapon: 9);
            Assert.That(profile.CriticalLimit(CriticalKind.Engine), Is.EqualTo(2));
            Assert.That(result.Received(CriticalKind.Engine), Is.EqualTo(2));
            Assert.That(result.Received(CriticalKind.FireControl), Is.EqualTo(7));
            Assert.That(result.Received(CriticalKind.Movement), Is.EqualTo(8));
            Assert.That(result.Received(CriticalKind.Weapon), Is.EqualTo(9));
            foreach (var kind in new[] { CriticalKind.FireControl, CriticalKind.Movement, CriticalKind.Weapon })
                Assert.That(profile.CriticalLimit(kind), Is.Null);
            Assert.Throws<ArgumentOutOfRangeException>(() => new UnitReadout(profile, 38, 12, engine: 3));
        }

        private static UnitProfile Profile(int armor) =>
            new UnitProfile("Test", UnitKind.BattleMech, true, 42, 4, 4, 2, "4", "3", "2", 1, armor, armor + 5);
    }
}
