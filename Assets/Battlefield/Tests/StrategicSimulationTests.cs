using System;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield.Tests
{
    public sealed partial class StrategicSimulationTests
    {
        private const int Opening = 306101;

        private static StrategicSystem World(string id, string owner, double x, params StrategicFact[] facts) => new()
        {
            Id = id, Name = id, X = x,
            Facts = new[] { Fact("faction", owner) }.Concat(facts).ToArray()
        };

        private static StrategicFact Fact(string key, string value) => new()
        {
            Key = key, Values = new[] { value }, Evidence = StrategicEvidence.Source
        };

        private static StrategicCatalog Fixture(params StrategicSystem[] systems) => new()
        {
            Systems = systems,
            Factions = new[] { new StrategicFaction { Id = "A", Name = "A" }, new StrategicFaction { Id = "B", Name = "B" } }
        };

        [Test]
        public void CalibrationDistinguishesEconomicEvidenceAndSubtractsRegularCommitments()
        {
            var atlas = Fixture(World("home", "A", 0, Fact("socioIndustrial", "B-A-F-A-F"), Fact("regularGarrisonPv", "180")),
                World("nearby", "B", 20), World("abandoned", "ABN", 40, Fact("population", "0")),
                new StrategicSystem { Id = "connector", Name = "connector", Connector = true, X = 60 });
            atlas.Factions[0].Capital = "historical name";
            atlas.Factions[0].CapitalSystemId = "home";
            atlas.Factions[0].Facts = new[] { Fact("regularReferencePv", "2700"), Fact("openingCommittedPv", "300") };
            var result = new StrategicCalibration(atlas, CampaignCalendar.FirstDay(Opening), new StrategicParameters());
            var capital = result.Systems.Single(world => world.Id == "home");
            Assert.That((capital.Garrison, capital.Hub, capital.Economy, capital.InitialRegular), Is.EqualTo((6, StrategicHub.Primary, 5, 180)));
            Assert.That(result.Systems.Single(world => world.Id == "nearby").EconomyEvidence, Is.EqualTo(StrategicEvidence.Procedural));
            Assert.That(result.Systems.Single(world => world.Id == "abandoned").Economy, Is.Zero);
            Assert.That(result.Systems.Length, Is.EqualTo(3));
            Assert.That(result.Factions.Single(faction => faction.Id == "A").OpeningReserves, Is.EqualTo(2220));
            Assert.That(StrategicCalibration.FormationPv(1, 1, 1, 1, 1), Is.EqualTo(12100));
        }

        [Test]
        public void PeacefulProductionAccumulatesWithoutGarrisonCopiesOrRepeatSettlement()
        {
            var catalog = Fixture(World("home", "A", 0, Fact("economicTier", "4")), World("opponent", "B", 20));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 141);
            var simulation = new StrategicSimulation(state, graph);
            long initial = simulation.TotalPv();
            long garrison = state.Worlds.Sum(world => world.Garrison);
            int month = CampaignCalendar.Add(Opening, 1);
            Assert.That(simulation.Advance(month), Is.True);
            Assert.That(simulation.Advance(month), Is.False);
            Assert.That(simulation.TotalPv(), Is.EqualTo(initial + 12));
            Assert.That(state.Worlds.Sum(world => world.Garrison), Is.EqualTo(garrison));
            Assert.That(state.Factions.Single(faction => faction.Id == "A").Net, Is.EqualTo(10));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShipmentUsesFourAstronomicalJumpsAndCancelsAtMostOnce(bool interrupt)
        {
            var catalog = Fixture(World("hub", "A", 0, Fact("logisticsHub", "Primary")),
                World("passage", "A", 25), World("next", "A", 50), World("last", "A", 75),
                World("destination", "A", 100, Fact("garrisonPv", "0")));
            var graph = new StrategicJumpGraph(catalog.Systems);
            // A 100-PV dispatch is intentional in this delayed-arrival fixture.
            var state = StrategicSimulation.Open(catalog, graph, Opening, 17,
                new StrategicParameters { OrdinaryReinforcementPercent = 25 });
            var sim = new StrategicSimulation(state, graph);
            var destination = state.Worlds.Single(world => world.Id == "destination");
            var route = sim.SupplyRoute("A", destination.Id);
            Assert.That(route.Jumps, Is.EqualTo(4));
            Assert.That(sim.ReinforceGarrison(destination.Id, 100), Is.EqualTo(100));
            Assert.That(state.Transit.Single().ArrivalMonth, Is.EqualTo(306102));
            Assert.That(destination.Garrison, Is.Zero);
            if (interrupt)
            {
                state.Worlds.Single(world => world.Id == "passage").Owner = "B";
                state.TerritorialRevision++;
            }
            Assert.That(sim.Advance(306102), Is.True);
            Assert.That(state.News.Count(row => row.Kind == (interrupt ? "cancel" : "arrival")), Is.EqualTo(1));
            Assert.That(destination.Regular, Is.EqualTo(interrupt ? 0 : 100));
            Assert.That(destination.SupplyCut, Is.EqualTo(interrupt));
            Assert.That(sim.Advance(306102), Is.False);
            if (interrupt)
            {
                state.Worlds.Single(world => world.Id == "passage").Owner = "A";
                state.TerritorialRevision++;
                sim.Advance(306103);
                sim.Advance(306104);
                Assert.That(destination.SupplyCut, Is.False);
                Assert.That(destination.Regular, Is.GreaterThan(0));
                Assert.That(state.News.Count(row => row.Kind == "cancel"), Is.EqualTo(1));
            }
            sim.CheckConservation();
        }

        [TestCase(110, 0)]
        [TestCase(111, 1)]
        [TestCase(125, 1)]
        [TestCase(126, 2)]
        [TestCase(150, 3)]
        [TestCase(200, 4)]
        public void CombatRatioAndDamageMinimumsRespectInclusiveBoundaries(int stronger, int modifier)
        {
            Assert.That(StrategicCombat.Advantage(stronger, 100), Is.EqualTo(modifier));
            Assert.That(StrategicCombat.Advantage(100, stronger), Is.EqualTo(-modifier));
            Assert.That(StrategicCombat.Damage(1000, 1000, 5), Is.EqualTo(50));
            Assert.That(StrategicCombat.Damage(11, 18, 13), Is.EqualTo(11));
            Assert.That(StrategicCombat.ProgressChange(200, 200, 0, 200), Is.EqualTo(2500));
        }

        [Test]
        public void BorderMobilizationLeavesHomeReserveAndMutualLossCannotCapture()
        {
            var catalog = Fixture(World("source", "A", 0, Fact("garrisonTier", "1")),
                World("destination", "B", 20, Fact("garrisonTier", "1"), Fact("garrisonPv", "21")));
            var parameters = new StrategicParameters { DisputeSupplementPercent = 0 };
            parameters.GarrisonCapacity[1] = 25;
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 3, parameters);
            var simulation = new StrategicSimulation(state, graph);
            Assert.That(simulation.SetRelationship("A", "B", StrategicRelations.BorderDispute), Is.True);
            Assert.That(simulation.StartDispute("source", "destination"), Is.True);
            Assert.That(simulation.StartDispute("source", "destination"), Is.False);
            Assert.That(state.Worlds.Single(world => world.Id == "source").Garrison, Is.EqualTo(4));
            Assert.That(state.Invasions.Single().Force, Is.EqualTo(21));
            simulation.Advance(306102);
            Assert.That(state.Worlds.Single(world => world.Id == "destination").Owner, Is.EqualTo("B"));
            Assert.That(state.News.Any(row => row.Summary == "Mutual elimination"), Is.True);
            Assert.That(state.LostPv, Is.EqualTo(42));
            simulation.CheckConservation();
        }

        [Test]
        public void IndependentWarPoolsDrawFromRemainingReserveAndReturnExactlyOnce()
        {
            var catalog = Fixture(World("source", "A", 0), World("district", "B", 20), World("other", "C", 40));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 3);
            var simulation = new StrategicSimulation(state, graph);
            Assert.That(simulation.DeclareWar("first", "A", "B"), Is.True);
            Assert.That(simulation.DeclareWar("second", "A", "C"), Is.True);
            Assert.That(state.Wars.Select(war => war.PoolA), Is.EqualTo(new long[] { 450, 225 }));
            Assert.That(simulation.EndWar("first"), Is.True);
            Assert.That(simulation.EndWar("first"), Is.False);
            Assert.That(state.Factions.Single(faction => faction.Id == "A").Reserve, Is.EqualTo(675));
            simulation.CheckConservation();
        }
        [Test]
        public void DynamicAtlasUsesCampaignTerritoryWithoutMutatingHistoricalClaims()
        {
            var catalog = Fixture(World("origin", "A", 0), World("target", "B", 20));
            var atlas = new StrategicAtlas(catalog);
            var opening = StrategicSimulation.Open(catalog, new StrategicJumpGraph(catalog.Systems), Opening, 116);
            var worlds = opening.Worlds.ToDictionary(world => world.Id);
            worlds["target"].Owner = "A";
            worlds["target"].Claimants = new[] { "A" };
            var dynamic = atlas.Snapshot(30610101, worlds);
            Assert.That(dynamic.Ownership["target"].Owners, Is.EqualTo(new[] { "A" }));
            Assert.That(atlas.Snapshot(30610101).Ownership["target"].Owners, Is.EqualTo(new[] { "B" }));
            Assert.That(atlas.Snapshot(30610201, worlds, dynamic).Territory, Is.SameAs(dynamic.Territory));
        }

        [Test]
        public void TrackReceiptsDeductOnlyOpposingForceAndClampMonthlyAdvantage()
        {
            var catalog = Fixture(World("origin", "A", 0), World("target", "B", 20));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 713);
            var sim = new StrategicSimulation(state, graph);
            sim.SetRelationship("A", "B", StrategicRelations.BorderDispute);
            Assert.That(sim.StartDispute("origin", "target"), Is.True);
            var operation = state.Invasions.Single();
            long own = operation.Force;
            long target = state.Worlds.Single(world => world.Id == "target").Garrison;
            Assert.That(sim.SettleTrack("track1", operation.Id, true, 1, 25), Is.True);
            Assert.That(sim.SettleTrack("track1", operation.Id, true, 1, 25), Is.False);
            Assert.That(sim.SettleTrack("track2", operation.Id, true, 1, 0), Is.True);
            Assert.That(operation.Force, Is.EqualTo(own));
            Assert.That(state.LostPv, Is.EqualTo(25));
            int ratio = StrategicCombat.Advantage(own, target - 25);
            sim.Advance(306102);
            Assert.That(operation.AttackerModifier, Is.EqualTo(ratio + 1));
            sim.CheckConservation();
        }

        [Test]
        public void HistoricalBootstrapRestoresWarAndPeacePreservesDivergentOwnership()
        {
            var catalog = Fixture(World("home", "A", 0), World("border", "B", 25), World("taken", "B", 42));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 6192);
            var sim = new StrategicSimulation(state, graph);
            sim.InitializeHistory(catalog, new[]
            {
                new StrategicHistoricalEvent { Id = "start", Kind = StrategicEventKind.War, Date = 30600101,
                    Label = "War", War = "history", A = "A", B = "B" },
                new StrategicHistoricalEvent { Id = "end", Kind = StrategicEventKind.Peace, Date = 30610201,
                    Label = "Peace", War = "history" },
                new StrategicHistoricalEvent { Id = "split", Kind = StrategicEventKind.Partition, Date = 30610301,
                    Label = "Split", A = "B", B = "A", Systems = new[] { "border", "taken" } }
            });
            Assert.That(state.Wars.Single().Id, Is.EqualTo("history"));
            state.Worlds.Single(world => world.Id == "taken").Owner = null;
            sim.Advance(306102);
            Assert.That(state.Wars, Is.Empty);
            sim.Advance(306103);
            Assert.That(state.Worlds.Single(world => world.Id == "border").Owner, Is.EqualTo("A"));
            Assert.That(state.Worlds.Single(world => world.Id == "taken").Owner, Is.Null);
            Assert.That(sim.Advance(306103), Is.False);
            Assert.That(state.AppliedHistory, Has.Count.EqualTo(3));
            sim.CheckConservation();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CivilDeploymentsRequireDocumentedPresenceAndDoNotCreateSupply(bool divergent)
        {
            var catalog = Fixture(World("home-a", "A", 0), World("post-a", "A", 12, Fact("garrisonTier", "6")),
                World("home-b", "B", 100), World("post-b", "B", 112, Fact("garrisonTier", "6")));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 91);
            var sim = new StrategicSimulation(state, graph);
            if (divergent) state.Worlds.Single(row => row.Id == "post-b").Owner = null;
            sim.InitializeHistory(catalog, new[]
            {
                new StrategicHistoricalEvent { Id = "war", Label = "Civil war", Kind = StrategicEventKind.War,
                    War = "civil", A = "A", B = "B", Date = 30610201 },
                Deployment("at-a", "B", "A", "post-a"),
                Deployment("at-b", "A", "B", "post-b"),
                new StrategicHistoricalEvent { Id = "peace", Label = "Peace", Kind = StrategicEventKind.Peace,
                    War = "civil", Date = 30610301 }
            });
            sim.Advance(306102);
            Assert.That(state.Invasions.Select(row => row.Attacker), Is.EquivalentTo(divergent ? new[] { "B" } : new[] { "A", "B" }));
            Assert.That(state.Invasions.All(row => row.Staging == row.Target && row.SupplyCut), Is.True);
            Assert.That(state.Transit.Where(row => row.Operation != null), Is.Empty);
            Assert.That(sim.SupplyRoute("A", "post-b"), Is.Null);
            Assert.That(sim.SupplyRoute("B", "post-a"), Is.Null);
            Assert.That(state.Worlds.Single(row => row.Id == "post-a").Owner, Is.EqualTo("A"));
            Assert.That(sim.Advance(306102), Is.False);
            sim.Advance(306103);
            Assert.That(state.Wars, Is.Empty);
            Assert.That(state.Invasions, Is.Empty);
            sim.CheckConservation();

            static StrategicHistoricalEvent Deployment(string id, string side, string opponent, string site) => new()
            {
                Id = id, Label = "Stationed regular formation", Kind = StrategicEventKind.Deployment,
                War = "civil", A = side, B = opponent, Site = site, Date = 30610202, DeploymentRegiments = 1
            };
        }

        [TestCase("A")]
        [TestCase("B")]
        public void EitherWarParticipantCanUseConnectorFrontiers(string offensiveSide)
        {
            var catalog = Fixture(World("hub-a", "A", 0, Fact("logisticsHub", "Primary")),
                new StrategicSystem { Id = "connector", Name = "connector", X = 25, Connector = true },
                World("hub-b", "B", 50, Fact("logisticsHub", "Primary")));
            var initiator = catalog.Factions.Single(row => row.Id == offensiveSide);
            initiator.Facts = new[] { Fact("regularReferencePv", "6000") };
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 91);
            var sim = new StrategicSimulation(state, graph);
            Assert.That(sim.DeclareWar("war", "A", "B"), Is.True);
            sim.Advance(306102);
            var invasion = state.Invasions.Single();
            Assert.That(invasion.Attacker, Is.EqualTo(offensiveSide));
            Assert.That(sim.SupplyRoute(offensiveSide, invasion.Target).Jumps, Is.EqualTo(2));
            sim.CheckConservation();
        }

        [Test]
        public void HistoricalScheduleUpgradeAddsFutureEventsWithoutReplayingThePast()
        {
            var catalog = Fixture(World("home", "A", 0), World("target", "B", 25));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var state = StrategicSimulation.Open(catalog, graph, Opening, 91);
            var sim = new StrategicSimulation(state, graph);
            var authored = new StrategicHistoricalEvent { Id = "authored", Label = "Custom date", Kind = StrategicEventKind.Record, Date = 30610301 };
            state.Timeline = new[] { authored };
            var past = new StrategicHistoricalEvent { Id = "past", Label = "Past war", Kind = StrategicEventKind.War,
                A = "A", B = "B", War = "past", Date = 30600101 };
            var future = new StrategicHistoricalEvent { Id = "future", Label = "Future war", Kind = StrategicEventKind.War,
                A = "A", B = "B", War = "future", Date = 30610201 };
            sim.UpgradeHistoricalSchedule(new[] { past, future, new StrategicHistoricalEvent { Id = "authored", Date = 30610201,
                Label = "Base entry", Kind = StrategicEventKind.Record } });
            sim.UpgradeHistoricalSchedule(new[] { past, future });
            Assert.That(state.Timeline.Single(item => item.Id == "authored"), Is.SameAs(authored));
            Assert.That(state.AppliedHistory, Is.EqualTo(new[] { "past" }));
            sim.Advance(306102);
            Assert.That(state.Wars.Single().Id, Is.EqualTo("future"));
            sim.CheckConservation();
        }

        [Test]
        public void ADisputeCapsDefensiveReplacementWithoutChangingTheOrdinaryCap()
        {
            var catalog = Fixture(World("origin", "A", 0, Fact("logisticsHub", "Primary")),
                World("target", "B", 20, Fact("logisticsHub", "Primary")));
            var graph = new StrategicJumpGraph(catalog.Systems);
            var rules = new StrategicParameters { DisputeThresholds = new int[5] };
            var state = StrategicSimulation.Open(catalog, graph, Opening, 123, rules);
            var sim = new StrategicSimulation(state, graph);
            sim.SetRelationship("A", "B", StrategicRelations.BorderDispute);
            Assert.That(sim.StartDispute("origin", "target"), Is.True);
            sim.Advance(306102);
            var defender = state.Worlds.Single(row => row.Id == "target");
            Assert.That(defender.GarrisonDispatch, Is.GreaterThan(0).And.LessThanOrEqualTo(defender.Capacity * 8 / 100));
            Assert.That(rules.OrdinaryReinforcementPercent, Is.EqualTo(12));
            sim.CheckConservation();
        }

    }
}
