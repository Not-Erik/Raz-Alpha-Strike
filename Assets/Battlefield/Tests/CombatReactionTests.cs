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

        [TestCase(AttackMethod.Standard, false)]
        [TestCase(AttackMethod.Standard, true)]
        [TestCase(AttackMethod.MultipleAttackRolls, true)]
        [TestCase(AttackMethod.DualFactor, true)]
        public void CampaignEdgeSpendsOnceOnTheSelectedRollAndPreservesTheDice(AttackMethod method, bool automated)
        {
            var dice = new Queue<int>(method == AttackMethod.Standard ? new[] { 1, 2 } :
                method == AttackMethod.DualFactor ? new[] { 1, 2, 5 } : new[] { 1, 2, 5, 5 });
            var (turn, roster) = Setup(method, dice.Dequeue);
            var pilot = new BattlePilot(Guid.NewGuid(), "Edge pilot", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "2", pilot: pilot);
            var target = Place(roster, Team.Enemy, Contact, "1");
            InstallEdge(turn, pilot, 1, automated);
            Start(turn, attacker, target);
            Assert.That(turn.PreviewAttack(attacker, target).Number, Is.EqualTo(4));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeAttack));
            Assert.That(turn.PendingCombatReaction.EligibleRolls, Is.EqualTo(new[] { 0 }));
            Assert.That(turn.RespondToCombatReaction(1, 1), Is.False);
            Assert.That(turn.CampaignEdgeRemaining(attacker), Is.EqualTo(1));
            if (automated) Assert.That(new AutomatedBattle(turn, 7).Step(), Is.True);
            else Assert.That(turn.RespondToCombatReaction(1, 0), Is.True);
            var result = turn.CombatResults.Single();
            var first = result.Rolls[0];
            Assert.That((first.First, first.Second, first.EdgeBonus, first.Hit), Is.EqualTo((1, 2, 1, true)));
            Assert.That(result.Checks.HasFlag(CriticalTrigger.NaturalTwelve), Is.False);
            Assert.That(result.TargetDamage, Is.EqualTo(2));
            Assert.That(turn.CampaignEdgeRemaining(attacker), Is.Zero);
            Assert.That(turn.RespondToCombatReaction(1), Is.False);
            Assert.That(dice, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CampaignEdgeRerollsActualMotiveAndCriticalResultsBeforeApplyingEither(bool useButterfly)
        {
            var critical = new Queue<int>(new[] { 5, 6, 5, 5, 3, 3, 1, 1 });
            var (turn, roster) = Setup(AttackMethod.Standard, () => 6, critical: critical.Dequeue);
            var abilities = useButterfly ? new[] { "Float Like a Butterfly" } : Array.Empty<string>();
            var pilot = new BattlePilot(Guid.NewGuid(), "Edge tanker", "", 3, abilities.Select(PilotRules.Tag));
            var attacker = Place(roster, Team.Allied, Origin, "2");
            var target = Place(roster, Team.Enemy, Contact, "1", kind: UnitKind.CombatVehicle, spa: abilities, pilot: pilot);
            InstallEdge(turn, pilot, 2);
            Start(turn, attacker, target);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            if (useButterfly)
            {
                Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.Butterfly));
                Assert.That(turn.RespondToCombatReaction(0), Is.True);
            }
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeCritical));
            if (useButterfly)
            {
                Assert.That(turn.RespondToCombatReaction(0), Is.True);
                Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.CriticalButterfly));
            }
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeMotive));
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.SkipAttack(target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(target.IsDestroyed, Is.False);
            Assert.That(target.GroundMove, Is.EqualTo(12));
            Assert.That(turn.CampaignEdgeRemaining(target), Is.EqualTo(useButterfly ? 1 : 0));
            Assert.That(critical, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SplitPatientRerollsBothTargetsBeforeDamageAndOnlyOnce(bool automated)
        {
            var dice = new Queue<int>(new[] { 1, 1, 4, 4, 4, 4, 1, 1 });
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, dice.Dequeue);
            var pilot = new BattlePilot(Guid.NewGuid(), "Patient pilot", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "2", pilot: pilot);
            var first = Place(roster, Team.Enemy, Contact, "1");
            var second = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1");
            InstallEdge(turn, pilot, 1, automated, CampaignEdgeUse.Patient);
            Start(turn, attacker, first, second);
            Assert.That(turn.DeclareSplitAttack(attacker, first, 1, second, 1), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeSplitPatient));
            Assert.That(turn.PendingCombatReaction.Rolls.Select(roll => roll.First), Is.EqualTo(new[] { 1, 4 }));
            Assert.That(turn.CombatResults, Is.Empty);
            if (automated) Assert.That(new AutomatedBattle(turn, 7).Step(), Is.True);
            else Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.CombatResults.Select(result => result.Declaration.Target), Is.EqualTo(new[] { first, second }));
            Assert.That(turn.CombatResults.Select(result => result.TargetDamage), Is.EqualTo(new[] { 1, 0 }));
            Assert.That(turn.CampaignEdgeRemaining(attacker), Is.Zero);
            Assert.That(turn.RespondToCombatReaction(1), Is.False);
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void ForwardObserverWaivesBothSpottingPenalties()
        {
            var (turn, roster) = Setup(AttackMethod.Standard, () => 4);
            var pilot = new BattlePilot(Guid.NewGuid(), "Observer", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "1", tags: new[] { "IF2" });
            var spotter = Place(roster, Team.Allied, Origin.Neighbor(HexDirection.NorthEast), "1", pilot: pilot);
            var target = Place(roster, Team.Enemy, Contact, "1");
            InstallEdge(turn, pilot, 1, false, CampaignEdgeUse.ForwardObserver);
            Start(turn, attacker, spotter, target);
            var indirect = turn.PreviewAttack(attacker, target, 0, mode: WeaponMode.Indirect, spotter: spotter);
            var direct = turn.PreviewAttack(spotter, target);
            Assert.That(turn.DeclareAttack(attacker, target, mode: WeaponMode.Indirect, spotter: spotter), Is.True);
            Assert.That(turn.PreviewAttack(spotter, target).Number, Is.EqualTo(direct.Number + 1));
            Assert.That(turn.DeclareAttack(spotter, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeObserver));
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.CombatResults.Select(result => result.TargetNumber), Is.EqualTo(new[] { indirect.Number, direct.Number }));
            Assert.That(turn.CampaignEdgeRemaining(spotter), Is.Zero);
        }

        [Test]
        public void AssassinIncreasesRearDamageBeforeRolling()
        {
            int rolled = 0;
            var (turn, roster) = Setup(AttackMethod.Standard, () => { rolled++; return 5; });
            var pilot = new BattlePilot(Guid.NewGuid(), "Assassin", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "2", pilot: pilot);
            var target = Place(roster, Team.Enemy, Contact, "1");
            InstallEdge(turn, pilot, 1, false, CampaignEdgeUse.Assassin);
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement)
            {
                if (turn.CanMove(target))
                {
                    var plan = roster.BeginMovement(target);
                    Assert.That(plan.LockDestination(), Is.True);
                    Assert.That(plan.Confirm(HexDirection.North), Is.True);
                }
                else Assert.That(turn.Hold(attacker), Is.True);
            }
            var preview = turn.PreviewAttack(attacker, target);
            Assert.That(preview.RearBonus, Is.EqualTo(1));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeAssassin));
            Assert.That(rolled, Is.Zero);
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(rolled, Is.EqualTo(2));
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.EqualTo(preview.MaximumDamage + 1));
        }

        [Test]
        public void CautiousChangesFacingBeforeEitherSideDeclares()
        {
            var (turn, roster) = Setup(AttackMethod.Standard, () => throw new AssertionException("Facing consumed a combat die."));
            var pilot = new BattlePilot(Guid.NewGuid(), "Cautious pilot", "", 3);
            var unit = Place(roster, Team.Allied, Origin, "2", pilot: pilot);
            var target = Place(roster, Team.Enemy, Contact, "1");
            InstallEdge(turn, pilot, 1, false, CampaignEdgeUse.Cautious);
            Start(turn, unit, target);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeCautious));
            Assert.That(turn.DeclareAttack(unit, target), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.False);
            Assert.That(turn.RespondToCombatReaction(1, (int)HexDirection.South), Is.True);
            Assert.That(unit.Facing, Is.EqualTo(HexDirection.South));
            Assert.That(turn.CampaignEdgeRemaining(unit), Is.Zero);
            Assert.That(turn.PendingCombatReaction, Is.Null);
        }

        [Test]
        public void ProtectorPreventsDamagingHitWithoutRerolling()
        {
            int dice = 0;
            var (turn, roster) = Setup(AttackMethod.Standard, () => { dice++; return 5; });
            var pilot = new BattlePilot(Guid.NewGuid(), "Protector", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "1");
            var target = Place(roster, Team.Enemy, Contact, "1");
            var protector = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1", pilot: pilot, size: 3);
            InstallEdge(turn, pilot, 1, false, CampaignEdgeUse.Protector);
            Start(turn, attacker, target, protector);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeProtector));
            Assert.That(turn.PendingCombatReaction.Unit, Is.SameAs(protector));
            Assert.That(turn.CombatResults, Is.Empty);
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            var result = turn.CombatResults.Single();
            Assert.That(result.Hits, Is.EqualTo(1));
            Assert.That(result.TargetDamage, Is.Zero);
            Assert.That(result.Rolls.Single().First, Is.EqualTo(5));
            Assert.That(dice, Is.EqualTo(2));
        }

        [Test]
        public void MovementEdgeExtendsGroundRouteAndCannotEndInAnOccupiedHex()
        {
            var (turn, roster) = Setup(AttackMethod.Standard, () => throw new AssertionException("Movement consumed combat dice."));
            var pilot = new BattlePilot(Guid.NewGuid(), "Fast pilot", "", 3);
            var attacker = Place(roster, Team.Allied, Origin, "1", pilot: pilot);
            var obstacle = Place(roster, Team.Enemy, Origin.Neighbor(HexDirection.North), "1");
            var destination = Origin;
            for (int step = 0; step < 7; step++) destination = destination.Neighbor(HexDirection.North);
            InstallEdge(turn, pilot, 3, false, CampaignEdgeUse.SpeedDemon, CampaignEdgeUse.Nimble);
            Assert.That(turn.RollInitiative(), Is.True);
            if (turn.ActiveTeam == Team.Enemy) Assert.That(turn.Hold(obstacle), Is.True);
            var original = roster.BeginMovement(attacker);
            Assert.That(original.IsReachable(destination), Is.False);
            Assert.That(turn.RequestMovementEdge(attacker, MovementMode.Ground), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeSpeedDemon));
            Assert.That(turn.RespondToCombatReaction(1), Is.True);
            Assert.That(turn.PendingCombatReaction.Kind, Is.EqualTo(CombatReactionKind.EdgeNimble));
            Assert.That(turn.RespondToCombatReaction(turn.PendingCombatReaction.EdgeCost), Is.True);
            Assert.That(turn.RequestMovementEdge(attacker, MovementMode.Ground), Is.False);
            Assert.That(original.Active, Is.False);
            var plan = roster.BeginMovement(attacker);
            var path = new List<Hex>();
            Assert.That(plan.Preview(destination, path), Is.True);
            Assert.That(path, Does.Contain(obstacle.Position));
            Assert.That(plan.IsReachable(obstacle.Position), Is.False);
            Assert.That(plan.LockWaypoint(destination), Is.True);
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(HexDirection.North), Is.True);
            Assert.That(attacker.Position, Is.EqualTo(destination));
        }

        private static void InstallEdge(BattleTurn turn, BattlePilot pilot, int rating, bool auto = false, params CampaignEdgeUse[] abilities)
        {
            var edge = new CampaignEdgeTrack();
            edge.Register(pilot.Id, rating, abilities, auto);
            typeof(BattleTurn).GetMethod("InstallCampaignEdge", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(turn, new object[] { edge });
        }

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

        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void MixedSwarmAttackRedirectsOnlyMissedDesignatedPoints(AttackMethod method)
        {
            var dice = new Queue<int>(method == AttackMethod.DualFactor
                ? new[] { 2, 6, 1, 6, 1, 6 } : new[] { 5, 5, 1, 1, 5, 5, 1, 1, 5, 5 });
            var (turn, roster) = Setup(method, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "4", tags: new[] { "LRM2/2/2" }, munitions: SpecialMunitions.Swarm);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var alt = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North), "1");
            var trace = new List<string>();
            turn.DetailedHistoryLogged += (_, _, detail) => trace.Add(detail);
            Start(turn, attacker, primary, alt);
            int diceBeforePreview = dice.Count;

            var preview = turn.PreviewAttack(attacker, primary, 0, mode: WeaponMode.SwarmWeapons);
            Assert.That(preview.Allocation.SpecialAmmunition, Is.EqualTo(2));
            Assert.That(preview.SwarmTargets, Is.EqualTo(1));
            Assert.That(dice.Count, Is.EqualTo(diceBeforePreview));
            Assert.That(preview.SwarmHitChanceOnMiss, Is.EqualTo(method == AttackMethod.DualFactor ? 13.0 / 18 : 33.0 / 36).Within(0.000001));
            Assert.That(turn.DeclareAttack(attacker, primary, mode: WeaponMode.SwarmWeapons), Is.True);
            turn.FinishCombatSide(Team.Allied);

            Assert.That(turn.CombatResults.Select(result => (result.Declaration.Target, result.TargetDamage)),
                Is.EqualTo(new[] { (primary, 2), (alt, 1) }));
            Assert.That(turn.CombatResults[1].Rolls.Count, Is.EqualTo(1));
            if (method == AttackMethod.DualFactor)
                Assert.That(turn.CombatResults[1].SharedPilotDie, Is.EqualTo(2));
            Assert.That(trace.Count(line => line?.Contains("only remaining candidate") == true), Is.EqualTo(1));
            Assert.That(dice, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StandardSwarmRetainsLrmPayloadAndSwarmIExcludesFriends(bool improved)
        {
            var dice = new Queue<int>(improved ? new[] { 1, 1, 5, 5 } : new[] { 1, 1, 1, 5, 5 });
            var (turn, roster) = Setup(AttackMethod.Standard, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "4", tags: new[] { "LRM2/2/2" },
                munitions: improved ? SpecialMunitions.SwarmI : SpecialMunitions.Swarm);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var friend = Place(roster, Team.Allied, Contact.Neighbor(HexDirection.North), "1");
            var enemy = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1");
            Start(turn, attacker, primary, friend, enemy);
            var mode = improved ? WeaponMode.SwarmIWeapons : WeaponMode.SwarmWeapons;
            var preview = turn.PreviewAttack(attacker, primary, 0, mode: mode);
            Assert.That(preview.MaximumDamage, Is.EqualTo(4));
            Assert.That(preview.SwarmTargets, Is.EqualTo(improved ? 1 : 2));
            Assert.That(preview.SwarmFriendlyTargets, Is.EqualTo(improved ? 0 : 1));
            Assert.That(turn.DeclareAttack(attacker, primary, mode: mode), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Select(result => (result.Declaration.Target, result.TargetDamage)),
                Is.EqualTo(new[] { (primary, 0), (improved ? enemy : friend, 2) }));
            Assert.That(dice, Is.Empty);
        }

        [TestCase(1, 1)]
        [TestCase(2, 0)]
        public void RedirectedPointsShareOneDefenseAndOneDamageGroup(int spend, int damage)
        {
            var dice = new Queue<int>(spend == 1 ? new[] { 1, 1, 1, 1, 5, 5, 5, 5 } : new[] { 1, 1, 1, 1 });
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "2", tags: new[] { "LRM2/2/2" }, munitions: SpecialMunitions.Swarm);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var alt = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North), "1", tags: new[] { "PNT2" });
            Start(turn, attacker, primary, alt);
            Assert.That(turn.DeclareAttack(attacker, primary, mode: WeaponMode.SwarmLrm), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.PendingCombatReaction?.Kind, Is.EqualTo(CombatReactionKind.PointDefense));
            Assert.That(turn.PendingCombatReaction.Unit, Is.SameAs(alt));
            Assert.That(turn.RespondToCombatReaction(spend), Is.True);
            Assert.That(turn.PendingCombatReaction, Is.Null);
            Assert.That(turn.PointDefenseRemaining(alt), Is.EqualTo(2 - spend));
            if (spend == 1)
                Assert.That(turn.CombatResults[1].Rolls.Count, Is.EqualTo(2));
            else
                Assert.That(turn.CombatResults.Count, Is.EqualTo(1));
            Assert.That(turn.CombatResults.Sum(result => result.TargetDamage), Is.EqualTo(damage));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void MissedSwarmPointTriesEachRemainingAlternateAtMostOnce()
        {
            var dice = new Queue<int>(new[] { 1, 1, 1, 1, 1, 1, 1 });
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "1", tags: new[] { "LRM1/1/1" }, munitions: SpecialMunitions.Swarm);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var alt = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North), "1");
            var other = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1");
            var far = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North).Neighbor(HexDirection.North), "1");
            Start(turn, attacker, primary, alt, other, far);

            Assert.That(turn.PreviewAttack(attacker, primary, 0, mode: WeaponMode.SwarmLrm).SwarmTargets, Is.EqualTo(2));
            turn.DeclareAttack(attacker, primary, mode: WeaponMode.SwarmLrm);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Single().TargetDamage, Is.Zero);
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void DualFactorRetryRetainsThePilotDieAcrossAlternateTargets()
        {
            var dice = new Queue<int>(new[] { 2, 1, 1, 1, 6 });
            var (turn, roster) = Setup(AttackMethod.DualFactor, dice.Dequeue);
            var attacker = Place(roster, Team.Allied, Origin, "1", tags: new[] { "LRM1/1/1" }, munitions: SpecialMunitions.SwarmI);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var first = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North), "1");
            var second = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.NorthEast), "1");
            var trace = new List<string>();
            turn.DetailedHistoryLogged += (_, _, detail) => trace.Add(detail);
            Start(turn, attacker, primary, first, second);
            turn.DeclareAttack(attacker, primary, mode: WeaponMode.SwarmILrm);
            turn.FinishCombatSide(Team.Allied);

            Assert.That(turn.CombatResults.Count, Is.EqualTo(2));
            var result = turn.CombatResults[1];
            Assert.That(result.Declaration.Target, Is.SameAs(second));
            Assert.That(result.TargetDamage, Is.EqualTo(1));
            Assert.That(result.SharedPilotDie, Is.EqualTo(2));
            Assert.That(trace.Any(line => line?.Contains("pilot 2 + point die 1") == true && line.Contains("miss")), Is.True);
            Assert.That(trace.Any(line => line?.Contains("pilot 2 + point die 6") == true && line.Contains("hit")), Is.True);
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void CoverImpactConsumesThePointBeforeItCanRedirect()
        {
            var cover = Origin.Neighbor(HexDirection.North);
            var position = cover.Neighbor(HexDirection.North);
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile("clear", 0, hex.Equals(cover) ? 1 : 0));
            var roster = new UnitRoster(map);
            var dice = new Queue<int>(new[] { 1, 1 });
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiative.Dequeue, method: AttackMethod.MultipleAttackRolls,
                combatDie: dice.Dequeue, criticalDie: () => 3);
            var attacker = Place(roster, Team.Allied, Origin, "1", tags: new[] { "LRM1/1/1" }, munitions: SpecialMunitions.Swarm);
            var target = Place(roster, Team.Enemy, position, "1");
            var alternate = Place(roster, Team.Enemy, position.Neighbor(HexDirection.NorthEast), "1");
            Start(turn, attacker, target, alternate);

            var preview = turn.PreviewAttack(attacker, target, mode: WeaponMode.SwarmLrm, overheat: 0);
            Assert.That(preview.CoverBuilding, Is.EqualTo(cover));
            Assert.That(preview.SwarmTargets, Is.GreaterThan(0));
            Assert.That(preview.Number - 2, Is.InRange(1, 2));
            Assert.That(turn.DeclareAttack(attacker, target, mode: WeaponMode.SwarmLrm), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults.Single().CoverBuildingDamage, Is.EqualTo(1));
            Assert.That(alternate.Readout.Armor, Is.EqualTo(20));
            Assert.That(dice, Is.Empty);
        }

        [Test]
        public void SwarmFullAndLrmSplitModesShareOneAmmunitionRating()
        {
            var (turn, roster) = Setup(AttackMethod.MultipleAttackRolls, () => throw new AssertionException("A preview consumed dice."));
            var attacker = Place(roster, Team.Allied, Origin, "4", tags: new[] { "LRM3/3/3" }, munitions: SpecialMunitions.Swarm);
            var primary = Place(roster, Team.Enemy, Contact, "1");
            var secondary = Place(roster, Team.Enemy, Contact.Neighbor(HexDirection.North), "1");
            Start(turn, attacker, primary, secondary);
            Assert.That(turn.TryPreviewSplitAttack(attacker,
                new BattleTurn.SplitShot(primary, 2, WeaponMode.SwarmWeapons),
                new BattleTurn.SplitShot(secondary, 2, WeaponMode.SwarmLrm), out var first, out var second), Is.True);
            Assert.That(first.Allocation.SpecialAmmunition, Is.EqualTo(2));
            Assert.That(second.Allocation.SpecialAmmunition, Is.EqualTo(1));
        }

        private static (BattleTurn, UnitRoster) Setup(AttackMethod method, Func<int> die, BattlefieldEnvironment environment = null, Func<int> critical = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0), environment));
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            return (new BattleTurn(roster, initiative.Dequeue, method: method, combatDie: die, criticalDie: critical ?? (() => 3)), roster);
        }

        private static UnitState Place(UnitRoster roster, Team team, Hex hex, string damage, string[] tags = null, string[] spa = null,
            UnitKind kind = UnitKind.BattleMech, SpecialMunitions munitions = SpecialMunitions.None, ArtilleryAmmo artillery = ArtilleryAmmo.Standard,
            BattlePilot pilot = null, int size = 2)
        {
            var profile = new UnitProfile("RX", kind, true, 0, 3, size, 2, damage, damage, damage, 2, 20, 8,
                Array.ConvertAll(tags ?? Array.Empty<string>(), tag => new AbilityTag(tag, "")),
                Array.ConvertAll(spa ?? Array.Empty<string>(), PilotRules.Tag),
                motive: kind == UnitKind.CombatVehicle ? GroundMotive.Tracked : GroundMotive.Mech);
            Assert.That(roster.TryPlace(new UnitDefinition("reaction-test", "Test Unit", 12, profile, munitions: munitions, artilleryAmmunition: artillery), team, hex,
                team == Team.Allied ? HexDirection.North : HexDirection.South, out var unit, pilot: pilot), Is.True);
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
