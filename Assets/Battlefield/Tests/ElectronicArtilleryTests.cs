using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class ElectronicArtilleryTests
    {
        private static readonly Hex Start = new(5, 3);
        private static readonly Hex Spot = new(5, 7);
        private static readonly Hex Target = new(5, 9);

        [Test]
        public void EquipmentRangesFollowPrintedRules()
        {
            var roster = Roster();
            var standard = Place(roster, Team.Allied, Start, "ECM", "PRB");
            var light = Place(roster, Team.Enemy, Spot, "LECM", "LPRB");
            var angel = Place(roster, Team.Enemy, Target, "AECM", "BH");
            Assert.That(ElectronicRules.Covers(standard, Target), Is.True);
            Assert.That(ElectronicRules.Covers(standard, Target.Neighbor(HexDirection.North)), Is.False);
            Assert.That(ElectronicRules.CoverageRadius(light), Is.EqualTo(1));
            Assert.That(ElectronicRules.SuiteCount(angel), Is.EqualTo(2));
            Assert.That(ElectronicRules.ProbeRadius(standard), Is.EqualTo(9));
            Assert.That(ElectronicRules.ProbeRadius(light), Is.EqualTo(6));
            Assert.That(ElectronicRules.ProbeRadius(angel), Is.EqualTo(13));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void C3UsesSpottersRangeWithoutChangingDamageBracketAndEcmCanCutTheLink(bool ecm)
        {
            var roster = Roster();
            var master = Add(roster, Team.Allied, Start, new[] { "C3M" }, "one");
            var slave = Add(roster, Team.Allied, Spot, new[] { "C3S" }, "one");
            var enemy = Place(roster, Team.Enemy, Target);
            var emitter = ecm ? Place(roster, Team.Enemy, new Hex(9, 3), "ECM") : null;
            var turn = Turn(roster);
            Combat(turn, master, slave, enemy, emitter);
            var preview = turn.PreviewAttack(master, enemy);
            Assert.That(preview.Range, Is.EqualTo(WeaponRange.Medium));
            Assert.That(preview.Damage.Points, Is.EqualTo(2));
            Assert.That(preview.DistanceModifier, Is.EqualTo(ecm ? 2 : 0));
        }

        [Test]
        public void EccmCanOnlyChangeInEndAndChangingModeReleasesHostileProbes()
        {
            var roster = Roster();
            var blue = Place(roster, Team.Allied, Start, "AECM");
            var red = Place(roster, Team.Enemy, Spot, "ECM", "PRB");
            var target = Place(roster, Team.Allied, new Hex(6, 4));
            var turn = Turn(roster);
            Combat(turn, blue, red, target);
            Assert.That(turn.CanScan(red, target), Is.False);
            Assert.That(turn.SwitchEcm(blue, ElectronicMode.Eccm), Is.False);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(turn.SwitchEcm(blue, ElectronicMode.Eccm), Is.True);
            Assert.That(turn.SwitchEcm(blue, ElectronicMode.Ecm), Is.False);
            Assert.That(turn.CanScan(red, target), Is.True);
        }

        [Test]
        public void EqualOpposingSuitesCancelInOverlap()
        {
            var roster = Roster();
            var blue = Place(roster, Team.Allied, Start, "ECM", "PRB");
            var red = Place(roster, Team.Enemy, Spot, "ECM", "PRB");
            var turn = Turn(roster);
            Assert.That(turn.CanScan(blue, red), Is.True);
            Assert.That(turn.CanScan(red, blue), Is.True);
        }

        [TestCase(6, true)]
        [TestCase(1, false)]
        public void TagIsAnAdditionalAttackAndBothOutcomesRegisterTheSpot(int die, bool hit)
        {
            var roster = Roster();
            var unit = Place(roster, Team.Allied, Spot, "TAG");
            var target = Place(roster, Team.Enemy, Target);
            var turn = Turn(roster, () => die);
            Combat(turn, unit, target);
            Assert.That(turn.DeclareTag(unit, target), Is.True);
            Assert.That(turn.TagResult(unit, target), Is.EqualTo(hit));
            Assert.That(turn.DeclareTag(unit, target), Is.False);
            Assert.That(turn.DeclareAttack(unit, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults.Count, Is.EqualTo(1));
        }

        [Test]
        public void NarcAppliesImmediatelyToEligibleAttacks()
        {
            var roster = Roster();
            var spotter = Place(roster, Team.Allied, Spot, "CNARC1");
            var shooter = Place(roster, Team.Allied, Start, "LRM1/1/1");
            var red = Place(roster, Team.Enemy, Target);
            var turn = Turn(roster, () => 5);
            Combat(turn, shooter, spotter, red);
            Assert.That(turn.DeclareNarc(spotter, red), Is.True);
            Assert.That(turn.DeclareNarc(spotter, red), Is.False);
            Assert.That(turn.PreviewAttack(shooter, red).MaximumDamage, Is.EqualTo(3));
            Assert.That(turn.IsCombatAttacker(spotter), Is.True);
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void ArtilleryUsesOneRollAndAppliesInnerOuterAndFriendlyDamage(AttackMethod method)
        {
            var roster = Roster();
            var gun = Place(roster, Team.Allied, Start, "ART-LT1");
            var red = Place(roster, Team.Enemy, Target);
            var friendly = Place(roster, Team.Allied, Target.Neighbor(HexDirection.North));
            var outer = Place(roster, Team.Enemy, Target.Neighbor(HexDirection.North).Neighbor(HexDirection.North));
            int rolls = 0;
            var turn = Turn(roster, () => { rolls++; return 5; }, method);
            Combat(turn, gun, red, friendly, outer);
            var shot = turn.PreviewArtillery(gun, 0, Target);
            Assert.That(shot.Legal, Is.True, shot.Reason);
            Assert.That(shot.Profile.Radius, Is.EqualTo(2));
            Assert.That(turn.DeclareArtillery(gun, 0, Target), Is.True);
            Assert.That(turn.DeclareArtillery(gun, 0, Target), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(rolls, Is.EqualTo(2));
            Assert.That(red.Readout.Armor, Is.EqualTo(5));
            Assert.That(friendly.Readout.Armor, Is.EqualTo(5));
            Assert.That(outer.Readout.Armor, Is.EqualTo(7));
        }

        [TestCase("ART-SC1", 1, 1, 1)]
        [TestCase("ART-SC1", 1, 2, 0)]
        [TestCase("ART-S1", 1, 1, 6)]
        public void ScatterUsesMarginAndCannonDistance(string code, int first, int second, int distance)
        {
            var roster = Roster();
            var gun = Place(roster, Team.Allied, Spot, code);
            var red = Place(roster, Team.Enemy, Target);
            var rolls = new Queue<int>(new[] { first, second, 1 });
            var turn = Turn(roster, rolls.Dequeue);
            Combat(turn, gun, red);
            var shot = turn.PreviewArtillery(gun, 0, Target);
            Assert.That(shot.Legal, Is.True, shot.Reason);
            var realized = new List<string>();
            turn.Logged += realized.Add;
            Assert.That(turn.DeclareArtillery(gun, 0, Target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That((shot.Number - first - second) / (shot.Profile.IsCannon ? 2 : 1), Is.EqualTo(distance));
            Assert.That(realized.Exists(line => line.Contains("scatter") &&
                line.Contains(new Hex(Target.Q, Target.R + distance).ToOffset().ToString())), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DistantArtilleryArrivesNextTurnAndHomingUsesArrivalTurnTag(bool homing)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Standard, _ => new Tile("clear", 0)));
            var gun = Place(roster, Team.Allied, new Hex(4, 0), homing ? "ART-AIS1" : "ART-LT1");
            var observer = Place(roster, Team.Allied, new Hex(24, 0), "TAG", "PRB");
            var target = Place(roster, Team.Enemy, new Hex(27, 0));
            var neighbor = Place(roster, Team.Enemy, new Hex(27, 1));
            int rolls = 0, initiative = 0;
            var turn = new BattleTurn(roster, () => initiative++ % 4 < 2 ? 1 : 6,
                combatDie: () => { rolls++; return 6; }, criticalDie: () => 3);
            var log = new List<string>();
            turn.Logged += log.Add;

            Combat(turn, gun, observer, target, neighbor);
            var preview = turn.PreviewArtillery(gun, 0, target.Position, homing: homing);
            Assert.That(preview.FlightTurns, Is.EqualTo(1));
            Assert.That(turn.DeclareArtillery(gun, 0, target.Position, homing: homing), Is.True);
            Assert.That(turn.DeclareArtillery(gun, 0, target.Position, homing: homing), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(rolls, Is.Zero, "A distant round must not roll on its launch turn.");
            Assert.That(target.Readout.Armor, Is.EqualTo(8));
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            for (int step = 0; step < 3; step++) Assert.That(turn.AdvanceEnd(), Is.True);

            Combat(turn, gun, observer, target, neighbor);
            if (homing) Assert.That(turn.DeclareTag(observer, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(target.Readout.Armor, Is.EqualTo(homing ? 6 : 5));
            Assert.That(neighbor.Readout.Armor, Is.EqualTo(homing ? 8 : 5));
            Assert.That(log.Exists(line => line.Contains("turn 2") && line.Contains("TN")), Is.True);
        }

        private static UnitRoster Roster() => new(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));

        private static UnitState Place(UnitRoster roster, Team team, Hex hex, params string[] abilities) =>
            Add(roster, team, hex, abilities, null);

        private static UnitState Add(UnitRoster roster, Team team, Hex hex, string[] abilities, string network)
        {
            var profile = new UnitProfile("TST", UnitKind.BattleMech, true, 0, 4, 2, 1, "4", "2", "1", 0, 8, 5,
                Array.ConvertAll(abilities, name => new AbilityTag(name, "")));
            Assert.That(roster.TryPlace(new UnitDefinition("test", "Test unit", 8, profile, network: network),
                team, hex, team == Team.Allied ? HexDirection.North : HexDirection.South, out var unit), Is.True);
            return unit;
        }

        private static BattleTurn Turn(UnitRoster roster, Func<int> combat = null, AttackMethod method = AttackMethod.Standard) =>
            new(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue, combatDie: combat ?? (() => 1), criticalDie: () => 3, method: method);

        private static void Combat(BattleTurn turn, params UnitState[] units)
        {
            turn.RollInitiative();
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(Array.Find(units, turn.CanMove)), Is.True);
        }
    }
}
