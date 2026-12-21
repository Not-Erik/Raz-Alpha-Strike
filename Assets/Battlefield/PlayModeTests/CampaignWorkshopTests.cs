using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignWorkshopTests
    {
        private string directory;
        private CampaignFileStore store;
        private CampaignSession session;
        private CampaignWorkshop workshop;
        private CampaignPersonnel personnel;
        private CampaignState initial;
        private WorkshopCatalog catalog;
        private Guid Id(int index) => initial.Units[index].Id;

        [SetUp]
        public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "AlphaStrike-Workshop-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(directory);
            catalog = new WorkshopCatalog();
            var economy = new CampaignEconomy(catalog);
            personnel = new CampaignPersonnel(null, economy);
            workshop = new CampaignWorkshop(catalog, economy);
            var pilot = new CampaignPilot { Id = Guid.NewGuid(), Name = "Test pilot", Skill = 4 };
            initial = new CampaignState { CompanyName = "Workshop fixture", Id = Guid.NewGuid(), RandomState = 777,
                LocationSystemId = "world", Month = 306112, Treasury = 30_000_000, CommanderId = pilot.Id, Pilots = new[] { pilot },
                Units = new[] { "basic", "omni", "vehicle", "energy" }.Select((variant, index) => new CampaignUnit
                    { Id = Guid.NewGuid(), VariantId = variant, PilotId = index == 0 ? pilot.Id : null }).ToArray() };
            store.Create(initial);
            session = new CampaignSession(store, initial.Id, new CampaignCalendarEngine(
                new ICampaignMonthlyRule[] { personnel, economy, workshop }, economy));
        }

        [TearDown]
        public void Clean() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        [Test]
        public void RepairRoundingAppliesPerModifierBeforeCurrencyConversion()
        {
            Assert.That(CampaignMaintenanceRules.RepairCost(35, CampaignRepairLevel.Armor, false, false), Is.EqualTo(175_000));
            Assert.That(CampaignMaintenanceRules.RepairCost(35, CampaignRepairLevel.Armor, true, true), Is.EqualTo(140_000));
            Assert.That(CampaignMaintenanceRules.RepairCost(1, CampaignRepairLevel.Armor, true, true), Is.EqualTo(10_000));
            Assert.That(CampaignMaintenanceRules.RepairCost(1, CampaignRepairLevel.Armor, false, true), Is.EqualTo(10_000));
        }

        [Test]
        public void RefitFacilityRequiresKnownThresholdsAndRespectsExplicitRecords()
        {
            int date = CampaignCalendar.FirstDay(306112);
            var tech = new StrategicFact { Key = "technology", Body = 0, Values = new[] { "3" } };
            var industry = new StrategicFact { Key = "industry", Body = 0, Values = new[] { "3" } };
            var world = new StrategicSystem { Id = "world", Primary = 0, Facts = new[] { tech } };
            Assert.That(CampaignWorkshopCatalog.SupportsConventionalRefit(world, date), Is.False);
            world.Facts = new[] { tech, industry };
            Assert.That(CampaignWorkshopCatalog.SupportsConventionalRefit(world, date), Is.True);
            industry.Values = new[] { "2" };
            Assert.That(CampaignWorkshopCatalog.SupportsConventionalRefit(world, date), Is.False);
            world.Facts = new[] { new StrategicFact { Key = "repairFacility", Body = 0, Values = new[] { "yes" }, Evidence = StrategicEvidence.Override } };
            Assert.That(CampaignWorkshopCatalog.SupportsConventionalRefit(world, date), Is.True);
            world.Connector = true;
            Assert.That(CampaignWorkshopCatalog.SupportsConventionalRefit(world, date), Is.False);
        }

        [Test]
        public void ImmediateAndMonthlyRepairsUseOnlyHighestCategoryAndCanRunConcurrently()
        {
            Apply(workshop.RecordTrack("battle", "contract", new[]
            {
                new WorkshopBattleDamage { UnitId = Id(0), Armor = 3, Structure = 1, FireControl = 1, Participated = true },
                new WorkshopBattleDamage { UnitId = Id(1), Armor = 1, Structure = 1 },
                new WorkshopBattleDamage { UnitId = Id(2), Motive = 1 },
                new WorkshopBattleDamage { UnitId = Id(3), Armor = 4, Structure = 2, Crippled = true }
            }));
            Assert.That(Apply(workshop.Repair(Id(0))).Expenses, Is.EqualTo(1_000_000));
            Assert.That(Apply(workshop.Repair(Id(1))).Expenses, Is.EqualTo(1_500_000));
            Assert.That(Apply(workshop.Repair(Id(2))).Expenses, Is.EqualTo(100_000));
            Assert.That(Apply(workshop.Repair(Id(3))).Expenses, Is.EqualTo(1_500_000));
            var saved = store.Load(initial.Id);
            Assert.That(CampaignWorkshop.DeploymentBlock(saved, Id(0)), Does.Contain("3062-01"));
            Assert.That(CampaignWorkshop.DeploymentBlock(saved, Id(1)), Is.Null);
            Assert.That(CampaignWorkshop.BlocksSale(saved, Id(2)), Is.False);
            Assert.That(CampaignWorkshop.BlocksSale(saved, Id(3)), Is.True);
            Assert.That(saved.Activities, Has.Length.EqualTo(2));
            Assert.That(session.PreviewAction(workshop.Repair(Id(0))).CanConfirm, Is.False);
            var month = session.PreviewAdvance();
            Assert.That(month.Events.Count(row => row.Label == "Workshop work completed"), Is.EqualTo(2));
            Assert.That(session.Confirm(month), Is.True);
            Assert.That(session.Confirm(month), Is.False);
            saved = store.Load(initial.Id);
            Assert.That(saved.Activities, Is.Empty);
            Assert.That(CampaignWorkshop.BlocksSale(saved, Id(3)), Is.False);
            Assert.That(CampaignWorkshop.TrackCondition(saved, Id(0)).Damage, Is.EqualTo(CampaignRepairLevel.Fit));
            Assert.That(CampaignWorkshop.TrackCondition(saved, Id(0)).StandardLoaded, Is.False);
        }

        [Test]
        public void WorkshopOrdersRunAlongsideMonthlyPersonnelRecovery()
        {
            var pilot = initial.Pilots[0].Id;
            Apply(personnel.ResolveTrack(new CampaignPersonnelResult
            {
                TrackId = "injury", Scale = 1, Pilots = new[] { new CampaignTrackPilot { PilotId = pilot, UnitId = Id(0), Stunned = true } }
            }));
            Apply(personnel.ChangeRecovery(pilot));
            Apply(workshop.RecordTrack("injury", "contract", new[] { new WorkshopBattleDamage { UnitId = Id(0), Structure = 1 } }));
            Apply(workshop.Repair(Id(0)));
            var month = session.PreviewAdvance();
            Assert.That(month.Events.Any(row => row.Label == "Workshop work completed"), Is.True);
            Assert.That(month.Events.Any(row => row.Label.StartsWith("Monthly treatment", StringComparison.Ordinal)), Is.True);
            Assert.That(session.Confirm(month), Is.True);
            var saved = store.Load(initial.Id);
            Assert.That(CampaignPersonnel.Read(saved).Find(pilot).Wounds, Is.EqualTo(1));
            Assert.That(CampaignWorkshop.BlocksSale(saved, Id(0)), Is.False);
        }

        [Test]
        public void RearmingRestoresWeaponDamageWithoutTreatingAmmoShortageAsCripplingDamage()
        {
            Apply(workshop.RecordTrack("battle", null, new[]
            {
                new WorkshopBattleDamage { UnitId = Id(0), Participated = true },
                new WorkshopBattleDamage { UnitId = Id(3), Participated = true }
            }));
            var loaded = store.Load(initial.Id);
            Assert.That(CampaignWorkshop.TrackCondition(loaded, Id(3)).StandardLoaded, Is.True);
            var unit = loaded.Units[0];
            catalog.TryEquipment(unit.VariantId, out var source);
            var supply = CampaignWorkshop.Supply(loaded, unit, source.Definition);
            Assert.That(source.Definition.Profile.HasRatedAbility("SRM"), Is.True);
            Assert.That(supply.Profile.HasRatedAbility("SRM"), Is.False);
            Assert.That(supply.Profile.HasAbility("ECM"), Is.True);
            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            Assert.That(roster.TryPlace(supply, Team.Allied, new Hex(0, 0), HexDirection.North, out var tactical), Is.True);
            Assert.That(tactical.WeaponDamage(WeaponRange.Short).Points, Is.EqualTo(2));
            Assert.That(tactical.WeaponDamage(WeaponRange.Medium).ToString(), Is.EqualTo("0"));
            Assert.That(tactical.WeaponDamage(WeaponRange.Long).ToString(), Is.EqualTo("0"));
            Assert.That(BattleTurn.Crippled(tactical), Is.False);
            Assert.That(Apply(workshop.Rearm(unit.Id, SpecialMunitions.None, ArtilleryAmmo.Standard)).Expenses, Is.EqualTo(200_000));
            Assert.That(CampaignWorkshop.Supply(store.Load(initial.Id), unit, source.Definition).CampaignUnrearmed, Is.False);
            Assert.That(session.PreviewAction(workshop.Rearm(unit.Id, SpecialMunitions.None, ArtilleryAmmo.Standard)).CanConfirm, Is.False);
        }

        [Test]
        public void AlternateReloadsCostOneMillionEachAndRestoreOnlySelectedCompatibleLoads()
        {
            Assert.That(session.PreviewAction(workshop.Rearm(Id(0), SpecialMunitions.Precision, ArtilleryAmmo.Standard)).CanConfirm, Is.False);
            Assert.That(Apply(workshop.Rearm(Id(0), SpecialMunitions.Inferno, ArtilleryAmmo.Standard)).Expenses, Is.EqualTo(1_000_000));
            Apply(workshop.RecordTrack("battle", "contract", new[] { new WorkshopBattleDamage { UnitId = Id(0), Participated = true } }));
            var saved = store.Load(initial.Id);
            var unit = saved.Units[0];
            catalog.TryEquipment(unit.VariantId, out var source);
            Assert.That(CampaignWorkshop.Supply(saved, unit, source.Definition).Munitions, Is.EqualTo(SpecialMunitions.None));
            Assert.That(Apply(workshop.Rearm(unit.Id, SpecialMunitions.Inferno, ArtilleryAmmo.Standard)).Expenses, Is.EqualTo(1_200_000));
            saved = store.Load(initial.Id);
            Assert.That(CampaignWorkshop.Supply(saved, unit, source.Definition).Munitions, Is.EqualTo(SpecialMunitions.Inferno));
            Assert.That(CampaignWorkshop.Read(saved).Expenses.Single().BaseAmount, Is.EqualTo(1_200_000));
        }

        [Test]
        public void SeparateContractExpensesCanBeReimbursedOnlyOnceByTheirOwner()
        {
            Apply(workshop.RecordTrack("combat", "contract", new[] {
                new WorkshopBattleDamage { UnitId = Id(0), Armor = 1, Participated = true } }));
            Assert.That(session.PreviewAction(workshop.RecordTrack("combat", "contract", Array.Empty<WorkshopBattleDamage>())).CanConfirm, Is.False);
            Apply(workshop.Repair(Id(0)));
            Apply(workshop.Rearm(Id(0), SpecialMunitions.None, ArtilleryAmmo.Standard));
            var bills = CampaignWorkshop.Read(store.Load(initial.Id)).Expenses;
            var repair = bills.Single(row => row.Kind == WorkshopExpenseKind.Repair);
            var ammo = bills.Single(row => row.Kind == WorkshopExpenseKind.Rearm);
            Assert.That(session.PreviewAction(workshop.Reimburse("wrong", repair.Id, WorkshopSupport.Straight, 50)).CanConfirm, Is.False);
            Assert.That(Apply(workshop.Reimburse("contract", repair.Id, WorkshopSupport.Straight, 50)).Income, Is.EqualTo(125_000));
            Assert.That(Apply(workshop.Reimburse("contract", ammo.Id, WorkshopSupport.Battle, 10)).Income, Is.EqualTo(200_000));
            Assert.That(session.PreviewAction(workshop.Reimburse("contract", repair.Id, WorkshopSupport.Battle, 100)).CanConfirm, Is.False);
        }

        [Test]
        public void OmniRequiresEligibleIntactChassisPreservesStableIdentityAndLeavesAmmunitionDepleted()
        {
            Apply(workshop.RecordTrack("battle", null, new[] { new WorkshopBattleDamage { UnitId = Id(1), Armor = 1, Participated = true } }));
            Assert.That(session.PreviewAction(workshop.Refit(Id(1), "omni-alt")).CanConfirm, Is.False);
            Apply(workshop.Repair(Id(1)));
            Assert.That(session.PreviewAction(workshop.Refit(Id(1), "omni-locked")).CanConfirm, Is.False);
            Assert.That(session.PreviewAction(workshop.Refit(Id(1), "vehicle")).CanConfirm, Is.False);
            Assert.That(Apply(workshop.Refit(Id(1), "omni-alt")).Expenses, Is.EqualTo(250_000));
            var state = store.Load(initial.Id);
            Assert.That(state.Units.Single(unit => unit.Id == Id(1)).VariantId, Is.EqualTo("omni-alt"));
            Assert.That(CampaignWorkshop.TrackCondition(state, Id(1)).StandardLoaded, Is.False);
        }

        [Test]
        public void ConventionalRefitUsesCurrentPriceDeniesRefundAndCompletesAfterMonthWithSameCrew()
        {
            var action = workshop.Refit(Id(0), "basic-better");
            Assert.That(session.PreviewAction(action).CanConfirm, Is.False);
            long original = CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(24));
            long improved = CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(28));
            Assert.That(Apply(workshop.Refit(Id(0), "basic-better", contractFacility: true)).Expenses,
                Is.EqualTo(original / 4 + improved - original));
            Assert.That(CampaignWorkshop.DeploymentBlock(store.Load(initial.Id), Id(0)), Does.Contain("3062-01"));
            Assert.That(session.Confirm(session.PreviewAdvance()), Is.True);
            var unit = store.Load(initial.Id).Units.Single(row => row.Id == Id(0));
            Assert.That(unit.VariantId, Is.EqualTo("basic-better"));
            Assert.That(unit.PilotId, Is.EqualTo(initial.Pilots[0].Id));
            Assert.That(Apply(workshop.Refit(Id(0), "basic", contractFacility: true)).Expenses, Is.EqualTo(improved / 4));
        }

        [Test]
        public void SalvageRecoveryPreviewUsesActualSeededDiceAndLeavesSaveUnchanged()
        {
            var action = workshop.RecordTrack("roll", "contract", new[]
                { new WorkshopBattleDamage { UnitId = Id(0), Structure = 4, Destroyed = true } });
            var first = session.PreviewAction(action);
            var replay = session.PreviewAction(action);
            Assert.That(first.Events.Where(row => row.Kind == CampaignEventKind.Roll).Count(), Is.EqualTo(2));
            Assert.That(replay.Events, Is.EqualTo(first.Events));
            Assert.That(store.Load(initial.Id).RandomState, Is.EqualTo(initial.RandomState));
            Assert.That(session.Confirm(first), Is.True);
            Assert.That(session.Confirm(replay), Is.False);
        }

        [Test]
        public void CrashRemovesEquipmentWhileRecoverableDestructionPreservesItAndUsesHighestRepairCost()
        {
            var result = new[]
            {
                new WorkshopBattleDamage { UnitId = Id(0), Structure = 4, Destroyed = true, AutomaticRecovery = true },
                new WorkshopBattleDamage { UnitId = Id(2), Structure = 4, Destroyed = true, Crash = true }
            };
            Apply(workshop.RecordTrack("battle", "contract", result));
            var saved = store.Load(initial.Id);
            Assert.That(saved.Units.Any(unit => unit.Id == Id(2)), Is.False);
            Assert.That(saved.Pilots.Any(pilot => pilot.Id == initial.Pilots[0].Id), Is.True);
            Assert.That(CampaignWorkshop.DeploymentBlock(saved, Id(0)), Does.Contain("recovery"));
            Assert.That(Apply(workshop.Repair(Id(0))).Expenses, Is.EqualTo(2_500_000));
            var loss = CampaignWorkshop.Read(saved).Expenses.Single(row => row.Kind == WorkshopExpenseKind.Loss);
            Assert.That(session.PreviewAction(workshop.Reimburse("contract", loss.Id, WorkshopSupport.Straight, 75)).CanConfirm, Is.False);
            Assert.That(Apply(workshop.Reimburse("contract", loss.Id, WorkshopSupport.Battle, 50)).Income,
                Is.EqualTo(CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(24)) / 2));
        }

        private CampaignTransition Apply(ICampaignMonthlyRule action)
        {
            var proposal = session.PreviewAction(action);
            Assert.That(proposal.CanConfirm, Is.True, string.Join("; ", proposal.Blockers));
            Assert.That(session.Confirm(proposal), Is.True);
            return proposal;
        }

        private sealed class WorkshopCatalog : IWorkshopCatalog, ICampaignEconomyData
        {
            public bool TryEquipment(string variant, out WorkshopEquipment equipment)
            {
                bool vehicle = variant == "vehicle";
                bool omni = variant.StartsWith("omni", StringComparison.Ordinal);
                var profile = new UnitProfile(variant, vehicle ? UnitKind.CombatVehicle : UnitKind.BattleMech, false, variant == "basic-better" ? 28 : 24, 4, 2, 1,
                    "3", "1", "0*", 0, 4, 4, new[] { new AbilityTag(variant == "energy" ? "ENE" : "SRM1/1/-", "fixture"),
                        new AbilityTag("ECM", "fixture") }, motive: vehicle ? GroundMotive.Tracked : GroundMotive.Mech);
                equipment = new WorkshopEquipment(vehicle ? "truck" : omni ? "omni chassis" : "mech", variant,
                    vehicle ? 40 : 50, omni, omni, new UnitDefinition(variant, variant, 8, profile));
                return true;
            }

            public bool RefitEligible(CampaignState state, string variant, string contractFaction) => !variant.EndsWith("-locked", StringComparison.Ordinal);
            public bool Facility(CampaignState state, WorkshopEquipment equipment) => false;
            public bool PilotCompatible(CampaignState state, CampaignUnit unit, string variant) => true;
            public IEnumerable<string> Variants(string chassis) => Array.Empty<string>();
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
