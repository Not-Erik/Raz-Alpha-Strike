using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignEconomyTests
    {
        private string root;
        private CampaignFileStore store;
        private CampaignEconomy economy;
        private CampaignCalendarEngine calendar;

        [SetUp]
        public void Prepare()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Economy-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(root);
            economy = new CampaignEconomy(new Data());
            calendar = new CampaignCalendarEngine(new[] { economy }, economy);
        }

        [TearDown]
        public void Clean()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void PricingUsesIndependentEquipmentAndPilotEpv()
        {
            Assert.That(CampaignPricing.EquipmentEpv(24), Is.EqualTo(18));
            Assert.That(Enumerable.Range(0, 8).Select(CampaignPricing.PilotEpv),
                Is.EqualTo(new[] { 30, 24, 18, 12, 6, 4, 2, 0 }));
            Assert.That(CampaignPricing.Purchase(18), Is.EqualTo(9_000_000));
            Assert.That(CampaignPricing.Resale(18), Is.EqualTo(4_500_000));
            Assert.That(economy.Maintenance(State()), Is.EqualTo(1_440_000));
            Assert.That(CampaignPricing.StandingPrice(500_000, -6), Is.EqualTo(750_000));
            Assert.That(CampaignPricing.StandingPrice(500_000, 10), Is.EqualTo(425_000));
        }

        [Test]
        public void ForecastIncludesOnlyScheduledCashAndShowsFundedMaintenanceSeparately()
        {
            var state = State(0);
            state.MonthlyEntries = new[]
            {
                new CampaignMonthlyEntry { Id = "receipt", Label = "Scheduled income", Amount = 900_000, FirstMonth = 306102 },
                new CampaignMonthlyEntry { Id = "expense", Label = "Scheduled expense", Amount = -100_000, FirstMonth = 306102 },
                new CampaignMonthlyEntry { Id = "later", Label = "Future income", Amount = 800_000, FirstMonth = 306103 }
            };
            var session = NewSession(state);
            var forecast = session.PreviewAdvance();
            var upkeep = forecast.Maintenance.Value;
            Assert.That(upkeep.EquipmentEpv, Is.EqualTo(18));
            Assert.That(upkeep.PilotEpv, Is.EqualTo(6));
            Assert.That(upkeep.EquipmentCost, Is.EqualTo(1_080_000));
            Assert.That(upkeep.PilotCost, Is.EqualTo(360_000));
            Assert.That(upkeep.Cost, Is.EqualTo(1_440_000));
            Assert.That(forecast.MaintenancePaid, Is.EqualTo(800_000));
            Assert.That(forecast.Income, Is.EqualTo(900_000));
            Assert.That(forecast.Expenses, Is.EqualTo(900_000));
            Assert.That(forecast.ProjectedBalance, Is.Zero);
            Assert.That(store.Load(state.Id).Revision, Is.Zero);
            Assert.That(session.Confirm(forecast), Is.True);
            var reopened = new CampaignSession(store, state.Id, calendar);
            var saved = reopened.Snapshot();
            Assert.That(saved.Treasury, Is.EqualTo(forecast.ProjectedBalance));
            Assert.That(CampaignEconomy.Read(saved).Debt, Is.EqualTo(640_000));
            Assert.That(saved.History, Is.EqualTo(forecast.Events));
            Assert.That(reopened.Confirm(forecast), Is.False);
            var next = reopened.PreviewAdvance();
            Assert.That(next.Events.Single(e => e.Label == "Mandatory Warchest Debt repayment").Amount, Is.EqualTo(-640_000));
            Assert.That(next.MaintenancePaid, Is.EqualTo(960_000));
            Assert.That(next.ProjectedBalance, Is.Zero);
        }

        [Test]
        public void LoanQuoteRoundingEarlyPaymentAndFinalInstallmentSurviveReload()
        {
            var state = State();
            state.FactionReputation = new[] { new CampaignFactionStanding { FactionId = "mul:30", Reputation = 1 } };
            var session = NewSession(state);
            foreach (long amount in new long[] { 1, 2, 4, 5, 6, 1_000_001, 60_000_000 })
                Assert.That(CampaignEconomy.LoanPrincipal(CampaignEconomy.LoanTotal(amount)), Is.EqualTo(amount));
            Assert.That(CampaignEconomy.LoanTotal(1_000_001), Is.EqualTo(1_200_002));
            Assert.That(CampaignEconomy.LoanInstallment(1_200_002), Is.EqualTo(100_001));
            Assert.That(session.Confirm(Preview(session, new(CampaignEconomyAction.Borrow, amount: 1_000_001))), Is.True);
            Assert.That(session.Confirm(Preview(session, new(CampaignEconomyAction.Repay, amount: 100_001))), Is.True);
            session.Reload();
            Assert.That(CampaignEconomy.Read(session.Snapshot()).Loan.PaidTowardDue, Is.EqualTo(100_001));
            for (int i = 1; i <= 12; i++)
            {
                var forecast = session.PreviewAdvance();
                long due = i == 1 ? 0 : i == 12 ? 99_991 : 100_001;
                Assert.That(forecast.InstallmentDue, Is.EqualTo(due));
                Assert.That(forecast.InstallmentPaid, Is.EqualTo(due));
                Assert.That(session.Confirm(forecast), Is.True);
                Assert.That(store.Load(state.Id).Treasury, Is.EqualTo(forecast.ProjectedBalance));
            }
            Assert.That(CampaignEconomy.Read(store.Load(state.Id)).Loan, Is.Null);
            Assert.That(economy.LoanBlock(session.Snapshot()), Is.Null);
        }

        [Test]
        public void StandingBandsControlPricesAndAvailabilityWithoutCappingReputation()
        {
            var state = State();
            state.FactionReputation = new[] { new CampaignFactionStanding { FactionId = "mul:30", Reputation = 1 } };
            var session = NewSession(state);
            var market = economy.Market(state);
            foreach (var (score, percent, tier) in new[] { (-15, 150, 0), (-10, 150, 0), (-9, 150, 1), (-5, 150, 1),
                (-4, 125, 2), (-1, 125, 2), (0, 100, 3), (1, 95, 3), (4, 95, 3), (5, 90, 5), (9, 90, 5), (10, 85, 5), (41, 85, 5) })
            {
                state.FactionReputation[0].Reputation = score;
                Assert.That(economy.OfferPrice(state, market, market.Stock[0]), Is.EqualTo(9_000_000 * percent / 100));
                Assert.That(CampaignEconomyCatalog.AccessBand(score).Tier, Is.EqualTo(tier));
                Assert.That(CampaignEconomyCatalog.Access(score, 5, 1, 30, false), Is.EqualTo(score > -10));
                Assert.That(CampaignEconomyCatalog.Access(score, 5, 5, 29, false), Is.EqualTo(score >= 10));
                Assert.That(CampaignEconomyCatalog.Access(score, 5, 5, 30, false), Is.EqualTo(score >= 5));
                Assert.That(CampaignEconomyCatalog.Access(score, 1, 5, 30, true), Is.EqualTo(score >= 0));
                Assert.That(economy.LoanBlock(state) == null, Is.EqualTo(score >= 1));
            }
            Assert.That(store.Load(state.Id).FactionReputation.Single().Reputation, Is.EqualTo(1));
            Assert.That(session.Snapshot().Revision, Is.Zero);
            state.Career = CampaignCareer.Military;
            Assert.That(economy.LoanBlock(state), Does.Contain("mercenary"));
            Assert.That(new CampaignCalendarEngine().PreviewAction(state,
                economy.Action(new(CampaignEconomyAction.Borrow, amount: 1))).CanConfirm, Is.False);
        }

        [Test]
        public void MarketPurchaseAndRecruitmentPersistAndCannotRepeat()
        {
            var state = State();
            economy.Initialize(state);
            var session = NewSession(state);
            var view = economy.Market(session.Snapshot());
            var reopened = new CampaignSession(store, state.Id, calendar);
            Assert.That(economy.Market(reopened.Snapshot()).Stock.Select(row => row.Id), Is.EqualTo(view.Stock.Select(row => row.Id)));
            var buy = new CampaignEconomyOrder(CampaignEconomyAction.Buy, view.Stock[0].Id);
            var first = Preview(session, buy);
            var competing = Preview(reopened, buy);
            Assert.That(session.Confirm(first), Is.True);
            Assert.That(session.Confirm(first), Is.False);
            Assert.That(reopened.Confirm(competing), Is.False);
            reopened.Reload();
            Assert.That(Preview(reopened, buy).CanConfirm, Is.False);
            var hire = Preview(reopened, new(CampaignEconomyAction.Recruit, view.Stock[1].Id));
            Assert.That(reopened.Confirm(hire), Is.True);
            var result = store.Load(state.Id);
            Assert.That(result.Units.Length, Is.EqualTo(2));
            Assert.That(result.Pilots.Length, Is.EqualTo(2));
            Assert.That(result.Pilots.Last().Id, Is.EqualTo(view.Stock[1].Id));
            Assert.That(economy.Market(result).Stock.All(row => row.Sold), Is.True);
            var next = reopened.PreviewAdvance();
            Assert.That(next.Expenses, Is.EqualTo(2_880_000));
            Assert.That(reopened.Confirm(next), Is.True);
            var nextView = economy.Market(store.Load(state.Id));
            Assert.That(nextView.Month, Is.EqualTo(306102));
            Assert.That(nextView.Stock.Any(row => row.Sold), Is.False);
            Assert.That(nextView.Stock.Select(row => row.Id), Is.Not.EqualTo(view.Stock.Select(row => row.Id)));
        }

        [Test]
        public void WarchestDebtRepaymentTakesPriorityAndKeepsTheSoldUnitsPilot()
        {
            var state = State(0);
            var session = NewSession(state);
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            Assert.That(CampaignEconomy.Read(session.Snapshot()).Debt, Is.EqualTo(1_440_000));
            var sell = Preview(session, new(CampaignEconomyAction.Sell, state.Units[0].Id));
            Assert.That(sell.Income, Is.EqualTo(4_500_000));
            Assert.That(sell.Expenses, Is.EqualTo(1_440_000));
            Assert.That(session.Confirm(sell), Is.True);
            var result = store.Load(state.Id);
            Assert.That(result.Units, Is.Empty);
            Assert.That(result.Pilots.Single().Id, Is.EqualTo(state.CommanderId));
            Assert.That(CampaignEconomy.Read(result).Debt, Is.Zero);
            Assert.That(result.Treasury, Is.EqualTo(3_060_000));
            Assert.That(economy.Maintenance(result), Is.EqualTo(360_000));
        }

        [Test]
        public void RequisitionUsesOneConfirmedMonthlyRollAndChecksRankAdjustments()
        {
            var state = State();
            state.Career = CampaignCareer.Military;
            var session = NewSession(state);
            var roll = Preview(session, new(CampaignEconomyAction.RollRequisition));
            Assert.That(roll.Events.Count(entry => entry.Roll.HasValue), Is.EqualTo(2));
            Assert.That(session.Snapshot().RandomState, Is.EqualTo(state.RandomState));
            Assert.That(session.Confirm(roll), Is.True);
            Assert.That(Preview(session, new(CampaignEconomyAction.RollRequisition)).CanConfirm, Is.False);
            Assert.That(Preview(session, new(CampaignEconomyAction.Requisition, tableShift: 1)).CanConfirm, Is.False);
            Assert.That(session.Confirm(Preview(session, new(CampaignEconomyAction.Requisition))), Is.True);
            Assert.That(Preview(session, new(CampaignEconomyAction.Requisition)).CanConfirm, Is.False);
            Assert.That(store.Load(state.Id).Units.Length, Is.EqualTo(2));
        }

        [Test]
        public void VoluntaryLoanChecksBothReputationsAndDebtDoesNotFundItsInstallments()
        {
            var state = State(0);
            var order = new CampaignEconomyOrder(CampaignEconomyAction.Borrow, amount: 2_400_000);
            var session = NewSession(state);
            Assert.That(Preview(session, order).CanConfirm, Is.False);
            state.FactionReputation = new[] { new CampaignFactionStanding { FactionId = "mul:30", Reputation = 1 } };
            state.GeneralReputation = 0;
            var gated = new CampaignCalendarEngine().PreviewAction(state, economy.Action(order));
            Assert.That(gated.CanConfirm, Is.False);
            state.GeneralReputation = 1;
            state.Id = Guid.NewGuid();
            session = NewSession(state);
            Assert.That(session.Confirm(Preview(session, order)), Is.True);
            Assert.That(Preview(session, order).CanConfirm, Is.False);
            Assert.That(CampaignEconomy.Read(session.Snapshot()).Loan.Balance, Is.EqualTo(2_880_000));
            Assert.That(session.Confirm(Preview(session, new(CampaignEconomyAction.Repay, amount: 120_000))), Is.True);
            var projection = session.PreviewAdvance();
            Assert.That(projection.Events.Single(entry => entry.Label == "Voluntary loan installment").Amount, Is.EqualTo(-120_000));
            Assert.That(projection.InstallmentDue, Is.EqualTo(120_000));
            Assert.That(projection.InstallmentPaid, Is.EqualTo(120_000));
            Assert.That(session.Confirm(projection), Is.True);
            var shortfall = session.PreviewAdvance();
            Assert.That(shortfall.InstallmentDue, Is.EqualTo(240_000));
            Assert.That(shortfall.InstallmentPaid, Is.Zero);
            Assert.That(shortfall.MaintenancePaid, Is.EqualTo(720_000));
            Assert.That(session.Confirm(shortfall), Is.True);
            var result = store.Load(state.Id);
            var accounts = CampaignEconomy.Read(result);
            Assert.That(accounts.Debt, Is.EqualTo(720_000));
            Assert.That(accounts.Loan.Balance, Is.EqualTo(2_640_000));
            Assert.That(accounts.Loan.Defaulted, Is.True);
            Assert.That(result.GeneralReputation, Is.Zero);
            Assert.That(result.FactionReputation.Single().Reputation, Is.Zero);
            Assert.That(result.History.Count(entry => entry.Label.StartsWith("Loan default", StringComparison.Ordinal)), Is.EqualTo(1));
        }

        [Test]
        public void ProlongedWarchestDebtBlocksNewDrawsAndPostsReputationLossOnce()
        {
            var state = State(0);
            var session = NewSession(state);
            for (int i = 0; i < 6; i++) Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var capped = session.PreviewAdvance();
            Assert.That(capped.Blockers, Has.Some.Contains("six-month"));
            Assert.That(session.Confirm(capped), Is.False);
            Assert.That(session.Confirm(Preview(session, new(CampaignEconomyAction.Sell, state.Units[0].Id))), Is.True);
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            Assert.That(session.Snapshot().GeneralReputation, Is.Zero);
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            Assert.That(store.Load(state.Id).History.Count(row => row.Label.Contains("lowered General Reputation")), Is.EqualTo(1));
        }

        [Test]
        public void MilitaryTravelWithoutOrdersCannotChargeOrMoveTheCompany()
        {
            var state = State();
            state.Career = CampaignCareer.Military;
            var session = NewSession(state);
            var graph = new StrategicJumpGraph(new[] { new StrategicSystem { Id = "test", Name = "Test" },
                new StrategicSystem { Id = "other", Name = "Other", X = 25 } });
            var preview = session.PreviewTravel(graph, "other", 1);
            Assert.That(preview.CanConfirm, Is.False);
            Assert.That(session.Confirm(preview), Is.False);
            var saved = store.Load(state.Id);
            Assert.That(saved.LocationSystemId, Is.EqualTo(state.LocationSystemId));
            Assert.That(saved.Treasury, Is.EqualTo(state.Treasury));
            Assert.That(saved.Revision, Is.EqualTo(state.Revision));
        }

        [Test]
        public void WarchestFundsAnEligibleFareWithoutCreatingSpendableCash()
        {
            var state = State(250_000);
            var session = NewSession(state);
            var graph = new StrategicJumpGraph(new[] { new StrategicSystem { Id = "test", Name = "Test" },
                new StrategicSystem { Id = "destination", Name = "Destination", X = 25 } });
            var preview = session.PreviewTravel(graph, "destination", 1);
            Assert.That(preview.Expenses, Is.EqualTo(250_000));
            Assert.That(preview.ProjectedBalance, Is.Zero);
            Assert.That(session.Confirm(preview), Is.True);
            var result = store.Load(state.Id);
            Assert.That(result.LocationSystemId, Is.EqualTo("destination"));
            Assert.That(CampaignEconomy.Read(result).Debt, Is.EqualTo(750_000));
            Assert.That(Preview(session, new(CampaignEconomyAction.Repay, amount: 1)).CanConfirm, Is.False);
        }

        [Test]
        public void MissingEquipmentPvBlocksMaintenanceAndResale()
        {
            var state = State();
            state.Units[0].VariantId = "missing";
            var session = NewSession(state);
            Assert.That(session.PreviewAdvance().CanConfirm, Is.False);
            Assert.That(Preview(session, new(CampaignEconomyAction.Sell, state.Units[0].Id)).CanConfirm, Is.False);
            Assert.That(store.Load(state.Id).Revision, Is.Zero);
        }

        private CampaignSession NewSession(CampaignState state)
        {
            store.Create(state);
            return new CampaignSession(store, state.Id, calendar);
        }

        private CampaignTransition Preview(CampaignSession session, CampaignEconomyOrder order) => session.PreviewAction(economy.Action(order));

        private static CampaignState State(long treasury = 30_000_000)
        {
            var pilot = Guid.NewGuid();
            return new CampaignState
            {
                Id = Guid.NewGuid(), RandomState = 74, CompanyName = "Test Company",
                AllegianceFactionId = "mul:30", Treasury = treasury, Month = 306101, LocationSystemId = "test",
                CommanderId = pilot, Pilots = new[] { new CampaignPilot { Id = pilot, Name = "Officer", Skill = 4 } },
                Units = new[] { new CampaignUnit { Id = Guid.NewGuid(), VariantId = "variant", PilotId = pilot } }
            };
        }

        private sealed class Data : ICampaignEconomyData
        {
            public int? PrintedPv(string variant) => variant == "variant" ? 24 : null;
            public string UnitName(string id) => id;
            public string MarketFaction(CampaignState state) => "mul:30";
            public bool IsOfferLegal(CampaignState state, string faction, CampaignStock offer) => true;
            public CampaignMarket GenerateMarket(CampaignState state, string faction) => new()
            {
                Faction = faction, System = state.LocationSystemId, Month = state.Month,
                Stock = new[] { new CampaignStock { Id = CampaignEconomy.LotId(state.Id, state.Month, "unit"),
                    Price = 9_000_000, Variant = "variant" }, new CampaignStock { Id = CampaignEconomy.LotId(state.Id, state.Month, "pilot"),
                    Price = 3_000_000, Skill = 4, Source = CampaignStockSource.Recruitment } }
            };
            public CampaignPilot Recruit(CampaignState state, CampaignStock stock, string faction) =>
                new() { Id = stock.Id, Name = "New pilot", Skill = stock.Skill, FactionBornId = faction };
            public string Requisition(CampaignState state, int tableDie, int rowDie, out string variant, out bool adapted)
            { variant = "variant"; adapted = false; return null; }
        }
    }
}
