using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class ArmyPointValueTests
    {
        [TestCase(1, 7, 1)]
        [TestCase(7, 3, 8)]
        [TestCase(8, 3, 10)]
        [TestCase(12, 3, 14)]
        [TestCase(13, 3, 16)]
        [TestCase(14, 5, 13)]
        [TestCase(15, 5, 13)]
        [TestCase(35, 6, 27)]
        [TestCase(39, 2, 55)]
        [TestCase(52, 3, 62)]
        [TestCase(53, 3, 64)]
        [TestCase(104, 5, 94)]
        [TestCase(105, 5, 94)]
        [TestCase(200, 4, 200)]
        public void UsesPrintedPvBands(int printed, int skill, long expected) =>
            Assert.That(CombatPointValue.Adjust(printed, skill), Is.EqualTo(expected));

        [Test]
        public void CommandLimitsRoundNormallyAndOfficersUseSixUnitGroups()
        {
            Assert.That(BattleTurn.CommandSlots(7, 2), Is.EqualTo(1));
            Assert.That(BattleTurn.CommandSlots(6, 2), Is.EqualTo(2));
            Assert.That(BattleTurn.CommandSlots(9, 2), Is.Zero);
            Assert.That(BattleTurn.CommandSlots(9, 2, CommandAbility.SmallUnitActions), Is.EqualTo(1));
            Assert.That(BattleTurn.OfficerSlots(12), Is.EqualTo(2));
            Assert.That(BattleTurn.OfficerSlots(13), Is.EqualTo(3));
        }
    }
}
