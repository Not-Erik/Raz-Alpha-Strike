using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class ForceGenerationTests
    {
        [TestCase(ForceScale.Scale1, 100, 150, 8, MapSize.Small, 5, 15)]
        [TestCase(ForceScale.Scale2, 200, 300, 16, MapSize.Standard, 10, 30)]
        [TestCase(ForceScale.Scale3, 300, 450, 24, MapSize.Large, 15, 45)]
        public void PresetsUseSeparateTrackAndContractValues(ForceScale scale, int track, int contract, int capacity,
            MapSize map, int baseline, int maximum)
        {
            var definition = ForceScaleDefinition.For(scale).Value;
            Assert.That(definition.TrackPv, Is.EqualTo(track));
            Assert.That(definition.ContractPv, Is.EqualTo(contract));
            Assert.That(definition.CapacityHalfUnits, Is.EqualTo(capacity));
            Assert.That(definition.DefaultMap, Is.EqualTo(map));
            Assert.That(definition.AvailableBsp(track + 4), Is.EqualTo(baseline));
            Assert.That(definition.AvailableBsp(track - 2), Is.EqualTo(baseline));
            Assert.That(definition.AvailableBsp(track - 5), Is.EqualTo(baseline + 1));
            Assert.That(definition.AvailableBsp(1), Is.EqualTo(maximum));
            Assert.That(ForceScaleDefinition.For(ForceScale.Custom), Is.Null);
        }

        [Test]
        public void WeightedCapacityUsesBothInfantryKindsAndReservesFeasibleFill()
        {
            var mech = Entry("mech", UnitKind.BattleMech, 20);
            var infantry = Entry("inf", UnitKind.ConventionalInfantry, 8);
            var armor = Entry("ba", UnitKind.BattleArmor, 9);
            var tank = Entry("tank", UnitKind.CombatVehicle, 10);
            Assert.That(new[] { mech, infantry, armor, tank }.Select(entry => entry.Traits.Capacity),
                Is.EqualTo(new[] { 2, 1, 1, 2 }));
            var entries = new[] { mech, tank, infantry, armor };
            var tight = Generate(entries, 1, 4, 5, 45, ForceComposition.CombinedArms);
            Assert.That(tight.Units.Count, Is.EqualTo(4));
            Assert.That(tight.Capacity, Is.EqualTo(5));
            Assert.That(tight.Units.Count(unit => unit.Traits.BattleMech), Is.EqualTo(1));
            Assert.That(Generate(entries, 1, 4, 5, 43, ForceComposition.CombinedArms), Is.Null);
            Assert.That(Generate(entries, 1, 4, 4, 100, ForceComposition.CombinedArms), Is.Null);
            Assert.That(Generate(entries, 1, 4, 4, 100, ForceComposition.Conventional).Units.All(unit => unit.Traits.Capacity == 1), Is.True);
        }

        [Test]
        public void CompatibleTransportsAndSpottersImproveCohesion()
        {
            var carrier = Entry("carrier", UnitKind.CombatVehicle, 15, abilities: new[] { "IT2", "IF1", "AMS" });
            var passenger = Entry("rider", UnitKind.BattleArmor, 12, abilities: new[] { "CAR1", "TAG", "SRM1/1" });
            var incompatible = Entry("heavy", UnitKind.BattleArmor, 12, abilities: new[] { "CAR3", "TAG", "SRM1/1" });
            var synergyOnly = new ForceCohesionWeights { roles = 0, movement = 0, range = 0, doctrine = 0, pv = 0 };
            double Cohesion(ForceRosterGenerator.Entry rider) => ForceCohesion.Score(
                ForceCohesion.Measure(new[] { carrier.Traits, rider.Traits }, ForcePurpose.Standard, ForceDoctrine.Flexible, 27, 30), synergyOnly);
            Assert.That(ForceCohesion.Carries(carrier.Traits, passenger.Traits), Is.True);
            Assert.That(ForceCohesion.Carries(carrier.Traits, incompatible.Traits), Is.False);
            Assert.That(Cohesion(passenger), Is.EqualTo(1));
            Assert.That(Cohesion(incompatible), Is.EqualTo(2.0 / 3).Within(1e-10));
        }

        [Test]
        public void GenerationRepeatsASeedAndVariesAcrossSeeds()
        {
            var pool = TestPool(240);
            var a = Generate(pool, 736);
            var b = Generate(pool, 736);
            Assert.That(Signature(a), Is.EqualTo(Signature(b)));
            Assert.That(a.Cohesion, Is.EqualTo(b.Cohesion));
            Assert.That(a.Cohesion, Is.InRange(0, 1));
            var seeds = Enumerable.Range(0, 24).Select(seed => Generate(pool, seed)).ToArray();
            Assert.That(seeds.Select(Signature).Distinct().Count(), Is.GreaterThanOrEqualTo(20));
            Assert.That(seeds.All(item => item.Pv <= 300 && item.Capacity <= 24 &&
                item.Units.Any(unit => unit.Traits.BattleMech) && item.Units.Any(unit => !unit.Traits.BattleMech)), Is.True);
            var veteran = ForceRosterGenerator.Generate(pool, 4, 8, 150, null, ForcePurpose.Raider, ForceExperience.Veteran,
                ForceComposition.BattleMechOnly, ForceDoctrine.Mobile, new Random(2));
            Assert.That(veteran.Skill, Is.EqualTo(3));
            Assert.That(veteran.Units.All(unit => unit.Traits.BattleMech), Is.True);
        }

        [Test]
        public void GenerationBenchmark()
        {
            var pool = TestPool(2000);
            Generate(pool, 0);
            var elapsed = new List<double>();
            var values = new List<ForceRosterGenerator.Result>();
            for (int seed = 0; seed < 40; seed++)
            {
                var timer = Stopwatch.StartNew();
                var result = Generate(pool, seed);
                elapsed.Add(timer.Elapsed.TotalMilliseconds);
                values.Add(result);
            }
            elapsed.Sort();
            double median = (elapsed[19] + elapsed[20]) / 2;
            TestContext.WriteLine(FormattableString.Invariant($"Force generation benchmark: 2,000 prevalidated variants, 40 seeds, 12 units / 300 PV / cap 12. Median {median:F2} ms, max {elapsed[^1]:F2} ms. {values.Select(Signature).Distinct().Count()} unique rosters, mean {values.Average(item => item.Pv):F1} PV, {values.Average(item => item.Capacity) / 2:F2} capacity, cohesion {values.Average(item => item.Cohesion):P1}."));
        }

        private static ForceRosterGenerator.Entry[] TestPool(int count) => Enumerable.Range(0, count)
            .Select(i => Entry("unit-" + i, i % 5 == 0 ? UnitKind.BattleArmor : i % 3 == 0 ? UnitKind.CombatVehicle : UnitKind.BattleMech,
                12 + i % 29, 6 + i % 11, i % 4 == 0 ? new[] { "TAG", "AMS" } : new[] { "IF1", "LRM1/1/1" })).ToArray();

        private static string Signature(ForceRosterGenerator.Result result) =>
            string.Join("|", result.Units.Select(item => item.Definition.Id).OrderBy(id => id, StringComparer.Ordinal));

        private static ForceRosterGenerator.Result Generate(ForceRosterGenerator.Entry[] pool, int seed, int count = 12,
            int capacity = 24, int limit = 300, ForceComposition composition = ForceComposition.CombinedArms) =>
            ForceRosterGenerator.Generate(pool, count, capacity, limit, 4, ForcePurpose.Random, ForceExperience.Regular,
                composition, ForceDoctrine.CombinedArms, new Random(seed));

        private static ForceRosterGenerator.Entry Entry(string id, UnitKind kind, int pv, int speed = 8, string[] abilities = null)
        {
            var motive = kind == UnitKind.BattleMech ? GroundMotive.Mech : kind == UnitKind.CombatVehicle ? GroundMotive.Tracked : GroundMotive.Foot;
            var profile = new UnitProfile(id, kind, true, pv, 4, 2, 1, "2", "1", "1", 0, 5, 3,
                abilities?.Select(code => new AbilityTag(code, "")).ToArray(), motive: motive);
            return new ForceRosterGenerator.Entry(new UnitDefinition(id, id, speed, profile), 1);
        }
    }
}
