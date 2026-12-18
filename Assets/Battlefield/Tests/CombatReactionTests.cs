using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield.Tests
{
    public sealed class CombatReactionTests
    {
        private static readonly Hex Origin = new(4, 4);
        private static readonly Hex Contact = new(4, 8);

        [TestCase(AttackMethod.Standard, 1, 2, 2)]
        [TestCase(AttackMethod.MultipleAttackRolls, 1, 6, 2)]
        [TestCase(AttackMethod.DualFactor, 1, 4, 2)]
        [TestCase(AttackMethod.Standard, 2, 0, 0)]
        public void PointDefenseSpendsBeforeDiceAndKeepsDeclaredOverheat(AttackMethod method, int spend, int rolled, int damage)
        {
            int dice = 0;
            var (turn, roster) = Setup(method, () => { dice++; return 4; });
            var attacker = Place(roster, Team.Allied, Origin, "2", tags: new[] { "SRM2/2/0" });
            var target = Place(roster, Team.Enemy, Contact, "1", tags: new[] { "PNT2" });
            Start(turn, attacker, target);

            Assert.That(turn.PointDefenseRemaining(target), Is.EqualTo(2));
            Assert.That(turn.DeclareAttack(attacker, target, overheat: 1), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.PointDefense));
            Assert.That(dice, Is.Zero);
            Assert.That(turn.AdvanceExhaustedCombat(), Is.False);
            Assert.That(turn.RespondToCombatReaction(spend), Is.True);

            var result = turn.CombatResults.Single();
            Assert.That(dice, Is.EqualTo(rolled));
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            Assert.That(result.Declaration.Overheat, Is.EqualTo(1));
            Assert.That(turn.PointDefenseRemaining(target), Is.EqualTo(2 - spend));
            Assert.That(turn.PendingCombatReaction, Is.Null);
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Enemy));
            Assert.That(turn.RespondToCombatReaction(1), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyExplicitArrowTargetMayIntercept(bool directTarget)
        {
            int dice = 0;
            var (turn, roster) = Setup(AttackMethod.Standard, () => { dice++; return 6; });
            var attacker = Place(roster, Team.Allied, Origin, "1", tags: new[] { "ART-AIS1" });
            var target = Place(roster, Team.Enemy, Contact, "1", tags: new[] { "PNT2" });
            Start(turn, attacker, target);
            Assert.That(turn.DeclareArtillery(attacker, 0, target.Position, directTarget ? target : null), Is.True);
            turn.FinishCombatSide(Team.Allied);
            if (directTarget)
            {
                Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.ArrowDefense));
                Assert.That(dice, Is.Zero);
                Assert.That(turn.RespondToCombatReaction(2), Is.True);
                Assert.That(dice, Is.Zero);
                Assert.That(target.Readout.Armor, Is.EqualTo(20));
            }
            else
            {
                Assert.That(turn.PendingCombatReaction, Is.Null);
                Assert.That(dice, Is.EqualTo(2));
                Assert.That(target.Readout.Armor, Is.LessThan(20));
            }
        }

        [Test]
        public void RamEscortCanDefendFriendlyTargetAfterAHit()
        {
            var (turn, roster) = Setup(AttackMethod.Standard, () => 4);
            var attacker = Place(roster, Team.Allied, Origin, "2", tags: new[] { "LRM2/2/2" });
            var target = Place(roster, Team.Enemy, Contact, "1");
            var escort = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.SouthEast), "1", tags: new[] { "RAMS" });
            Start(turn, attacker, target, escort);
            turn.DeclareAttack(attacker, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.Rams));
            Assert.That(turn.PendingCombatReaction.Unit, Is.SameAs(escort));
            Assert.That(turn.PendingCombatReaction.Rolls.Single().Hit, Is.True);
            turn.RespondToCombatReaction(1);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(1));
        }

        [Test]
        public void LuckyHasPriorityThenButterflyReplacesTheWholeMixedAttack()
        {
            var dice = new Queue<int>(new[] { 1, 1, 4, 4, 5, 5, 1, 2 });
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "2", spa: new[] { "Lucky (2)" });
            var target = Place(roster, Team.Enemy, Contact, "1", spa: new[] { "Float Like a Butterfly" });
            Start(turn, attacker, target);

            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.Lucky));
            Assert.That(turn.PendingCombatReaction.Available, Is.EqualTo(2));
            turn.RespondToCombatReaction(0);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.Butterfly));
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.CombatResults.Single().Rolls.Select(roll => roll.First + roll.Second), Is.EqualTo(new[] { 10, 3 }));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void AcceptedLuckySuppressesButterflyAndUsesAFreshDualFactorPilotDie()
        {
            var dice = new Queue<int>(new[] { 1, 1, 6, 5, 3, 4 });
            var (turn, roster) = Setup(AttackMethod.DualFactor, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "2", spa: new[] { "Lucky" });
            var target = Place(roster, Team.Enemy, Contact, "1", spa: new[] { "Float Like a Butterfly" });
            Start(turn, attacker, target);
            turn.DeclareAttack(attacker, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.Lucky));
            turn.RespondToCombatReaction(1);
            Assert.That(turn.PendingCombatReaction, Is.Null);
            Assert.That(turn.CombatResults.Single().Rolls.Select(roll => (roll.First, roll.Second)),
                Is.EqualTo(new[] { (5, 3), (5, 4) }));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void DualFactorSpecialistReplacesOnlyTheSelectedPointDie()
        {
            var dice = new Queue<int>(new[] { 1, 1, 6, 5 });
            var (turn, roster) = Setup(AttackMethod.DualFactor, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "2", spa: new[] { "Weapon Specialist" });
            var target = Place(roster, Team.Enemy, Contact, "1");
            Start(turn, attacker, target);
            turn.DeclareAttack(attacker, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.WeaponSpecialist));
            Assert.That(turn.RespondToCombatReaction(1, 1), Is.False);
            Assert.That(turn.RespondToCombatReaction(1, 0), Is.True);
            Assert.That(turn.CombatResults.Single().Rolls.Select(roll => (roll.First, roll.Second)),
                Is.EqualTo(new[] { (1, 5), (1, 6) }));
            Assert.That(dice, Is.Empty);
        }

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void PassingSpecialistPointRerollPreservesOrdinaryPointResults(AttackMethod method)
        {
            var dice = new Queue<int>(method == AttackMethod.DualFactor
                ? new[] { 1, 2, 6, 2, 2 } : new[] { 1, 2, 1, 6, 1, 2, 1, 2 });
            var (turn, roster) = Setup(method, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "4", spa: new[] { "Weapon Specialist" });
            var target = Place(roster, Team.Enemy, Contact, "1");
            Start(turn, attacker, target);
            Assert.That(turn.PreviewAttack(attacker, target).Number, Is.EqualTo(4));
            turn.DeclareAttack(attacker, target);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.WeaponSpecialist));
            turn.RespondToCombatReaction(0);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(1));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void StandardMultiTaskerMaySplitAgainstSameTargetAtHalfDamage()
        {
            var (turn, roster) = Setup(AttackMethod.Standard, () => 5);
            var attacker = Place(roster, Team.Allied, Origin, "5", spa: new[] { "Multi-Tasker" });
            var target = Place(roster, Team.Enemy, Contact, "1");
            Start(turn, attacker, target);
            var shot = new BattleTurn.SplitShot(target, 1);
            Assert.That(turn.TryPreviewSplitAttack(attacker, shot, shot, out var primary, out var secondary), Is.True);
            Assert.That(primary.MaximumDamage, Is.EqualTo(2));
            Assert.That(secondary.Number, Is.EqualTo(primary.Number));
            Assert.That(turn.DeclareSplitAttack(attacker, shot, shot), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Select(result => result.TargetDamage), Is.EqualTo(new[] { 2, 2 }));
        }

        [Test]
        public void MarSplitSharesOverheatAndRequiresSeparateIndirectSpotters()
        {
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, () => 5);
            var attacker = Place(roster, Team.Allied, Origin, "4", tags: new[] { "IF4" });
            var spotter = Place(roster, Team.Allied, Origin.Neighbor(HexDirection.NorthWest), "1");
            var otherSpotter = Place(roster, Team.Allied, Origin.Neighbor(HexDirection.NorthEast), "1");
            var target = Place(roster, Team.Enemy, Contact, "1");
            var other = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1");
            Start(turn, attacker, spotter, otherSpotter, target, other);
            var first = new BattleTurn.SplitShot(target, 2, WeaponMode.Indirect);
            var second = new BattleTurn.SplitShot(other, 2, WeaponMode.Indirect);
            Assert.That(turn.TryPreviewSplitAttack(attacker, first, second, out var primary, out var secondary), Is.True);
            Assert.That(primary.Spotter, Is.Not.SameAs(secondary.Spotter));
            first = new BattleTurn.SplitShot(target, 2, overheat: 1);
            second = new BattleTurn.SplitShot(other, 2, overheat: 2);
            Assert.That(turn.TryPreviewSplitAttack(attacker, first, second, out _, out _), Is.False);
            second = new BattleTurn.SplitShot(other, 2, overheat: 1);
            Assert.That(turn.DeclareSplitAttack(attacker, first, second), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Select(result => result.Declaration.Overheat), Is.EqualTo(new[] { 1, 1 }));
        }

        [TestCase(AttackMethod.Standard, BattlefieldLight.Dusk)]
        [TestCase(AttackMethod.MultipleAttackRolls, BattlefieldLight.Night)]
        [TestCase(AttackMethod.DualFactor, BattlefieldLight.PitchBlack)]
        public void TracerReducesOnlyDarknessAndPreservesEachSelectedProfile(AttackMethod method, BattlefieldLight light)
        {
            var (turn, roster) = Setup(method, () => throw new AssertionException("A preview consumed dice."),
                new BattlefieldEnvironment(light: light));
            var attacker = Place(roster, Team.Allied, Origin, "4", tags: new[] { "AC2/2/2" },
                kind: UnitKind.CombatVehicle, munitions: SpecialMunitions.Tracer);
            var target = Place(roster, Team.Enemy, Contact, "1");
            Start(turn, attacker, target);
            var ordinary = turn.PreviewAttack(attacker, target);
            var tracer = turn.PreviewAttack(attacker, target, mode: WeaponMode.Tracer, overheat: 0);
            var autocannon = turn.PreviewAttack(attacker, target, mode: WeaponMode.AcTracer, overheat: 0);
            Assert.That(tracer.Legal && autocannon.Legal, Is.True);
            Assert.That(tracer.Number, Is.EqualTo(ordinary.Number - 1));
            Assert.That(autocannon.Number, Is.EqualTo(tracer.Number));
            Assert.That(tracer.MaximumDamage, Is.EqualTo(4));
            Assert.That(autocannon.MaximumDamage, Is.EqualTo(2));
        }

        [Test]
        public void IlluminationReusesArtilleryImpactAndHasNoDamage()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0),
                new BattlefieldEnvironment(light: BattlefieldLight.Night));
            var roster = new UnitRoster(map);
            int initiativeDie = 0;
            var turn = new BattleTurn(roster, () => (++initiativeDie - 1) % 4 < 2 ? 1 : 6,
                method: AttackMethod.DualFactor, combatDie: () => 6, criticalDie: () => 3);
            var attacker = Place(roster, Team.Allied, Origin, "2", tags: new[] { "ART-LT" }, artillery: ArtilleryAmmo.Illumination);
            var target = Place(roster, Team.Enemy, Contact, "1");
            Start(turn, attacker, target);
            var shot = turn.PreviewArtillery(attacker, 0, Contact, ammunition: ArtilleryAmmo.Illumination);
            Assert.That(shot.Legal, Is.True);
            Assert.That(shot.Radius, Is.EqualTo(4));
            Assert.That(shot.DamageAt(0).Points, Is.Zero);
            Assert.That(shot.DamageAt(0).Minimal, Is.False);
            Assert.That(turn.DeclareArtillery(attacker, 0, Contact, ammunition: ArtilleryAmmo.Illumination), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(target.Readout.Armor, Is.EqualTo(20));
            for (int current = 1; current <= 10; current++)
            {
                Assert.That(map.IsIlluminated(Contact), Is.True, $"Turn {current}");
                while (turn.Phase == TurnPhase.Combat)
                    Assert.That(turn.FinishCombatSide(turn.ActiveTeam.Value), Is.True);
                while (turn.Phase == TurnPhase.End) Assert.That(turn.AdvanceEnd(), Is.True);
                if (current < 10) Start(turn, attacker, target);
            }
            Assert.That(map.IsIlluminated(Contact), Is.False);
        }

        private static (BattleTurn, UnitRoster) Setup(AttackMethod method, Func<int> die, BattlefieldEnvironment environment = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0), environment));
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            return (new BattleTurn(roster, initiative.Dequeue, method: method, combatDie: die, criticalDie: () => 3), roster);
        }

        private static UnitState Place(UnitRoster roster, Team team, Hex hex, string damage, string[] tags = null, string[] spa = null,
            UnitKind kind = UnitKind.BattleMech, SpecialMunitions munitions = SpecialMunitions.None, ArtilleryAmmo artillery = ArtilleryAmmo.Standard)
        {
            var profile = new UnitProfile("RX", kind, true, 0, 3, 2, 2, damage, damage, damage, 2, 20, 8,
                Array.ConvertAll(tags ?? Array.Empty<string>(), tag => new AbilityTag(tag, "")),
                Array.ConvertAll(spa ?? Array.Empty<string>(), PilotRules.Tag),
                motive: kind == UnitKind.CombatVehicle ? GroundMotive.Tracked : GroundMotive.Mech);
            Assert.That(roster.TryPlace(new UnitDefinition("reaction-test", "Test Unit", 12, profile, munitions: munitions, artilleryAmmunition: artillery), team, hex,
                team == Team.Allied ? HexDirection.North : HexDirection.South, out var unit), Is.True);
            return unit;
        }

        private static void Start(BattleTurn turn, params UnitState[] units)
        {
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(Array.Find(units, turn.CanMove)), Is.True);
        }
    }
}
