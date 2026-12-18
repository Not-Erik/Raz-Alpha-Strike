using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class PilotAbilityTests
    {
        private static readonly Hex Origin = Hex.FromOffset(5, 6);
        private static readonly Hex Adjacent = Origin.Neighbor(HexDirection.North);

        [Test]
        public void LoadoutsEnforcePrintedTrainingCostsAndUnitEligibility()
        {
            var regular = Profile(4, "Human TRO");
            Assert.That(regular.PilotTraining.Cost, Is.EqualTo(1));
            Assert.That(regular.PilotTraining.ActiveAbilities, Is.EqualTo(PilotAbility.HumanTro));
            Assert.That(Profile(4, "Sniper").PilotTraining.Restriction, Does.Contain("2 points"));
            Assert.That(Profile(5, "Hopper").PilotTraining.ActiveAbilities, Is.EqualTo(PilotAbility.None));
            Assert.That(Profile(3, "Dodge", "Melee Master").PilotTraining.Cost, Is.EqualTo(4));
            Assert.That(Profile(3, "Dodge", "Dodge").PilotTraining.Restriction, Does.Contain("twice"));
            Assert.That(Profile(1, "Swordsman").PilotTraining.Restriction, Does.Contain("compatible"));
            Assert.That(Profile(1, kind: UnitKind.CombatVehicle, abilities: new[] { "Jumping Jack" })
                .PilotTraining.Restriction, Does.Contain("compatible"));
        }

        [TestCase(true, 12, 19, 1)]
        [TestCase(false, 10, 15, 2)]
        public void JumpingJackAndSpeedDemonRespectTheRuleSwitch(bool enabled, int ground, int sprint, int jumping)
        {
            var (roster, turn) = Battle(enabled: enabled);
            var client = Place(roster, Profile(3, "Jumping Jack", "Speed Demon"), Team.Allied, Origin, jump: 8);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent.Neighbor(HexDirection.North));
            turn.RollInitiative();
            Assert.That(client.GroundMove, Is.EqualTo(ground));
            Assert.That(client.GroundTmm, Is.EqualTo(2));
            Assert.That(roster.BeginMovement(client, MovementMode.Sprint).Remaining, Is.EqualTo(sprint));
            var route = roster.BeginMovement(client, MovementMode.Jump);
            Assert.That(route.Remaining, Is.EqualTo(8));
            Assert.That(route.LockWaypoint(Adjacent), Is.True);
            Assert.That(route.LockDestination(), Is.True);
            Assert.That(route.Confirm(HexDirection.North), Is.True);
            Assert.That(turn.Hold(target), Is.True);
            Assert.That(turn.PreviewAttack(client, target).Attacker, Is.EqualTo(jumping));
        }

        [TestCase(true, 8, 10)]
        [TestCase(false, 6, 5)]
        public void FootCavalryAndHopperChangeActualMovementWithoutErasingCriticalHistory(bool enabled, int foot, int hopper)
        {
            var (roster, _) = Battle(enabled: enabled);
            var infantry = Place(roster, Profile(4, kind: UnitKind.ConventionalInfantry,
                abilities: new[] { "Foot Cavalry" }), Team.Allied, Origin, move: 6);
            var pilot = Profile(4, "Hopper");
            var mech = Place(roster, pilot, Team.Enemy, Adjacent,
                snapshot: new UnitReadout(pilot, pilot.Armor, pilot.Structure, movement: 1));
            Assert.That(infantry.GroundMove, Is.EqualTo(foot));
            Assert.That(mech.GroundMove, Is.EqualTo(hopper));
            Assert.That(mech.Readout.Received(CriticalKind.Movement), Is.EqualTo(1));
        }

        [TestCase(true, 2)]
        [TestCase(false, 4)]
        public void ManeuveringAceUsesTheAuthoritativeWoodsCost(bool enabled, int step)
        {
            var (roster, turn) = Battle(enabled: enabled, tiles: hex => new Tile(hex.Equals(Adjacent) ? "woods" : "clear", 0));
            var source = Place(roster, Profile(4, "Maneuvering Ace"), Team.Allied, Origin);
            Place(roster, Profile(4), Team.Enemy, Adjacent.Neighbor(HexDirection.North));
            turn.RollInitiative();
            var plan = roster.BeginMovement(source);
            Assert.That(plan.LockWaypoint(Adjacent), Is.True);
            Assert.That(plan.Remaining, Is.EqualTo(source.GroundMove - step));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SwordsmanTradesBonusDamageForACriticalWithDodgeAndSpecialist(bool critical)
        {
            var (roster, turn) = Battle();
            var sword = Place(roster, Profile(3, new[] { "Swordsman", "Melee Specialist" }, new[] { "MEL" }), Team.Allied, Origin);
            var target = Place(roster, Profile(4, "Dodge"), Team.Enemy, Adjacent);
            HoldAll(turn, sword, target);
            Assert.That(turn.PreviewMelee(sword, target, out var preview, critical), Is.True);
            Assert.That(preview.SwordsmanAvailable, Is.True);
            Assert.That(preview.Number, Is.EqualTo(3));
            Assert.That(preview.TargetDamage, Is.EqualTo(critical ? 3 : 4));
            Assert.That(turn.DeclareMelee(sword, target, critical), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults[0].Checks.HasFlag(CriticalTrigger.Swordsman), Is.EqualTo(critical));
        }

        [TestCase(AttackMethod.Standard)]
        [TestCase(AttackMethod.MultipleAttackRolls)]
        [TestCase(AttackMethod.DualFactor)]
        public void HumanTroPreviewsWithoutSpendingAndSpendsAtDeclaration(AttackMethod method)
        {
            var (roster, turn) = Battle(method: method);
            var source = Place(roster, Profile(4, "Human TRO"), Team.Allied, Origin);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent);
            HoldAll(turn, source, target);
            Assert.That(turn.PreviewAttack(source, target, 0, humanTro: true).HumanTro, Is.True);
            Assert.That(source.HumanTroSpent, Is.False);
            Assert.That(turn.DeclareAttack(source, target, humanTro: true), Is.True);
            Assert.That(source.HumanTroSpent, Is.True);
            Assert.That(turn.DeclareAttack(source, target, humanTro: true), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.CombatResults[0].Checks.HasFlag(CriticalTrigger.HumanTro), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            while (turn.Phase == TurnPhase.End) turn.AdvanceEnd();
            Assert.That(source.HumanTroSpent, Is.True);
        }

        [TestCase(AttackMethod.Standard, "Marksman", 2, true)]
        [TestCase(AttackMethod.MultipleAttackRolls, "Marksman", 2, true)]
        [TestCase(AttackMethod.DualFactor, "Sharpshooter", 4, true)]
        public void AimedFireUsesFirstRollAndPreservesMethodDamage(AttackMethod method, string ability, int damage, bool critical)
        {
            var (roster, turn) = Battle(method: method, combatDie: () => 4);
            var attacker = Place(roster, Profile(2, ability), Team.Allied, Origin);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent);
            HoldAll(turn, attacker, target);
            Assert.That(turn.PreviewAttack(attacker, target).Outcome(method).MaximumDamage, Is.EqualTo(damage));
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var result = turn.CombatResults[0];
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            Assert.That(result.Checks.HasFlag(CriticalTrigger.AimedFire), Is.EqualTo(critical));
        }

        [Test]
        public void LaterMarPointsCannotTriggerTheAimedFireCritical()
        {
            var dice = new Queue<int>(new[] { 2, 2, 6, 6 });
            var (roster, turn) = Battle(method: AttackMethod.MultipleAttackRolls, combatDie: dice.Dequeue);
            var source = Place(roster, Profile(4, "Marksman"), Team.Allied, Origin);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent);
            HoldAll(turn, source, target);
            Assert.That(turn.DeclareAttack(source, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            var checks = turn.CombatResults[0].Checks;
            Assert.That(checks.HasFlag(CriticalTrigger.NaturalTwelve), Is.True);
            Assert.That(checks.HasFlag(CriticalTrigger.AimedFire), Is.False);
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void MultiTaskerRemovesOnlyTheMarSecondaryPenalty(bool enabled, int penalty)
        {
            var (roster, turn) = Battle(enabled: enabled, method: AttackMethod.MultipleAttackRolls);
            var attacker = Place(roster, Profile(4, "Multi-Tasker"), Team.Allied, Origin);
            var primary = Place(roster, Profile(4), Team.Enemy, Adjacent);
            var secondary = Place(roster, Profile(4), Team.Enemy, Adjacent.Neighbor(HexDirection.North));
            HoldAll(turn, attacker, primary, secondary);
            Assert.That(turn.DeclareSplitAttack(attacker, primary, 2, secondary, 2), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[1].Declaration.Weapon.Secondary, Is.EqualTo(penalty));
            Assert.That(turn.CombatResults[1].TargetDamage, Is.EqualTo(2));
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void ForwardObserverRemovesTheLaterSpotterFiringPenalty(bool enabled, int penalty)
        {
            var (roster, turn) = Battle(enabled: enabled);
            var shooter = Place(roster, Profile(4, Array.Empty<string>(), new[] { "IF2" }), Team.Allied, Origin);
            var spotter = Place(roster, Profile(4, "Forward Observer"), Team.Allied, Adjacent);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent.Neighbor(HexDirection.North));
            HoldAll(turn, shooter, spotter, target);
            var before = turn.PreviewAttack(shooter, target, 0, mode: WeaponMode.Indirect);
            Assert.That(before.Spotter, Is.SameAs(spotter));
            Assert.That(turn.DeclareAttack(shooter, target, mode: WeaponMode.Indirect), Is.True);
            Assert.That(turn.DeclareAttack(spotter, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.CombatResults[0].TargetNumber, Is.EqualTo(before.Number + penalty));
        }

        [Test]
        public void ObliqueAttackerRetainsTheIfProfileWhenNoFriendlyUnitCanSpot()
        {
            var (roster, turn) = Battle(tiles: hex => new Tile("clear", hex.Equals(Adjacent) ? 4 : 0));
            var source = Place(roster, Profile(4, new[] { "Oblique Attacker" }, new[] { "IF2" }), Team.Allied, Origin);
            var target = Place(roster, Profile(4), Team.Enemy, Adjacent.Neighbor(HexDirection.North));
            HoldAll(turn, source, target);
            Assert.That(turn.PreviewAttack(source, target).Legal, Is.False);
            var indirect = turn.PreviewAttack(source, target, 0, mode: WeaponMode.Indirect);
            Assert.That(indirect.Legal, Is.True, indirect.Reason);
            Assert.That(indirect.Spotter, Is.Null);
            Assert.That(indirect.IndirectModifier, Is.EqualTo(2));
            Assert.That(indirect.MaximumDamage, Is.EqualTo(2));
        }

        [Test]
        public void RangeMasterAndSniperUseThePrintedCombinedTableAndSandblasterAddsDamage()
        {
            var (roster, turn) = Battle();
            var source = Place(roster, Profile(1, "Sniper", "Range Master (Long)"), Team.Allied, Hex.FromOffset(3, 1));
            var second = Place(roster, Profile(4, new[] { "Sandblaster" }, new[] { "AC2/2/0" }), Team.Allied, Origin);
            var far = Place(roster, Profile(4), Team.Enemy, Hex.FromOffset(3, 15));
            var close = Place(roster, Profile(4), Team.Enemy, Adjacent);
            HoldAll(turn, source, second, far, close);
            Assert.That(turn.PreviewAttack(source, far).DistanceModifier, Is.Zero);
            var shot = turn.PreviewAttack(second, close);
            Assert.That(shot.PilotDamageBonus, Is.EqualTo(2));
            Assert.That(shot.MaximumDamage, Is.EqualTo(6));
            Assert.That(turn.PreviewAttack(second, close, 0, mode: WeaponMode.Autocannon).PilotDamageBonus, Is.Zero);
        }

        private static UnitProfile Profile(int skill, params string[] abilities) => Profile(skill, abilities, null);

        private static UnitProfile Profile(int skill, string[] abilities, string[] specials = null, UnitKind kind = UnitKind.BattleMech)
        {
            var motive = kind == UnitKind.CombatVehicle ? GroundMotive.Tracked :
                kind == UnitKind.ConventionalInfantry ? GroundMotive.Foot : GroundMotive.Mech;
            return new UnitProfile("SPA-TEST", kind, true, 0, skill, 2, 2, "4", "4", "4", 0, 20, 10,
                specials == null ? null : Array.ConvertAll(specials, code => new AbilityTag(code, "")),
                Array.ConvertAll(abilities, PilotRules.Tag), motive);
        }

        private static (UnitRoster, BattleTurn) Battle(bool enabled = true, AttackMethod method = AttackMethod.Standard,
            Func<Hex, Tile> tiles = null, Func<int> combatDie = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, tiles ?? (_ => new Tile("clear", 0))));
            int index = 0;
            int[] initiative = { 1, 1, 6, 6 };
            return (roster, new BattleTurn(roster, () => initiative[index++ % initiative.Length],
                sprintingEnabled: true, method: method, combatDie: combatDie ?? (() => 5), criticalDie: () => 3, pilotAbilities: enabled));
        }

        private static UnitState Place(UnitRoster roster, UnitProfile profile, Team team, Hex position,
            int move = 10, int jump = 0, UnitReadout? snapshot = null)
        {
            var definition = new UnitDefinition("test", "Pilot", move, profile, jumpMove: jump);
            Assert.That(roster.TryPlace(definition, team, position, team == Team.Allied ? HexDirection.North : HexDirection.South,
                out var unit, snapshot), Is.True);
            return unit;
        }

        private static void HoldAll(BattleTurn turn, params UnitState[] units)
        {
            Assert.That(turn.RollInitiative(), Is.True);
            while (turn.Phase == TurnPhase.Movement)
                Assert.That(turn.Hold(Array.Find(units, turn.CanMove)), Is.True);
        }
    }
}
