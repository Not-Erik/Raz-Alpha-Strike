using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignContractTests
    {
        private string directory;
        private CampaignFileStore store;
        private CampaignSession session;
        private CampaignContracts rules;
        private CampaignEconomy economy;
        private Catalog catalog;
        private CampaignState state;

        [SetUp]
        public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "AlphaStrike-contract-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(directory);
            catalog = new Catalog();
            economy = new CampaignEconomy(catalog);
            var personnel = new CampaignPersonnel(null, economy);
            var workshop = new CampaignWorkshop(catalog, economy);
            rules = new CampaignContracts(catalog, economy, personnel, workshop);
            economy.Contracts = rules;
            var pilots = Enumerable.Range(0, 2).Select(i => new CampaignPilot { Id = Guid.NewGuid(), Name = "Pilot " + i, Skill = 4 }).ToArray();
            state = new CampaignState
            {
                Id = Guid.NewGuid(), RandomState = 30, CompanyName = "Contracts fixture", Month = 306101,
                LocationSystemId = "home", Treasury = 30_000_000, GeneralReputation = 1, Pilots = pilots,
                Units = pilots.Select(pilot => new CampaignUnit { Id = Guid.NewGuid(), PilotId = pilot.Id, VariantId = "variant" }).ToArray()
            };
            store.Create(state);
            session = new CampaignSession(store, state.Id,
                new CampaignCalendarEngine(new ICampaignMonthlyRule[] { workshop, rules, economy, personnel, new CampaignMilitary() }, economy));
        }

        [TearDown]
        public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        [Test]
        public void NegotiationEnforcesNumericStepsAndReputationCannotBePooled()
        {
            int[] opening = { 7, 7, 8, 8, 8 };
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 8, 7, 8, 8, 8 }, 1, 1), Is.Null);
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 9, 7, 8, 8, 8 }, 1, 9), Is.Not.Null);
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 8, 5, 9, 8, 8 }, 1, 1), Is.Null);
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 7, 7, 8, 8, 9 }, 3, 9), Is.Not.Null);
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 7, 7, 8, 8, 11 }, 3, 3), Is.Null);
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 8, 5, 6, 6, 8 }, 1, 1,
                out int remaining, out int total), Is.Null);
            Assert.That((remaining, total), Is.EqualTo((2, 3)));
            Assert.That(ContractRules.NegotiationBlock(opening, new[] { 7, 7, 8, 8, 11 }, 3, 2,
                out remaining, out total), Is.Not.Null);
            Assert.That((remaining, total), Is.EqualTo((-1, 2)));
            Assert.That(ContractRules.NegotiationBlock(opening, opening, 2, 99,
                out remaining, out total), Is.Null);
            Assert.That((remaining, total), Is.EqualTo((4, 4)));
        }

        [Test]
        public void IntensityAndCombatPayApplyExactBoundaries()
        {
            Assert.That(ContractRules.TrackCount(ContractKind.Garrison, 10), Is.EqualTo(4));
            Assert.That(ContractRules.TrackCount(ContractKind.Garrison, 11), Is.EqualTo(5));
            for (int roll = 1; roll <= 6; roll++)
            {
                for (int total = 1; total <= 6; total++)
                    Assert.That(ContractRules.Schedule(6, total, roll).Sum(), Is.EqualTo(total));
                for (int total = 1; total <= 3; total++)
                    Assert.That(ContractRules.Schedule(3, total, roll).Sum(), Is.EqualTo(total));
            }
            Assert.That(ContractRules.CombatPay(1, 0, 1, 0, 1, 0, false), Is.Zero);
            Assert.That(ContractRules.CombatPay(1, 0, 1, 1, 0, 1, true), Is.EqualTo(2_500_000));
            Assert.That(ContractRules.CombatPay(2, 1, 1, 1, 5, 4, false), Is.EqualTo(10_000_000));
            Assert.That(ContractRules.CombatPay(2, 1, 1, 0, 5, 0, false), Is.EqualTo(15_000_000));
            Assert.That(ContractRules.HireQuote(4, 9), Is.EqualTo(4_000_000));
        }

        [TestCase(0, 1)]
        [TestCase(2, 3)]
        [TestCase(4, 2)]
        [TestCase(6, 1)]
        public void OffersAreMonthlyAndDeterministicWithVerifiedHallCapacity(int hall, int expected)
        {
            catalog.Grade = hall;
            var action = rules.RefreshOffers();
            var first = session.PreviewAction(action);
            var second = session.PreviewAction(action);
            Assert.That(first.Events, Is.EqualTo(second.Events));
            Assert.That(store.Load(state.Id).RandomState, Is.EqualTo(state.RandomState));
            Assert.That(session.Confirm(first), Is.True);
            Assert.That(session.Confirm(second), Is.False);
            Assert.That(CampaignContracts.Read(store.Load(state.Id)).Offers, Has.Length.EqualTo(expected));
            Assert.That(session.PreviewAction(action).CanConfirm, Is.False);
        }

        [Test]
        public void EmptyBoardIsPersistedAndExpiredOffersCannotBeSigned()
        {
            catalog.NoSites = true;
            Apply(rules.RefreshOffers());
            var original = store.Load(state.Id);
            Assert.That(CampaignContracts.Read(original).Boards.Single().EmptyReason, Does.Contain("four jumps"));
            Assert.That(original.RandomState, Is.EqualTo(state.RandomState));
            session.Reload();
            Assert.That(session.PreviewAction(rules.RefreshOffers()).CanConfirm, Is.False);
            catalog.NoSites = false;
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var prior = CampaignContracts.Read(session.Snapshot()).Offers.Single();
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var expired = session.PreviewAction(rules.Accept(prior.Id, 1, prior.Terms, state.Units.Select(unit => unit.Id).ToArray()));
            Assert.That(expired.CanConfirm, Is.False);
            Assert.That(expired.Blockers.Single(), Does.Contain("expired"));
            Assert.That(CampaignContracts.Read(store.Load(state.Id)).Boards.Single().Month, Is.EqualTo(306103));
        }

        [Test]
        public void ContractRunsThroughTracksAndArchivesReputationExactlyOnce()
        {
            var offer = Sign();
            int fought = 0;
            for (int month = 0; month < 8; month++)
            {
                var current = CampaignContracts.Current(session.Snapshot());
                if (current == null) break;
                while (CampaignContracts.Next(current) is { } track)
                {
                    Assert.That(session.PreviewAdvance().CanConfirm, Is.False);
                    if (fought == 0)
                    {
                        Apply(rules.QuoteHire(track.Id));
                        var quote = CampaignContracts.Next(CampaignContracts.Current(store.Load(state.Id))).Quote;
                        Assert.That(quote.TrackHirePrice, Is.Positive);
                        Assert.That(quote.Unit.Id, Is.Not.EqualTo(Guid.Empty));
                        Assert.That(session.PreviewAction(rules.QuoteHire(track.Id)).CanConfirm, Is.False);
                    }
                    var selection = state.Units.Select(unit => unit.Id).ToArray();
                    var deployment = rules.Prepare(track.Id, 1, selection);
                    var preview = session.PreviewAction(deployment);
                    Assert.That(preview.Events, Is.EqualTo(session.PreviewAction(deployment).Events));
                    Apply(deployment);
                    Assert.That(session.PreviewAction(deployment).CanConfirm, Is.False);
                    var outcome = new CampaignTrackResult
                    {
                        Track = track.Id, TotalObjectives = 2, Objectives = 2, Vp = 3,
                        Personnel = new CampaignPersonnelResult
                        {
                            Pilots = state.Units.Select(unit => new CampaignTrackPilot { UnitId = unit.Id, PilotId = unit.PilotId.Value }).ToArray()
                        },
                        Equipment = state.Units.Select(unit => new WorkshopBattleDamage { UnitId = unit.Id, Participated = true,
                            Armor = fought == 0 && unit.Id == state.Units[0].Id ? 1 : 0 }).ToArray()
                    };
                    Assert.That(Apply(rules.Settle(outcome)).Income, Is.GreaterThanOrEqualTo(7_500_000));
                    Assert.That(session.PreviewAction(rules.Settle(outcome)).CanConfirm, Is.False);
                    if (fought == 0)
                    {
                        var workshop = new CampaignWorkshop(catalog, economy);
                        Apply(workshop.Repair(state.Units[0].Id));
                        var expense = CampaignWorkshop.Read(session.Snapshot()).Expenses.Single();
                        long support = ContractRules.Value(ContractTerm.Support, current.Terms[2]);
                        Assert.That(Apply(rules.Claim(offer.Id, expense.Id)).Income,
                            Is.EqualTo(expense.BaseAmount * support / 100));
                        Assert.That(session.PreviewAction(rules.Claim(offer.Id, expense.Id)).CanConfirm, Is.False);
                    }
                    fought++;
                    current = CampaignContracts.Current(store.Load(state.Id));
                }
                var advance = session.PreviewAdvance();
                Assert.That(advance.CanConfirm, Is.True, string.Join("; ", advance.Blockers));
                long guaranteed = current.PaidMonths < current.Schedule.Length ? ContractRules.MonthlyPay(current.Scale, current.Terms[0]) : 0;
                Assert.That(advance.Income, Is.EqualTo(guaranteed));
                Assert.That(advance.ProjectedBalance, Is.EqualTo(advance.StartingBalance + advance.Income - advance.Expenses));
                Assert.That(session.Confirm(advance), Is.True);
                Assert.That(store.Load(state.Id).Treasury, Is.EqualTo(advance.ProjectedBalance));
                Assert.That(session.Confirm(advance), Is.False);
            }
            Assert.That(fought, Is.Positive);
            var saved = store.Load(state.Id);
            var done = CampaignContracts.Read(saved).Archive.Single();
            Assert.That(done.Offer.Id, Is.EqualTo(offer.Id));
            Assert.That(done.Outcome, Is.EqualTo(ContractOutcome.Success));
            Assert.That(saved.GeneralReputation, Is.EqualTo(2));
            Assert.That(CampaignPricing.Standing(saved, offer.Employer), Is.EqualTo(1));
            Assert.That(CampaignPricing.Standing(saved, offer.Enemy), Is.EqualTo(-1));
            Assert.That(saved.History.Count(entry => entry.Label == "Contract monthly base pay"), Is.EqualTo(done.Schedule.Length));
            Assert.That(saved.History.Count(entry => entry.Label == "Track combat pay"), Is.EqualTo(fought));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void BarracksDetachmentsPreserveCapacityAndApplyLossesOnce(int destroyed)
        {
            var saved = store.Load(state.Id);
            saved.Units[0].VariantId = "infantry";
            var barracks = saved.Units[0];
            long revision = saved.Revision++;
            Assert.That(store.TryCommit(revision, saved), Is.True);
            session.Reload();
            var offer = Sign();
            while (CampaignContracts.Next(CampaignContracts.Current(session.Snapshot())) == null)
                Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var track = CampaignContracts.Next(CampaignContracts.Current(session.Snapshot()));
            var roster = saved.Units.Select(unit => unit.Id).ToArray();
            Assert.That(session.PreviewAction(rules.Prepare(track.Id, 1, roster, extras: new Dictionary<Guid, int>
                { [barracks.Id] = 3 })).CanConfirm, Is.False);
            Apply(rules.Prepare(track.Id, 1, roster, extras: new Dictionary<Guid, int> { [barracks.Id] = 2 }));
            saved = store.Load(state.Id);
            track = CampaignContracts.Next(CampaignContracts.Current(saved));
            var attachments = track.Detachments.Select(group => group.Unit).ToHashSet();
            Assert.That(attachments.Count, Is.EqualTo(2));
            Assert.That(track.Deployment.Length, Is.EqualTo(4));
            var result = new CampaignTrackResult
            {
                Track = track.Id, Objectives = 1, TotalObjectives = 1, Vp = 2,
                Equipment = saved.Units.Select(unit => new WorkshopBattleDamage
                {
                    UnitId = unit.Id, Participated = true, Destroyed = attachments.Contains(unit.Id) || destroyed == 3 && unit.Id == barracks.Id
                }).ToArray(),
                Personnel = new CampaignPersonnelResult
                {
                    Pilots = saved.Units.Select(unit => new CampaignTrackPilot
                    {
                        UnitId = unit.Id, PilotId = unit.PilotId.Value,
                        Destroyed = attachments.Contains(unit.Id) || destroyed == 3 && unit.Id == barracks.Id
                    }).ToArray()
                }
            };
            Apply(rules.Settle(result));
            saved = store.Load(state.Id);
            Assert.That(saved.Units.Any(unit => attachments.Contains(unit.Id)), Is.False);
            Assert.That(saved.Pilots.Length, Is.EqualTo(state.Pilots.Length));
            Assert.That(saved.Units.Any(unit => unit.Id == barracks.Id), Is.EqualTo(destroyed == 2));
            Assert.That(CampaignWorkshop.TrackCondition(saved, barracks.Id).BarracksSkillPenalty, Is.EqualTo(destroyed == 2 ? 1 : 0));
            Assert.That(CampaignContracts.Current(saved).Offer.Id, Is.EqualTo(offer.Id));
            Assert.That(session.PreviewAction(rules.Settle(result)).CanConfirm, Is.False);
        }

        [Test]
        public void MilitaryCareerTransitionsKeepPilotsAndEnforceCommitment()
        {
            catalog.Grade = 1;
            catalog.AddMilitaryEnemy = true;
            var opening = store.Load(state.Id);
            opening.Treasury = 180_000_000;
            opening.CommanderId = opening.Pilots[0].Id;
            opening.Pilots[0].FactionBornId = "birth";
            long revision = opening.Revision++;
            Assert.That(store.TryCommit(revision, opening), Is.True);
            session.Reload();
            Apply(rules.Enlist());
            Apply(rules.SetParentCommand("native"));
            Assert.That(session.PreviewAction(rules.LeaveService(new[] { opening.Units[0].Id }, rogue: false)).CanConfirm, Is.False);
            var enlisted = session.Snapshot();
            Assert.That(enlisted.Pilots[0].FactionBornId, Is.EqualTo("birth"));
            Assert.That(enlisted.Pilots[0].AllegianceFactionId, Is.EqualTo("employer"));
            for (int month = 0; month < 12; month++) Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var departing = session.Snapshot();
            Assert.That(CampaignMilitary.Read(departing).Since, Is.EqualTo(opening.Month));
            Apply(rules.LeaveService(new[] { opening.Units[0].Id }, rogue: false));
            var former = CampaignMilitary.Read(session.Snapshot());
            Assert.That(former.FormerUnits.Single().Id, Is.EqualTo(opening.Units[1].Id));
            Assert.That(former.FormerPilots.Single().Id, Is.EqualTo(opening.Pilots[1].Id));
            Assert.That(session.PreviewAction(rules.RepurchaseFormer(former.FormerPilots[0].Id, true)).CanConfirm, Is.False);
            for (int month = 0; month < 3; month++) Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            Apply(rules.RepurchaseFormer(former.FormerPilots[0].Id, true));
            Assert.That(session.Snapshot().Pilots.Select(pilot => pilot.Id), Does.Contain(opening.Pilots[1].Id));
            Assert.That(session.PreviewAction(rules.RepurchaseFormer(former.FormerPilots[0].Id, true)).CanConfirm, Is.False);
        }

        [TestCase(12, false)]
        [TestCase(36, false)]
        [TestCase(120, false)]
        [TestCase(12, true)]
        [TestCase(36, true)]
        [TestCase(120, true)]
        public void SeededCampaignSustainsMultipleAssignmentsAcrossCalendar(int months, bool military)
        {
            catalog.Grade = 1;
            catalog.AddMilitaryEnemy = military;
            if (military)
            {
                Apply(rules.Enlist());
                Apply(rules.SetParentCommand("native"));
            }
            var units = state.Units.Select(unit => unit.Id).ToArray();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int fought = 0;
            for (int month = 0; month < months; month++)
            {
                var current = session.Snapshot();
                if (CampaignContracts.Current(current) == null)
                {
                    if (military) Apply(rules.RequestOrders(units, autonomy: month % 2 == 0));
                    else
                    {
                        if (CampaignContracts.Read(current).OfferMonth != current.Month) Apply(rules.RefreshOffers());
                        var offer = CampaignContracts.Read(session.Snapshot()).Offers.First();
                        Apply(rules.Accept(offer.Id, 1, offer.Terms, units));
                    }
                }
                while (CampaignContracts.Next(CampaignContracts.Current(session.Snapshot())) is { } track)
                {
                    Apply(rules.Prepare(track.Id, 1, units));
                    Apply(rules.Settle(new CampaignTrackResult
                    {
                        Track = track.Id, Objectives = 2, TotalObjectives = 2, Vp = 3,
                        Equipment = state.Units.Select(unit => new WorkshopBattleDamage { UnitId = unit.Id, Participated = true }).ToArray(),
                        Personnel = new CampaignPersonnelResult
                        {
                            Pilots = state.Units.Select(unit => new CampaignTrackPilot { UnitId = unit.Id, PilotId = unit.PilotId.Value }).ToArray()
                        }
                    }));
                    fought++;
                }
                var advance = session.PreviewAdvance();
                var repeat = session.PreviewAdvance();
                Assert.That(advance.CanConfirm, Is.True, string.Join("; ", advance.Blockers));
                Assert.That(advance.Events, Is.EqualTo(repeat.Events));
                Assert.That(advance.Snapshot().RandomState, Is.EqualTo(repeat.Snapshot().RandomState));
                Assert.That(session.Confirm(advance), Is.True);
                Assert.That(session.Confirm(repeat), Is.False);
                if (month % 12 == 11) session.Reload();
            }
            var final = store.Load(state.Id);
            var archived = CampaignContracts.Read(final).Archive;
            Assert.That(final.Month, Is.EqualTo(CampaignCalendar.Add(state.Month, months)));
            Assert.That(archived.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(final.History.Select(row => row.Id).Distinct().Count(), Is.EqualTo(final.History.Length));
            Assert.That(final.Units.Select(row => row.Id), Is.EquivalentTo(units));
            TestContext.Out.WriteLine($"{final.Career}: {months} months, {archived.Length} completed contracts, {fought} tracks, " +
                $"{final.Treasury} C-Bills, {watch.ElapsedMilliseconds} ms including disk.");
        }

        [Test]
        public void HiringHallUpkeepRunsForSixMonthsAndResetsAfterThreeNormalMonths()
        {
            long normal = economy.Maintenance(state).Value;
            catalog.Grade = 3;
            for (int month = 0; month < 7; month++)
            {
                var proposal = session.PreviewAdvance();
                Assert.That(proposal.Expenses, Is.EqualTo(month < 6 ? normal / 5 : normal));
                Assert.That(proposal.Maintenance.Value.Percent, Is.EqualTo(month < 6 ? 20 : 100));
                Assert.That(proposal.Maintenance.Value.Cost, Is.EqualTo(proposal.Expenses));
                Assert.That(session.Snapshot().Treasury, Is.EqualTo(proposal.StartingBalance));
                Assert.That(session.Confirm(proposal), Is.True);
            }
            catalog.Grade = 0;
            for (int month = 0; month < 2; month++)
            {
                var proposal = session.PreviewAdvance();
                Assert.That(proposal.Expenses, Is.EqualTo(normal));
                Assert.That(session.Confirm(proposal), Is.True);
            }
            catalog.Grade = 3;
            Assert.That(session.PreviewAdvance().Expenses, Is.EqualTo(normal / 5));
        }

        [Test]
        public void BreachAppliesOnlyEmployerAndGeneralStandingAndDoesNotRestockTheSameBoard()
        {
            var offer = Sign();
            Apply(rules.End(false));
            var saved = store.Load(state.Id);
            Assert.That(saved.PendingActions, Is.Empty);
            Assert.That(saved.GeneralReputation, Is.EqualTo(-2));
            Assert.That(CampaignPricing.Standing(saved, offer.Employer), Is.EqualTo(-3));
            Assert.That(CampaignPricing.Standing(saved, offer.Enemy), Is.Zero);
            Assert.That(session.PreviewAction(rules.End(false)).CanConfirm, Is.False);
            Assert.That(session.PreviewAction(rules.RefreshOffers()).CanConfirm, Is.False);
        }

        [Test]
        public void ContractFareIsCoveredAndArrivesBeforeTheFirstDutyMonth()
        {
            catalog.Destination = "s4";
            Apply(rules.RefreshOffers());
            var offer = CampaignContracts.Read(session.Snapshot()).Offers.Single();
            var terms = (int[])offer.Terms.Clone();
            terms[0] = ContractRules.Adjacent(ContractTerm.Pay, terms[0], 1);
            var roster = state.Units.Select(unit => unit.Id).ToArray();
            Apply(rules.Accept(offer.Id, 1, terms, roster));
            Assert.That(session.PreviewAction(rules.Accept(offer.Id, 1, terms, roster)).CanConfirm, Is.False);
            var graph = new StrategicJumpGraph(Enumerable.Range(0, 5).Select(i => new StrategicSystem
            { Id = i == 0 ? "home" : "s" + i, Name = "Site " + i, X = i * 25 }).ToArray());
            var funded = session.PreviewTravel(graph, offer.System, 1);
            Assert.That(funded.CanConfirm, Is.True, string.Join("; ", funded.Blockers));
            int coverage = ContractRules.Value(ContractTerm.Transport, offer.Terms[1]);
            Assert.That(funded.Expenses, Is.EqualTo(2_500_000L * (100 - coverage) / 100));
            Assert.That(session.Confirm(funded), Is.True);
            Assert.That(CampaignContracts.Current(store.Load(state.Id)).PaidMonths, Is.Zero);
            var arrival = session.PreviewAdvance();
            Assert.That(session.Confirm(arrival), Is.True, string.Join("; ", arrival.Blockers));
            var saved = store.Load(state.Id);
            Assert.That(saved.LocationSystemId, Is.EqualTo("s4"));
            Assert.That(CampaignContracts.Current(saved).PaidMonths, Is.EqualTo(1));
            Assert.That(CampaignContracts.Current(saved).Terms, Is.EqualTo(terms));
            var contract = CampaignContracts.Current(saved);
            int fought = 0;
            int duration = contract.Schedule.Length;
            for (int month = 0; month < duration; month++)
            {
                while (CampaignContracts.Next(contract) is { } track)
                {
                    Apply(rules.Prepare(track.Id, 1, roster));
                    var outcome = new CampaignTrackResult
                    {
                        Track = track.Id, Objectives = 1, TotalObjectives = 1, Vp = 4,
                        Equipment = roster.Select(id => new WorkshopBattleDamage { UnitId = id, Participated = true }).ToArray(),
                        Personnel = new CampaignPersonnelResult
                        {
                            Pilots = state.Units.Select(unit => new CampaignTrackPilot { UnitId = unit.Id, PilotId = unit.PilotId.Value }).ToArray()
                        }
                    };
                    Apply(rules.Settle(outcome));
                    Assert.That(session.PreviewAction(rules.Settle(outcome)).CanConfirm, Is.False);
                    contract = CampaignContracts.Current(session.Snapshot());
                    fought++;
                }
                Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
                session.Reload();
                contract = CampaignContracts.Current(session.Snapshot());
            }
            var finished = store.Load(state.Id);
            var archived = CampaignContracts.Read(finished).Archive.Single();
            Assert.That(archived.Outcome, Is.EqualTo(ContractOutcome.Success));
            Assert.That(archived.Tracks.Length, Is.EqualTo(fought));
            Assert.That(finished.History.Where(entry => entry.Label == "Contract monthly base pay").Sum(entry => entry.Amount),
                Is.EqualTo(ContractRules.MonthlyPay(1, terms[0]) * archived.Schedule.Length));
            Assert.That(finished.GeneralReputation, Is.EqualTo(state.GeneralReputation + 1));
            Assert.That(CampaignPricing.Standing(finished, offer.Employer), Is.EqualTo(1));
            Assert.That(CampaignPricing.Standing(finished, offer.Enemy), Is.EqualTo(-1));
            Assert.That(session.PreviewAction(rules.Accept(offer.Id, 1, terms, roster)).CanConfirm, Is.False);
        }

        [TestCase(4, 1)]
        [TestCase(15, 3)]
        public void EmployerPurchaseUsesTrackRollCountAndCannotBeRerolledOrBoughtTwice(int command, int count)
        {
            var (contract, track) = CompletedTrack(command);
            catalog.ProcurementVariant = "variant";
            var action = rules.RollProcurement(contract.Offer.Id, track.Id);
            var preview = session.PreviewAction(action);
            Assert.That(preview.CanConfirm, Is.True, string.Join("; ", preview.Blockers));
            Assert.That(preview.Events.Count(row => row.Kind == CampaignEventKind.Roll), Is.EqualTo(2 * count));
            Assert.That(CampaignContracts.Current(store.Load(state.Id)).Tracks[0].Procurement, Is.Null);
            Assert.That(session.Confirm(preview), Is.True);
            Assert.That(session.Confirm(preview), Is.False);
            session.Reload();
            var saved = CampaignContracts.Current(session.Snapshot()).Tracks[0].Procurement;
            Assert.That(saved.Length, Is.EqualTo(count));
            Assert.That(session.PreviewAction(action).CanConfirm, Is.False);
            var purchase = rules.BuyProcurement(contract.Offer.Id, track.Id, 0);
            Assert.That(Apply(purchase).Expenses, Is.EqualTo(economy.ContractPrice("variant")));
            Assert.That(store.Load(state.Id).Units.Length, Is.EqualTo(state.Units.Length + 1));
            Assert.That(session.PreviewAction(purchase).CanConfirm, Is.False);
        }

        [Test]
        public void SettlementTransfersOnlyOneFitSameTypeReserveAndKeepsCrew()
        {
            var reserve = new CampaignUnit { Id = Guid.NewGuid(), VariantId = "variant" };
            var wrong = new CampaignUnit { Id = Guid.NewGuid(), VariantId = "vehicle" };
            var (contract, track) = CompletedTrack(4, reserve, wrong);
            var liability = track.HireLiabilities.Single();
            Assert.That(rules.HireReplacements(session.Snapshot(), liability).Select(unit => unit.Id), Is.EqualTo(new[] { reserve.Id }));
            Assert.That(session.PreviewAction(rules.ReplaceHire(contract.Offer.Id, track.Id, liability.LostUnit, wrong.Id)).CanConfirm, Is.False);
            var transfer = rules.ReplaceHire(contract.Offer.Id, track.Id, liability.LostUnit, reserve.Id);
            Assert.That(Apply(transfer).Expenses, Is.Zero);
            var saved = store.Load(state.Id);
            Assert.That(saved.Units.Select(unit => unit.Id), Has.No.Member(reserve.Id));
            Assert.That(saved.Pilots, Is.EqualTo(state.Pilots));
            Assert.That(CampaignContracts.Current(saved).Tracks[0].HireLiabilities[0].Replacement, Is.EqualTo(reserve.Id));
            Assert.That(session.PreviewAction(transfer).CanConfirm, Is.False);
        }

        [Test]
        public void HireReleaseRequiresPaidRepairsAndTreatment()
        {
            var (_, fixtureTrack) = CompletedTrack(4);
            var saved = store.Load(state.Id);
            var ledger = CampaignContracts.Read(saved);
            var contract = ledger.Active;
            var track = contract.Tracks.Single();
            var pilot = new CampaignPilot { Id = Guid.NewGuid(), Skill = 4, Name = "Temporary pilot" };
            var unit = new CampaignUnit { Id = Guid.NewGuid(), VariantId = "variant", PilotId = pilot.Id };
            track.Quote = new CampaignHireOffer { ContractId = contract.Offer.Id, Pilot = pilot, Unit = unit, TrackHirePrice = 1 };
            contract.Outcome = ContractOutcome.Success;
            ledger.Active = null;
            ledger.Archive = new[] { contract };
            saved.Units = saved.Units.Append(unit).ToArray();
            saved.Pilots = saved.Pilots.Append(pilot).ToArray();
            saved.PendingActions = Array.Empty<CampaignPendingAction>();
            var injury = new CampaignCareerRecord
            {
                PilotId = pilot.Id, Temporary = true, HireUnit = unit.Id, HireContract = contract.Offer.Id,
                Wounds = 1, WoundTrack = track.Id, WoundContract = contract.Offer.Id,
                Service = new[] { new CampaignServiceEntry { Month = saved.Month, Event = "Track · Wounded", Reference = track.Id } }
            };
            saved.Extensions = saved.Extensions.Where(row => row.Id != "contracts/registry").Append(
                new CampaignExtension { Id = "contracts/registry", Version = 1, Payload = CampaignContracts.Encode(ledger) }).ToArray();
            long revision = saved.Revision++;
            Assert.That(store.TryCommit(revision, saved), Is.True);
            session.Reload();
            Apply(new CampaignPersonnel(null, economy).Action((_, _, personnel) =>
            {
                personnel.SettledTracks = new[] { fixtureTrack.Id };
                CampaignPersonnel.Store(personnel, injury);
                return null;
            }));
            Apply(new CampaignWorkshop(catalog, economy).RecordTrack(track.Id, contract.Offer.Id,
                new[] { new WorkshopBattleDamage { UnitId = unit.Id, Armor = 1, Participated = true } }));

            var release = rules.HireDisposition(contract.Offer.Id, pilot.Id, false);
            Assert.That(session.PreviewAction(release).CanConfirm, Is.False);
            var heal = rules.TreatHire(pilot.Id, track.Id);
            Assert.That(Apply(heal).Expenses, Is.EqualTo(CampaignPersonnelRules.HealingPerWound));
            Assert.That(session.PreviewAction(heal).CanConfirm, Is.False);
            Assert.That(session.PreviewAction(release).CanConfirm, Is.False);
            Assert.That(Apply(rules.RepairHire(unit.Id)).Expenses, Is.Positive);
            Apply(release);
            saved = store.Load(state.Id);
            Assert.That(saved.Units.Select(row => row.Id), Has.No.Member(unit.Id));
            Assert.That(CampaignPersonnel.Read(saved).Find(pilot.Id).Departed, Is.True);
            Assert.That(session.PreviewAction(release).CanConfirm, Is.False);
        }

        private (CampaignContract, ContractTrack) CompletedTrack(int command, params CampaignUnit[] reserves)
        {
            var offer = Sign();
            var saved = store.Load(state.Id);
            var ledger = CampaignContracts.Read(saved);
            var contract = ledger.Active;
            var track = new ContractTrack { Id = "settled-fixture", Month = state.Month, Outcome = TrackOutcome.Success, Scale = 1, Seed = 101,
                CommandRoll = command, HireLiabilities = new[] { new CampaignHireLiability { LostUnit = Guid.NewGuid(), Pilot = Guid.NewGuid(),
                    Kind = UnitKind.BattleMech, Variant = "variant" } } };
            contract.Tracks = new[] { track };
            var revision = saved.Revision++;
            saved.Units = saved.Units.Concat(reserves).ToArray();
            saved.Extensions = saved.Extensions.Where(row => row.Id != "contracts/registry").Append(new CampaignExtension
            { Id = "contracts/registry", Version = 1, Payload = CampaignContracts.Encode(ledger) }).ToArray();
            Assert.That(store.TryCommit(revision, saved), Is.True);
            session.Reload();
            Assert.That(contract.Offer.Id, Is.EqualTo(offer.Id));
            return (contract, track);
        }

        private ContractOffer Sign()
        {
            Apply(rules.RefreshOffers());
            var offer = CampaignContracts.Read(session.Snapshot()).Offers.Single();
            Assert.That(session.PreviewAction(rules.Accept(offer.Id, 2, offer.Terms, state.Units.Select(unit => unit.Id).ToArray())).CanConfirm, Is.False);
            Apply(rules.Accept(offer.Id, 1, offer.Terms, state.Units.Select(unit => unit.Id).ToArray()));
            return offer;
        }

        private CampaignTransition Apply(ICampaignMonthlyRule action)
        {
            var result = session.PreviewAction(action);
            Assert.That(result.CanConfirm, Is.True, string.Join("; ", result.Blockers));
            Assert.That(session.Confirm(result), Is.True);
            return result;
        }

        private sealed class Catalog : ICampaignContractCatalog, ICampaignEconomyData, IWorkshopCatalog
        {
            public int Grade;
            public string ProcurementVariant;
            public string Destination = "home";
            public bool AddMilitaryEnemy, NoSites;
            public int HiringHall(CampaignState state) => Grade;
            public int HallTypeShift(CampaignState state) => 0;
            public IEnumerable<ContractSite> Sites(CampaignState state)
            {
                if (NoSites) yield break;
                yield return new ContractSite(Destination, "employer", 0);
                if (AddMilitaryEnemy) yield return new ContractSite("frontier", "opposition", 1);
            }
            public bool TryUnit(CampaignState state, CampaignUnit unit, bool track, out UnitDefinition definition)
            {
                TryEquipment(unit.VariantId, out var equipment);
                definition = equipment.Definition;
                return true;
            }
            public CampaignHireOffer Quote(CampaignState state, CampaignContract contract, ContractTrack track, int size, int skill, long fee, int pick) =>
                new() { ContractId = contract.Offer.Id, TrackHirePrice = fee,
                    Unit = new CampaignUnit { Id = CampaignEconomy.LotId(state.Id, state.Month, track.Id + "/unit"), VariantId = "variant" },
                    Pilot = new CampaignPilot { Id = CampaignEconomy.LotId(state.Id, state.Month, track.Id + "/pilot"), Name = "Quoted pilot", Skill = skill } };
            public bool CanTravel(CampaignState state, string system) => true;
            public int? PrintedPv(string variant) => variant == "infantry" ? 18 : 36;
            public string UnitName(string variant) => variant;
            public string MarketFaction(CampaignState state) => null;
            public bool IsOfferLegal(CampaignState state, string faction, CampaignStock offer) => false;
            public CampaignMarket GenerateMarket(CampaignState state, string faction) => throw new NotSupportedException();
            public CampaignPilot Recruit(CampaignState state, CampaignStock stock, string faction) => throw new NotSupportedException();
            public string Requisition(CampaignState state, int tableDie, int rowDie, out string variant, out bool adapted)
            { variant = ProcurementVariant; adapted = false; return variant == null ? "Unavailable" : null; }
            public bool TryEquipment(string variant, out WorkshopEquipment equipment)
            {
                var kind = variant == "infantry" ? UnitKind.ConventionalInfantry : variant == "vehicle" ? UnitKind.CombatVehicle : UnitKind.BattleMech;
                var motive = kind == UnitKind.ConventionalInfantry ? GroundMotive.Foot : kind == UnitKind.CombatVehicle ? GroundMotive.Tracked : GroundMotive.Mech;
                equipment = new WorkshopEquipment("test", variant, 50, false, false,
                    new UnitDefinition(variant, variant, 8, new UnitProfile(variant, kind, false, PrintedPv(variant).Value, 4,
                    2, 1, "3", "2", "1", 0, 4, 3, Array.Empty<AbilityTag>(), motive: motive)));
                return true;
            }
            public bool RefitEligible(CampaignState state, string variant, string contractFaction) => false;
            public bool Facility(CampaignState state, WorkshopEquipment equipment) => false;
            public bool PilotCompatible(CampaignState state, CampaignUnit unit, string variant) => true;
            public IEnumerable<string> Variants(string chassis) => Array.Empty<string>();
        }
    }
}
