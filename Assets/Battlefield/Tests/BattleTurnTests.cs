using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class BattleTurnTests
    {
        [Test]
        public void TiesRerollAndUnequalPairsUseRemainingCounts()
        {
            var roster = NewRoster();
            var blue = Place(roster, Team.Allied, 5);
            var red = Place(roster, Team.Enemy, 2);
            var dice = new Queue<int>(new[] { 3, 3, 2, 4, 1, 2, 6, 6 });
            var turn = new BattleTurn(roster, dice.Dequeue);
            var log = new List<string>();
            turn.Logged += log.Add;
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(log[0], Does.Contain("tie"));
            Assert.That(turn.Winner, Is.EqualTo(Team.Enemy));
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Allied));
            Assert.That(turn.Remaining, Is.EqualTo(2));
            Assert.That(turn.Hold(red[0]), Is.False);
            Assert.That(turn.Hold(blue[0]), Is.True);
            Assert.That(turn.Hold(blue[0]), Is.False);
            Assert.That(turn.Hold(blue[1]), Is.True);
            Assert.That(turn.Hold(red[0]), Is.True);
            Assert.That(turn.Remaining, Is.EqualTo(3));
            for (int i = 2; i < 5; i++) Assert.That(turn.Hold(blue[i]), Is.True);
            Assert.That(turn.Hold(red[1]), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
        }

        [Test]
        public void SkipsIneligibleUnitsAndRejectsPlansOutsideTheirActivation()
        {
            var roster = NewRoster();
            var blue = Place(roster, Team.Allied, 3);
            var red = Place(roster, Team.Enemy, 1, 0)[0];
            var turn = new BattleTurn(roster, Rolls(1, 1, 6, 6), unit => unit != blue[1]);
            Assert.That(roster.BeginMovement(blue[0]), Is.Null);
            turn.RollInitiative();
            Assert.That(turn.Remaining, Is.EqualTo(2));
            Assert.That(roster.BeginMovement(blue[1]), Is.Null);
            Assert.That(roster.BeginMovement(red), Is.Null);
            var plan = roster.BeginMovement(blue[0]);
            plan.LockDestination();
            Assert.That(turn.Hold(blue[0]), Is.True);
            Assert.That(plan.Confirm(HexDirection.South), Is.False);
            Assert.That(turn.Hold(blue[2]), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
            Assert.That(roster.BeginMovement(blue[1]), Is.Null);
        }

        [Test]
        public void SidePassRespectsUnequalQuotasAndOnlySpendsThatSidesRemainingActions()
        {
            var roster = NewRoster();
            var blue = Place(roster, Team.Allied, 5);
            var red = Place(roster, Team.Enemy, 2);
            var turn = new BattleTurn(roster, Rolls(1, 1, 6, 6, 1, 1, 6, 6));
            turn.RollInitiative();
            Assert.That(turn.PassMovementSide(Team.Enemy), Is.False);
            Assert.That(turn.Hold(blue[0]), Is.True);
            Assert.That(turn.PassMovementSide(Team.Allied), Is.True);
            Assert.That(blue[0].Movement, Is.EqualTo(MovementMode.Standstill));
            Assert.That(blue[1].HasActed, Is.True);
            Assert.That(blue[2].HasActed || red[0].HasActed || red[1].HasActed, Is.False);
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Enemy));

            Assert.That(turn.Hold(red[0]), Is.True);
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Allied));
            Assert.That(turn.Remaining, Is.EqualTo(3));
            Assert.That(turn.AdvanceWithoutInput(), Is.True);
            for (int i = 2; i < blue.Length; i++) Assert.That(blue[i].HasActed, Is.True);
            Assert.That(red[1].HasActed, Is.False);
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Enemy));
            Assert.That(turn.PassMovementSide(Team.Enemy), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Allied));
            Assert.That(turn.PassMovementSide(Team.Allied), Is.False);

            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            for (int i = 0; i < 3; i++) Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.CanPassMovementSide, Is.True);
            Assert.That(turn.CanMove(blue[0]), Is.True);
            Assert.That(turn.AdvanceWithoutInput(), Is.False);
        }

        [Test]
        public void CombatResolvesBySideAndEffectsWaitForEndThenNextTurnResets()
        {
            var roster = NewRoster();
            var blue = Place(roster, Team.Allied, 1)[0];
            var red = Place(roster, Team.Enemy, 1)[0];
            var turn = new BattleTurn(roster, Rolls(1, 1, 6, 6, 6, 6, 1, 1));
            var hooks = new List<string>();
            turn.ResolveCombatSide += (team, attacks) => hooks.Add($"{team}:{attacks.Count}");
            turn.ApplyCombatEffects += () => hooks.Add("effects");
            turn.ResolveHeat += () => hooks.Add("heat");
            turn.EndTurn += () => hooks.Add("end");
            Assert.That(turn.AdvanceEnd(), Is.False);
            turn.RollInitiative();
            Assert.That(turn.RollInitiative(), Is.False);
            Assert.That(turn.DeclareAttack(blue, red), Is.False);
            turn.Hold(blue);
            turn.Hold(red);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.False);
            Assert.That(turn.DeclareAttack(blue, blue), Is.False);
            Assert.That(turn.DeclareAttack(blue, red), Is.True);
            Assert.That(turn.DeclareAttack(blue, red), Is.False);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.DeclareAttack(red, blue), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            Assert.That(hooks, Is.EqualTo(new[] { "Allied:1", "Enemy:1" }));
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(hooks, Is.EqualTo(new[] { "Allied:1", "Enemy:1", "effects", "heat", "end" }));
            Assert.That(turn.Number, Is.EqualTo(2));
            Assert.That(blue.HasActed || red.HasActed, Is.False);
            turn.RollInitiative();
            Assert.That(turn.ActiveTeam, Is.EqualTo(Team.Enemy));
            Assert.That(roster.BeginMovement(red), Is.Not.Null);
        }

        [Test]
        public void SeededInitiativeReplays()
        {
            var a = new BattleTurn(NewRoster(), 123u);
            var b = new BattleTurn(NewRoster(), 123u);
            for (int turn = 0; turn < 5; turn++)
            {
                a.RollInitiative();
                b.RollInitiative();
                Assert.That((a.AlliedRoll, a.EnemyRoll), Is.EqualTo((b.AlliedRoll, b.EnemyRoll)));
                foreach (var battle in new[] { a, b })
                {
                    battle.FinishCombatSide(battle.ActiveTeam.Value);
                    battle.FinishCombatSide(battle.ActiveTeam.Value);
                    for (int step = 0; step < 3; step++) battle.AdvanceEnd();
                }
            }
        }

        private static UnitRoster NewRoster() => new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
        private static System.Func<int> Rolls(params int[] rolls) => new Queue<int>(rolls).Dequeue;

        private static UnitState[] Place(UnitRoster roster, Team side, int count, int mv = 12)
        {
            var units = new UnitState[count];
            for (int i = 0; i < count; i++)
                Assert.That(roster.TryPlace(new UnitDefinition("fixture", "Fixture", mv,
                    new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 4, 4, 2, "1", "1", "1", 0, 1, 1)), side,
                    Hex.FromOffset(i, (int)side), side == Team.Allied ? HexDirection.North : HexDirection.South, out units[i]), Is.True);
            return units;
        }
    }
}
