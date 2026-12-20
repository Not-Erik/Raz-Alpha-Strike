using System;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignCalendarTests
    {
        private static CampaignState Fixture() => new()
        {
            Id = new Guid("1a4398c6-d84e-481f-a817-71008ae646e2"), Month = 306112,
            CompanyName = "Test company", LocationSystemId = "s0", Treasury = 10_000_000, RandomState = 12345
        };

        [Test]
        public void PreviewIsPureAndCompletesParallelActivitiesInStableOrder()
        {
            var state = Fixture();
            state.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "upkeep", Label = "Upkeep", FirstMonth = 306201, Amount = -600_000 },
                new CampaignMonthlyEntry { Id = "pay", Label = "Base pay", FirstMonth = 306201, LastMonth = 306201, Amount = 5_000_000 }
            };
            state.Activities = new[]
            {
                new CampaignActivity { Id = "workshop", Label = "Repair unit", DueMonth = 306201, Kind = CampaignActivityKind.Repair },
                new CampaignActivity { Id = "market", Label = "Refresh market", DueMonth = 306201, RepeatMonths = 1, Kind = CampaignActivityKind.MarketRefresh },
                new CampaignActivity { Id = "contract", Label = "Advance contract", DueMonth = 306201, Kind = CampaignActivityKind.ContractProgress },
                new CampaignActivity { Id = "recovery", Label = "Pilot recovery", DueMonth = 306202, Kind = CampaignActivityKind.Recovery }
            };
            var rule = new FixtureRule("z");
            var calendar = new CampaignCalendarEngine(new ICampaignMonthlyRule[] { rule, new FixtureRule("a") });
            var first = calendar.PreviewAdvance(state);
            var second = calendar.PreviewAdvance(state);
            Assert.That(first.ToMonth, Is.EqualTo(306201));
            Assert.That(first.Income, Is.EqualTo(5_000_000));
            Assert.That(first.Expenses, Is.EqualTo(600_000));
            Assert.That(first.ProjectedBalance, Is.EqualTo(14_400_000));
            Assert.That(first.Events.Where(e => e.Kind == CampaignEventKind.ActivityCompleted).Select(e => e.Label),
                Is.EqualTo(new[] { "Advance contract", "Refresh market", "Repair unit" }));
            Assert.That(first.Events.Where(e => e.Kind == CampaignEventKind.Roll).Select(e => e.Label), Is.EqualTo(new[] { "a", "z" }));
            Assert.That(second.Events, Is.EqualTo(first.Events));
            Assert.That(state.Treasury, Is.EqualTo(10_000_000));
            Assert.That(state.RandomState, Is.EqualTo(12345u));
            Assert.That(state.History, Is.Empty);
            Assert.That(state.Activities.Select(row => row.DueMonth), Is.EqualTo(new[] { 306201, 306201, 306201, 306202 }));
            rule.Context.SetExtension("after-preview", 1, "unused");
            Assert.That(first.Events, Is.EqualTo(second.Events));
        }

        [Test]
        public void UnresolvedTracksAndInsufficientFundsBlockWithoutChangingState()
        {
            var state = Fixture();
            state.PendingActions = new[]
            {
                new CampaignPendingAction { Id = "track-a", Label = "First battle" },
                new CampaignPendingAction { Id = "track-b", Label = "Second battle" }
            };
            state.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "unfunded", Label = "Upkeep", FirstMonth = 306201, Amount = -11_000_000 }
            };
            var attempt = new CampaignCalendarEngine().PreviewAdvance(state);
            Assert.That(attempt.CanConfirm, Is.False);
            Assert.That(attempt.Blockers, Has.Count.EqualTo(3));
            Assert.That(attempt.ProjectedBalance, Is.EqualTo(-1_000_000));
            Assert.That(state.Month, Is.EqualTo(306112));
            Assert.That(state.Treasury, Is.EqualTo(10_000_000));
        }

        [Test]
        public void DuplicateEffectKeyAndIntegerOverflowAbortProjection()
        {
            var state = Fixture();
            Assert.Throws<ArgumentException>(() =>
                new CampaignCalendarEngine(new[] { new FixtureRule("duplicate", duplicate: true) }).PreviewAdvance(state));
            state.Treasury = long.MaxValue;
            state.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "pay", Label = "Income", FirstMonth = state.Month, Amount = 1 }
            };
            Assert.Throws<OverflowException>(() => new CampaignCalendarEngine().PreviewAdvance(state));
            Assert.That(state.Revision, Is.Zero);
            Assert.That(state.History, Is.Empty);
        }

        [TestCase(3, 1, 2_000_000L, 0)]
        [TestCase(4, 3, 7_500_000L, 1)]
        [TestCase(8, 2, 9_000_000L, 2)]
        public void TravelUsesCoordinatesScaleAndFloorMonths(int jumps, int scale, long cost, int months)
        {
            var state = Fixture();
            var engine = new CampaignCalendarEngine();
            var graph = new StrategicJumpGraph(Enumerable.Range(0, jumps + 1).Select(index => new StrategicSystem
            {
                Id = "s" + index, Name = "System " + index, X = 25 * index,
                Q = 0, R = 0, Connector = index == 1
            }));
            var preview = engine.PreviewTravel(state, graph, "s" + jumps, scale);
            Assert.That(preview.CanConfirm, Is.True);
            Assert.That(preview.Expenses, Is.EqualTo(cost));
            Assert.That(preview.ToMonth, Is.EqualTo(state.Month));
            if (months == 0)
            {
                Assert.That(preview.ProjectedTravel, Is.Null);
                Assert.That(preview.ProjectedLocation, Is.EqualTo("s" + jumps));
            }
            else
            {
                var trip = preview.ProjectedTravel.Value;
                Assert.That(trip.Route, Has.Length.EqualTo(jumps + 1));
                Assert.That(trip.ArrivalMonth, Is.EqualTo(306200 + months));
                Assert.That(preview.ProjectedLocation, Is.EqualTo("s0"));
                trip.Route[0] = "changed";
                Assert.That(preview.ProjectedTravel.Value.Route[0], Is.EqualTo("s0"));
            }
            Assert.That(engine.PreviewTravel(state, graph, "s0", scale).Expenses, Is.Zero);
            Assert.That(engine.PreviewTravel(state, graph, "s1", scale).CanConfirm, Is.False);
        }

        [Test]
        public void StrategicHistoryAndRangeCanBlockATrip()
        {
            var state = Fixture();
            var hidden = new StrategicSystem
            {
                Id = "s1", Name = "Hidden", X = 20,
                Facts = new[]
                {
                    new StrategicFact { Date = 0, Key = "faction", Values = new[] { "UND" } }
                }
            };
            var origin = new StrategicSystem { Id = "s0", Name = "Origin" };
            var far = new StrategicSystem { Id = "s2", Name = "Far", X = 36 };
            var graph = new StrategicJumpGraph(new[] { origin, hidden, far });
            var engine = new CampaignCalendarEngine();
            Assert.That(engine.PreviewTravel(state, graph, "s2", 1).CanConfirm, Is.False);
            var oversize = new StrategicJumpGraph(new[] { origin, far }, 40);
            Assert.That(engine.PreviewTravel(state, oversize, "s2", 1).CanConfirm, Is.False);
        }

        private sealed class FixtureRule : ICampaignMonthlyRule
        {
            public string Id { get; }
            private readonly bool duplicate;
            public CampaignMonthContext Context { get; private set; }

            internal FixtureRule(string id, bool duplicate = false) => (Id, this.duplicate) = (id, duplicate);

            public void Project(CampaignMonthContext month)
            {
                Context = month;
                int roll = month.Roll("test", Id, 6);
                month.SetExtension("state", 1, roll.ToString());
                if (duplicate) month.Record("test", "Should be rejected");
            }
        }
    }
}
