using System;
using System.Diagnostics;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementUtilityAiTests
    {
        private static readonly Hex Start = Hex.FromOffset(5, 4);
        private static readonly Hex EnemyStart = Hex.FromOffset(5, 12);

        [Test]
        public void PreviewIsDeterministicAndLeavesRngAndActivationUntouched()
        {
            var (roster, turn, unit, rival) = Battle(_ => new Tile("clear", 0));
            Assert.That(turn.CanMove(rival), Is.False);
            var ai = new MovementUtilityAi(new MovementAiWeights());
            Assert.That(ai.Choose(roster, rival, MovementPersonality.Balanced, false, out _).Plan, Is.Null);
            var first = ai.Choose(roster, unit, MovementPersonality.Balanced, true, out var log);
            var second = ai.Choose(roster, unit, MovementPersonality.Balanced, false, out _);
            Assert.That(first.Plan, Is.Not.Null);
            Assert.That(second.Plan.Destination, Is.EqualTo(first.Plan.Destination));
            Assert.That(second.Plan.Mode, Is.EqualTo(first.Plan.Mode));
            Assert.That(second.Facing, Is.EqualTo(first.Facing));
            Assert.That(unit.Position, Is.EqualTo(Start));
            Assert.That(unit.HasActed, Is.False);
            Assert.That(turn.Remaining, Is.EqualTo(1));
            Assert.That(log, Does.Contain("Alternatives:").And.Contain("hazards").And.Contain(" ms"));
            Assert.That(first.Plan.Confirm(first.Facing), Is.True);
            Assert.That(first.Plan.Confirm(first.Facing), Is.False);
            Assert.That(second.Plan.Confirm(second.Facing), Is.False);
            Assert.That(turn.CanMove(rival), Is.True);
        }

        [Test]
        public void VisibilityFilterAndEmptyInformationPermitHoldWithoutMutatingEnemy()
        {
            var (roster, turn, unit, rival) = Battle(_ => new Tile("clear", 0));
            var ai = new MovementUtilityAi(new MovementAiWeights { mobility = 0 });
            Assert.That(ai.Choose(roster, unit, MovementPersonality.Defensive, true, out var log, _ => false).Plan, Is.Null);
            Assert.That(log, Does.Contain(": Hold"));
            Assert.That(turn.Hold(unit), Is.True);
            Assert.That(rival.Position, Is.EqualTo(EnemyStart));
        }

        [Test]
        public void ImpassableTerrainAndOccupancyCannotBecomeAiOrders()
        {
            var (roster, turn, unit, rival) = Battle(hex => hex.Equals(Start) || hex.Equals(EnemyStart)
                ? new Tile("clear", 0) : new Tile("water", -4), GroundMotive.Wheeled);
            var order = new MovementUtilityAi(new MovementAiWeights()).Choose(roster, unit, MovementPersonality.Aggressive, false, out _);
            if (order.Plan == null) Assert.That(turn.Hold(unit), Is.True);
            else
            {
                Assert.That(order.Plan.Destination, Is.EqualTo(Start));
                Assert.That(order.Plan.Confirm(order.Facing), Is.True);
            }
            Assert.That(unit.Position, Is.Not.EqualTo(rival.Position));
            Assert.That(turn.CanMove(rival), Is.True);
        }

        [Test]
        public void AircraftCandidatesUseAuthoritativeAltitudeAndLanding()
        {
            Tile Terrain(Hex hex) => hex.Equals(Start) || hex.Equals(EnemyStart) ? new Tile("paved", 2) : new Tile("water", -1);
            var (roster, _, unit, _) = Battle(Terrain, GroundMotive.Vtol, new BattlefieldEnvironment());
            var ai = new MovementUtilityAi(new MovementAiWeights { elevation = 100 });
            var order = ai.Choose(roster, unit, MovementPersonality.Balanced, true, out _);
            Assert.That(order.Plan, Is.Not.Null);
            Assert.That(order.Plan.IsFlight, Is.True);
            Assert.That(order.Plan.CrashLanding, Is.False);
            Assert.That(order.Plan.Confirm(order.Facing), Is.True);
            Assert.That(unit.Airborne, Is.True);
            Assert.That(unit.Altitude, Is.GreaterThan(Terrain(unit.Position).SurfaceElevation));
        }

        [Test]
        public void RoleInferenceUsesRangeMobilityAndAbilities()
        {
            Assert.That(MovementUtilityAi.InferRole(Definition("2", "2", "2")), Is.EqualTo(TacticalRole.Sniper));
            Assert.That(MovementUtilityAi.InferRole(Definition("4", "2", "0")), Is.EqualTo(TacticalRole.Brawler));
            Assert.That(MovementUtilityAi.InferRole(Definition("2", "1", "0", mv: 16)), Is.EqualTo(TacticalRole.Scout));
            Assert.That(MovementUtilityAi.InferRole(Definition("2", "1", "0", ability: "TAG")), Is.EqualTo(TacticalRole.Support));
            Assert.That(MovementUtilityAi.InferRole(Definition("2", "1", "0", ability: "IT2")), Is.EqualTo(TacticalRole.Transport));
            Assert.That(MovementUtilityAi.InferRole(Definition("2", "2", "1")), Is.EqualTo(TacticalRole.Generalist));
        }

        [TestCase(24, true)]
        [TestCase(48, true)]
        [TestCase(80, true)]
        [TestCase(80, false)]
        public void LargeMapBenchmark(int count, bool heated)
            => TestContext.WriteLine(BenchmarkMovement(count, heated));

        private static string BenchmarkMovement(int count, bool heated)
        {
            var map = BattlefieldMap.Create(MapSize.Large, hex => hex.ToOffset().Column % 7 == 0 ? new Tile("woods", 0) : new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var definition = Definition("3", "3", "2", mv: 16);
            UnitState unit = null;
            for (int column = 1; column <= count / 2; column++)
            {
                var focal = column == count / 4;
                var allied = Place(roster, definition, Team.Allied, Hex.FromOffset(column, 3), focal && heated ? HeatStage.Two : HeatStage.Cool);
                if (focal) unit = allied;
                Place(roster, definition, Team.Enemy, Hex.FromOffset(column, 13));
            }
            var turn = new BattleTurn(roster, RollSequence(), sprintingEnabled: true);
            Assert.That(turn.RollInitiative(), Is.True);
            var ai = new MovementUtilityAi(new MovementAiWeights());
            ai.Choose(roster, unit, MovementPersonality.Balanced, false, out _);
            var timings = new double[12];
            for (int i = 0; i < timings.Length; i++)
            {
                var timer = Stopwatch.StartNew();
                ai.Choose(roster, unit, MovementPersonality.Balanced, false, out _);
                timings[i] = timer.Elapsed.TotalMilliseconds;
            }
            Array.Sort(timings);
            return FormattableString.Invariant(
                $"AI movement {count} units / 816 hexes, heat workload {heated}, 12 warmed decisions: median {(timings[5] + timings[6]) / 2:F2} ms, worst {timings[^1]:F2} ms");
        }

        private static (UnitRoster Roster, BattleTurn Turn, UnitState Unit, UnitState Rival) Battle(
            Func<Hex, Tile> tile, GroundMotive motive = GroundMotive.Mech, BattlefieldEnvironment environment = null)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, tile, environment));
            var unit = Place(roster, Definition("4", "3", "1", motive: motive), Team.Allied, Start);
            var rival = Place(roster, Definition("3", "3", "2", motive: motive), Team.Enemy, EnemyStart);
            var turn = new BattleTurn(roster, RollSequence(), sprintingEnabled: true,
                combatDie: () => throw new InvalidOperationException("Planning must not consume combat RNG."));
            Assert.That(turn.RollInitiative(), Is.True);
            return (roster, turn, unit, rival);
        }

        private static Func<int> RollSequence()
        {
            int index = 0;
            int[] rolls = { 1, 1, 6, 6 };
            return () => rolls[index++ % rolls.Length];
        }

        private static UnitState Place(UnitRoster roster, UnitDefinition definition, Team team, Hex hex, HeatStage heat = HeatStage.Cool)
        {
            var profile = definition.Profile;
            Assert.That(roster.TryPlace(definition, team, hex, team == Team.Allied ? HexDirection.North : HexDirection.South,
                out var unit, snapshot: new UnitReadout(profile, profile.Armor, profile.Structure, heat)), Is.True);
            return unit;
        }

        private static UnitDefinition Definition(string shortDamage, string medium, string longDamage,
            int mv = 10, string ability = null, GroundMotive motive = GroundMotive.Mech)
        {
            var kind = motive == GroundMotive.Mech ? UnitKind.BattleMech : motive == GroundMotive.Vtol ? UnitKind.Vtol : UnitKind.CombatVehicle;
            var abilities = ability == null ? null : new[] { new AbilityTag(ability, "") };
            return new UnitDefinition("test", "AI test", mv,
                new UnitProfile("AI", kind, true, 0, 4, 2, 2, shortDamage, medium, longDamage, 0, 6, 4, abilities, motive: motive),
                jumpMove: motive == GroundMotive.Mech ? mv : 0);
        }
    }
}
