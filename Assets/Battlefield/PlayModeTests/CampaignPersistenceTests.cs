using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignPersistenceTests
    {
        private string directory;
        private CampaignFileStore store;
        private CampaignState initial;
        private string PathForSave => Path.Combine(directory, $"campaign-{initial.Id:N}.json");

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "AlphaStrike-Campaign-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(directory);
            var pilot = new CampaignPilot
            {
                Id = Guid.NewGuid(), Name = "Vale", Callsign = "Slate", FactionBornId = "faction:birth",
                AllegianceFactionId = "faction:current", Skill = 4, Appearance = "appearance-fixture"
            };
            initial = new CampaignState
            {
                Id = Guid.NewGuid(), CompanyName = "Test unit", Month = 305012, RandomState = 88,
                Treasury = 30_000_000, LocationSystemId = "start", CommanderId = pilot.Id,
                Pilots = new[] { pilot },
                Units = new[] { new CampaignUnit { Id = Guid.NewGuid(), PilotId = pilot.Id, VariantId = "mekbay:unit" } },
                FactionReputation = new[] { new CampaignFactionStanding { FactionId = "faction:current", Reputation = 1 } },
                Extensions = new[] { new CampaignExtension { Id = "loans/future", Version = 1, Payload = "preserved" } }
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void ConfirmationAndResumedArrivalPostMoneyExactlyOnce()
        {
            initial.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "pay", Label = "Income", FirstMonth = 305101, Amount = 5_000_000 }
            };
            initial.Activities = new[]
            {
                new CampaignActivity { Id = "heal", Label = "Recovery", DueMonth = 305101, Kind = CampaignActivityKind.Recovery }
            };
            store.Create(initial);
            var first = new CampaignSession(store, initial.Id);
            var second = new CampaignSession(new CampaignFileStore(directory), initial.Id);
            var graph = new StrategicJumpGraph(Enumerable.Range(0, 5).Select(i => new StrategicSystem
            {
                Id = i == 0 ? "start" : "s" + i, Name = "System " + i, X = i * 25, Connector = i == 2
            }));
            var booking = first.PreviewTravel(graph, "s4", 2);
            Assert.That(first.Confirm(booking), Is.True);
            Assert.That(first.Confirm(booking), Is.False);
            Assert.That(second.Confirm(second.PreviewAdvance()), Is.False);
            Assert.That(first.Snapshot().Treasury, Is.EqualTo(25_000_000));
            Assert.That(first.PreviewTravel(graph, "s3", 2).CanConfirm, Is.False);

            second.Reload();
            var expected = first.PreviewAdvance();
            var resumed = second.PreviewAdvance();
            Assert.That(resumed.Events, Is.EqualTo(expected.Events));
            Assert.That(resumed.Events.Count(row => row.Kind == CampaignEventKind.ActivityCompleted), Is.EqualTo(1));
            Assert.That(second.Confirm(resumed), Is.True);
            Assert.That(first.Confirm(expected), Is.False);
            var after = store.Load(initial.Id);
            Assert.That(after.LocationSystemId, Is.EqualTo("s4"));
            Assert.That(after.Month, Is.EqualTo(305101));
            Assert.That(after.Travel, Is.Null);
            Assert.That(after.Treasury, Is.EqualTo(30_000_000));
            Assert.That(after.History.Count(item => item.Kind == CampaignEventKind.TravelArrived), Is.EqualTo(1));
            Assert.That(after.History.Count(item => item.Kind == CampaignEventKind.Cash && item.Amount < 0), Is.EqualTo(1));
            Assert.That(after.Pilots.Single().FactionBornId, Is.EqualTo("faction:birth"));
            Assert.That(after.Units.Single().PilotId, Is.EqualTo(initial.CommanderId));
            Assert.That(after.Extensions.Single().Payload, Is.EqualTo("preserved"));
        }

        [Test]
        public void BuiltInStrategicTimelineIsLoadableAndPreservesOverrideIds()
        {
            var baseline = CampaignStrategic.BaselineTimeline();
            StrategicSimulation.ValidateHistory(baseline);
            Assert.That(baseline.Count(item => item.Kind == StrategicEventKind.War), Is.GreaterThanOrEqualTo(8));
            var first = baseline[0];
            var replacement = new StrategicHistoricalEvent
            {
                Id = first.Id, Date = first.Date, A = first.A, B = first.B, Kind = first.Kind, Label = "Edited event"
            };
            var merged = CampaignStrategic.MergeTimeline(baseline, new[] { replacement });
            Assert.That(merged.Length, Is.EqualTo(baseline.Length));
            Assert.That(merged.Single(item => item.Id == first.Id).Label, Is.EqualTo("Edited event"));
        }

        [Test]
        public void StrategicMigrationAndMonthlyProjectionResumeExactlyOnce()
        {
            var catalog = new StrategicCatalog
            {
                Factions = new[] { new StrategicFaction { Id = "a", Name = "A" } },
                Systems = new[] { new StrategicSystem { Id = "start", Name = "Start", Facts = new[]
                {
                    new StrategicFact { Key = "faction", Values = new[] { "a" } },
                    new StrategicFact { Key = "economicTier", Values = new[] { "4" } }
                } } }
            };
            var graph = new StrategicJumpGraph(catalog.Systems);
            var calendar = new CampaignCalendarEngine(new[] { new CampaignStrategic(catalog, graph, Array.Empty<StrategicHistoricalEvent>()) });
            store.Create(initial);
            var first = new CampaignSession(store, initial.Id, calendar);
            var preview = first.PreviewAdvance();
            Assert.That(CampaignStrategic.Read(store.Load(initial.Id)), Is.Null);
            Assert.That(first.Confirm(preview), Is.True);
            Assert.That(first.Confirm(preview), Is.False);
            var restored = new CampaignSession(new CampaignFileStore(directory), initial.Id, calendar);
            var next = restored.PreviewAdvance().Snapshot();
            var equivalent = first.PreviewAdvance().Snapshot();
            Assert.That(next.Extensions.Select(x => x.Payload), Is.EqualTo(equivalent.Extensions.Select(x => x.Payload)));
            Assert.That(CampaignStrategic.Read(next).ProducedPv, Is.EqualTo(20));
            Assert.That(next.Treasury, Is.EqualTo(initial.Treasury));
        }

        [TestCase(CampaignCareer.Mercenary, 12)]
        [TestCase(CampaignCareer.Military, 12)]
        [TestCase(CampaignCareer.Mercenary, 36)]
        [TestCase(CampaignCareer.Military, 36)]
        [TestCase(CampaignCareer.Mercenary, 120)]
        [TestCase(CampaignCareer.Military, 120)]
        public void SeededCalendarReplaysAfterRestart(CampaignCareer career, int months)
        {
            initial.Career = career;
            initial.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "cash", Label = "Net monthly cash", FirstMonth = 305101, Amount = 40_000 }
            };
            initial.Activities = new[]
            {
                new CampaignActivity { Id = "market", Label = "Refresh market", DueMonth = 305101,
                    RepeatMonths = 1, Kind = CampaignActivityKind.MarketRefresh }
            };
            store.Create(initial);
            var engine = new CampaignCalendarEngine(new[] { new ForecastRule() });
            var session = new CampaignSession(store, initial.Id, engine);
            var uninterrupted = new CampaignSession(new InMemoryCampaign(initial), initial.Id, engine);
            for (int i = 0; i < months; i++)
            {
                if (i == months / 2) session = new CampaignSession(new CampaignFileStore(directory), initial.Id, engine);
                var preview = session.PreviewAdvance();
                Assert.That(session.Confirm(preview), Is.True);
                Assert.That(uninterrupted.Confirm(uninterrupted.PreviewAdvance()), Is.True);
                var expected = uninterrupted.Snapshot();
                var saved = session.Snapshot();
                Assert.That(saved.History, Is.EqualTo(expected.History));
                Assert.That(saved.Treasury, Is.EqualTo(30_000_000 + (i + 1) * 40_000L));
                Assert.That(saved.RandomState, Is.EqualTo(expected.RandomState));
                Assert.That(saved.Activities.Single().DueMonth, Is.EqualTo(CampaignCalendar.Add(saved.Month, 1)));
            }
        }

        [Test]
        public void StoreRejectsCorruptionAndMigratesDraftWithoutRewritingOnRead()
        {
            store.Create(initial);
            Assert.Throws<IOException>(() => store.Create(initial));
            var draft = File.ReadAllText(PathForSave).Replace("\"Version\": 2", "\"Version\": 1")
                .Replace("\"Month\": 305012", "\"Year\": 3050, \"MonthOfYear\": 12");
            File.WriteAllText(PathForSave, draft);
            Assert.That(store.Load(initial.Id).Month, Is.EqualTo(initial.Month));
            Assert.That(File.ReadAllText(PathForSave), Is.EqualTo(draft));
            var session = new CampaignSession(store, initial.Id);
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            Assert.That(File.ReadAllText(PathForSave), Does.StartWith("{\r\n  \"Version\": 2").Or.StartWith("{\n  \"Version\": 2"));

            File.WriteAllText(PathForSave, draft.Replace("\"Version\": 1", "\"Version\": 99"));
            Assert.Throws<InvalidDataException>(() => store.Load(initial.Id));
            File.WriteAllText(PathForSave, draft.Replace("\"Treasury\": 30000000", "\"Treasury\": 6.5"));
            Assert.Throws<InvalidDataException>(() => store.Load(initial.Id));
            File.WriteAllText(PathForSave, "{\"Version\":2,\"Version\":1,\"State\":{}}");
            Assert.Throws<InvalidDataException>(() => store.Load(initial.Id));
            Assert.That(File.ReadAllText(PathForSave), Does.Contain("\"Version\":2"));
        }

        [Test]
        public void TwoConcurrentWritersCannotPayTheSameMonthTwice()
        {
            initial.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "pay", Label = "Monthly cash", FirstMonth = 305101, Amount = 100 }
            };
            store.Create(initial);
            var first = new CampaignSession(store, initial.Id);
            var second = new CampaignSession(new CampaignFileStore(directory), initial.Id);
            var a = first.PreviewAdvance();
            var b = second.PreviewAdvance();
            using var gate = new Barrier(2);
            var calls = new[]
            {
                Task.Run(() => Race(first, a)),
                Task.Run(() => Race(second, b))
            };
            Task.WaitAll(calls);
            Assert.That(calls.Count(call => call.Result), Is.EqualTo(1));
            var saved = store.Load(initial.Id);
            Assert.That(saved.Revision, Is.EqualTo(1));
            Assert.That(saved.History.Count(row => row.Kind == CampaignEventKind.Cash), Is.EqualTo(1));
            Assert.That(saved.Treasury, Is.EqualTo(30_000_100));
            Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);

            bool Race(CampaignSession current, CampaignTransition transition)
            {
                gate.SignalAndWait();
                try { return current.Confirm(transition); }
                catch (IOException) { return false; } // Another writer owns the lease.
            }
        }

        [Test]
        public void FailedAndInvalidWritesDoNotChangeTheConfirmedSnapshot()
        {
            store.Create(initial);
            var session = new CampaignSession(store, initial.Id);
            var preview = session.PreviewAdvance();
            using (var lease = new FileStream(PathForSave + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.Throws<IOException>(() => session.Confirm(preview));
            Assert.That(session.Snapshot().Revision, Is.Zero);
            Assert.That(store.Load(initial.Id).Revision, Is.Zero);
            Assert.That(session.Confirm(preview), Is.True);
            var invalid = session.Snapshot();
            invalid.Revision++;
            invalid.History = Array.Empty<CampaignEvent>();
            Assert.Throws<ArgumentException>(() => store.TryCommit(1, invalid));
            Assert.That(store.Load(initial.Id).History, Is.EqualTo(preview.Events));
        }

        private sealed class ForecastRule : ICampaignMonthlyRule
        {
            public string Id => "forecast";
            public void Project(CampaignMonthContext month) => month.Roll("seeded", "Monthly test draw", 6);
        }

        private sealed class InMemoryCampaign : ICampaignRepository
        {
            private CampaignState state;
            internal InMemoryCampaign(CampaignState state) => this.state = state.Copy();
            public CampaignState Load(Guid id) => state.Copy();
            public bool TryCommit(long expectedRevision, CampaignState updated)
            {
                if (state.Revision != expectedRevision) return false;
                state = updated.Copy();
                return true;
            }
        }
    }
}
