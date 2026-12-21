using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignPersonnelTests
    {
        private string root;
        private CampaignFileStore store;
        private CampaignPersonnel personnel;
        private CampaignCalendarEngine calendar;

        [SetUp]
        public void Prepare()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Personnel-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(root);
            var economy = new CampaignEconomy(new DefinitionData());
            personnel = new CampaignPersonnel(null, economy);
            calendar = new CampaignCalendarEngine(new ICampaignMonthlyRule[] { economy, personnel }, economy);
        }

        [TearDown]
        public void Clean()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void TrainingFromSkillSevenUsesApprovedCostsThenPublishedCumulativeThresholds()
        {
            var state = State(7);
            var session = Session(state);
            var pilot = state.Pilots[0].Id;
            Assert.That(session.Confirm(session.PreviewAction(personnel.ChooseSpecialty(pilot, CampaignCrewSpecialty.Mech))), Is.True);
            Assert.That(session.PreviewAction(personnel.ChooseSpecialty(pilot, CampaignCrewSpecialty.BattleArmor)).CanConfirm, Is.False);
            long[] prices = { 500_000, 1_000_000, 2_000_000, 4_000_000, 5_000_000 };
            for (int i = 0; i < prices.Length; i++)
            {
                var quote = session.PreviewAction(personnel.Train(pilot, CampaignTraining.Skill));
                Assert.That(quote.Expenses, Is.EqualTo(prices[i]));
                Assert.That(session.Confirm(quote), Is.True);
                Assert.That(session.Snapshot().Pilots[0].Skill, Is.EqualTo(6 - i));
            }
            var saved = store.Load(state.Id);
            Assert.That(saved.Treasury, Is.EqualTo(17_500_000));
            Assert.That(CampaignPricing.PilotEpv(saved.Pilots[0].Skill), Is.EqualTo(18));
            var record = CampaignPersonnel.Read(saved).Find(pilot);
            Assert.That(record.PrepCredit, Is.EqualTo(3_500_000));
            Assert.That(record.SkillCredit, Is.EqualTo(9_000_000));
            Assert.That(record.Service.Count(entry => entry.Event == "Skill training"), Is.EqualTo(5));
        }

        [Test]
        public void BattleArmorProgressionStaysSpecializedAndCommandTrainingEscalates()
        {
            var state = State(4);
            var session = Session(state);
            var id = state.Pilots[0].Id;
            Assert.That(session.Confirm(session.PreviewAction(personnel.ChooseSpecialty(id, CampaignCrewSpecialty.BattleArmor))), Is.True);
            var training = session.PreviewAction(personnel.Train(id, CampaignTraining.Skill));
            Assert.That(training.Expenses, Is.EqualTo(2_000_000));
            Assert.That(session.Confirm(training), Is.True);
            Assert.That(session.Snapshot().Pilots[0].Skill, Is.EqualTo(3));
            Assert.That(session.PreviewAction(personnel.ChooseSpecialty(id, CampaignCrewSpecialty.GroundVehicle)).CanConfirm, Is.False);
            var first = session.PreviewAction(personnel.LearnCommand(id, CommandAbility.EspritDeCorps));
            Assert.That(first.Expenses, Is.EqualTo(2_500_000));
            Assert.That(session.Confirm(first), Is.True);
            var second = session.PreviewAction(personnel.LearnCommand(id, CommandAbility.AntiMechTraining));
            Assert.That(second.Expenses, Is.EqualTo(5_000_000));
            Assert.That(session.Confirm(second), Is.True);
            Assert.That(session.Confirm(session.PreviewAction(personnel.SelectCommand(id, CommandAbility.EspritDeCorps))), Is.True);
            Assert.That(personnel.TrackCommand(store.Load(state.Id), new[] { id }), Is.EqualTo(CommandAbility.EspritDeCorps));
            Assert.That(personnel.TrackCommand(store.Load(state.Id), Array.Empty<Guid>()), Is.Null);
            Assert.That(CampaignPersonnelRules.InitiativeCompensation(false, true), Is.EqualTo(1));
            Assert.That(CampaignPersonnelRules.InitiativeCompensation(true, true), Is.Zero);
        }

        [Test]
        public void CombatPaySharesIncludeCasualtiesButPayOnlySurvivorsAndMvpCredit()
        {
            var state = State(4, 4);
            state.PendingActions = new[] { new CampaignPendingAction { Id = "track-1", Label = "Battle" } };
            var session = Session(state);
            var result = new CampaignPersonnelResult
            {
                TrackId = "track-1", CombatPay = 2_500_000, Allocation = 2_000_000, Scale = 1,
                Mvp = state.Pilots[0].Id,
                Pilots = new[] { new CampaignTrackPilot { PilotId = state.Pilots[0].Id, UnitId = state.Units[0].Id,
                    Allocate = new CampaignInvestment(600_000, 600_000, 0) }, new CampaignTrackPilot
                    { PilotId = state.Pilots[1].Id, UnitId = state.Units[1].Id, Destroyed = true, KilledCritical = true } }
            };
            var proposal = session.PreviewAction(personnel.ResolveTrack(result));
            Assert.That(proposal.CanConfirm, Is.True, string.Join(", ", proposal.Blockers));
            Assert.That(proposal.Expenses, Is.EqualTo(1_000_000));
            Assert.That(proposal.Income, Is.EqualTo(2_500_000));
            Assert.That(session.Confirm(proposal), Is.True);
            Assert.That(session.Confirm(proposal), Is.False);
            var loaded = store.Load(state.Id);
            Assert.That(loaded.Treasury, Is.EqualTo(31_500_000));
            Assert.That(loaded.PendingActions, Is.Empty);
            Assert.That(loaded.Units[1].PilotId, Is.Null);
            var ledger = CampaignPersonnel.Read(loaded);
            Assert.That(ledger.Find(state.Pilots[0].Id).CombatEarnings, Is.EqualTo(1_200_000));
            Assert.That(ledger.Find(state.Pilots[1].Id).Dead, Is.True);
            Assert.That(personnel.EdgeForTrack(loaded, loaded.Pilots.Select(pilot => pilot.Id)).Remaining(state.Pilots[0].Id), Is.EqualTo(2));
            Assert.That(session.PreviewAction(personnel.ResolveTrack(result)).CanConfirm, Is.False);
            Assert.That(CampaignPersonnelRules.CombatShare(1_500_000, 3, true), Is.EqualTo(500_000));
        }

        [Test]
        public void BetweenTrackAndMonthlyTreatmentApplyCapsAndDoNotDuplicate()
        {
            var state = State(4);
            var pilot = state.Pilots[0].Id;
            var session = Session(state);
            var track = new CampaignPersonnelResult
            {
                TrackId = "wound", Scale = 1, Pilots = new[] { new CampaignTrackPilot
                    { PilotId = pilot, UnitId = state.Units[0].Id, Stunned = true } }
            };
            Assert.That(session.Confirm(session.PreviewAction(personnel.ResolveTrack(track))), Is.True);
            Assert.That(CampaignPersonnel.Read(session.Snapshot()).Find(pilot).Wounds, Is.EqualTo(3));
            var treatment = session.PreviewAction(personnel.HealBetweenTracks(pilot, track.TrackId));
            Assert.That(treatment.Expenses, Is.EqualTo(300_000));
            Assert.That(session.Confirm(treatment), Is.True);
            Assert.That(session.PreviewAction(personnel.HealBetweenTracks(pilot, track.TrackId)).CanConfirm, Is.False);
            Assert.That(session.Confirm(session.PreviewAction(personnel.ChangeRecovery(pilot))), Is.True);
            var month = session.PreviewAdvance();
            Assert.That(month.Events.Single(entry => entry.Label.StartsWith("Monthly treatment", StringComparison.Ordinal)).Amount,
                Is.EqualTo(-600_000));
            Assert.That(session.Confirm(month), Is.True);
            var record = CampaignPersonnel.Read(store.Load(state.Id)).Find(pilot);
            Assert.That(record.Wounds, Is.Zero);
            Assert.That(record.HealedThisMonth, Is.EqualTo(2));
            Assert.That(record.MonthlyRecovery, Is.True);
        }

        [TestCase(2, CampaignPilotFate.Killed)]
        [TestCase(3, CampaignPilotFate.Killed)]
        [TestCase(4, CampaignPilotFate.Wounded)]
        [TestCase(5, CampaignPilotFate.Wounded)]
        [TestCase(6, CampaignPilotFate.Fit)]
        public void AlphaStrikeWoundTableUsesActualDice(int roll, CampaignPilotFate fate) =>
            Assert.That(CampaignPersonnelRules.Survival(true, false, false, roll), Is.EqualTo(fate));

        [Test]
        public void EdgeIsSortieScopedAndUsesEligibleTriggersWithoutCreatingNaturalTwelves()
        {
            var track = new CampaignEdgeTrack();
            Guid pilot = Guid.NewGuid();
            track.Register(pilot, 4, new[] { CampaignEdgeUse.Nimble, CampaignEdgeUse.CoolantFlush }, true);
            Assert.That(track.AutoEnabled(pilot), Is.True);
            var attack = new CampaignEdgeFacts { Window = CampaignEdgeWindow.AttackAfterDice, OriginalRoll = 11 };
            Assert.That(track.TryApply(pilot, "attack", CampaignEdgeUse.AttackBonus, attack, out var effect), Is.True);
            Assert.That(effect.AttackBonus, Is.EqualTo(1));
            Assert.That(CampaignEdgeTrack.ApplyAttackBonus(11), Is.EqualTo((12, false)));
            Assert.That(track.TryApply(pilot, "attack", CampaignEdgeUse.AttackBonus, attack, out _), Is.False);
            Assert.That(track.TryApply(pilot, "wrong window", CampaignEdgeUse.CoolantFlush, attack, out _), Is.False);
            var movement = new CampaignEdgeFacts { Window = CampaignEdgeWindow.Movement, Sprint = true, SprintedTmm = 3 };
            Assert.That(track.TryApply(pilot, "sprint", CampaignEdgeUse.Nimble, movement, out effect), Is.True);
            Assert.That(effect.Tokens, Is.EqualTo(2));
            Assert.That(effect.CrossEnemyHexes, Is.True);
            Assert.That(track.Remaining(pilot), Is.EqualTo(1));
        }

        private CampaignSession Session(CampaignState state)
        {
            store.Create(state);
            return new CampaignSession(store, state.Id, calendar);
        }

        private static CampaignState State(params int[] skills)
        {
            var pilots = skills.Select((skill, i) => new CampaignPilot { Id = Guid.NewGuid(), Name = "Pilot " + (i + 1),
                Skill = skill, FactionBornId = "mul:30", AllegianceFactionId = "mul:34" }).ToArray();
            return new CampaignState
            {
                Id = Guid.NewGuid(), RandomState = 777, CompanyName = "Personnel company",
                Month = 306101, LocationSystemId = "system", Treasury = 30_000_000, CommanderId = pilots[0].Id,
                Pilots = pilots, Units = pilots.Select(pilot => new CampaignUnit { Id = Guid.NewGuid(),
                    PilotId = pilot.Id, VariantId = "variant" }).ToArray()
            };
        }

        private sealed class DefinitionData : ICampaignEconomyData
        {
            public int? PrintedPv(string variant) => 24;
            public string UnitName(string id) => id;
            public string MarketFaction(CampaignState state) => null;
            public bool IsOfferLegal(CampaignState state, string faction, CampaignStock offer) => false;
            public CampaignMarket GenerateMarket(CampaignState state, string faction) => throw new InvalidOperationException();
            public CampaignPilot Recruit(CampaignState state, CampaignStock stock, string faction) => throw new InvalidOperationException();
            public string Requisition(CampaignState state, int tableDie, int rowDie, out string variant, out bool adapted)
            { variant = null; adapted = false; return "No military stock."; }
        }
    }
}
