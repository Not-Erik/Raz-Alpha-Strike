using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignBattleIntegrationTests
    {
        private string folder;
        private CampaignState original;
        private CampaignFileStore store;
        private CampaignSession session;
        private CampaignContracts contracts;
        private CampaignBattleWorkspace workspace;
        private ArmyBattleSetup setup;

        [SetUp]
        public void Setup()
        {
            folder = Path.Combine(Path.GetTempPath(), "AlphaStrike-campaign-battle-" + Guid.NewGuid().ToString("N"));
            store = new CampaignFileStore(Path.Combine(folder, "Campaign"));
            var pilot = new CampaignPilot { Id = Guid.NewGuid(), Name = "Campaign commander", Skill = 4 };
            var unit = new CampaignUnit { Id = Guid.NewGuid(), PilotId = pilot.Id, VariantId = "test-variant" };
            var track = new ContractTrack { Id = "example-7h-track", Month = 306101, Mission = MissionKind.MeetingEngagement,
                Scale = 1, Seed = 1451, Deployment = new[] { unit.Id } };
            int[] terms = { 7, 7, 8, 8, 11 };
            var contract = new CampaignContract
            {
                Offer = new ContractOffer { Id = "test-contract", Employer = "house", Enemy = "opposition", Focus = "Test",
                    System = "test-world", Terms = terms, Kind = ContractKind.Raid }, Terms = terms, Scale = 1,
                Roster = track.Deployment, Schedule = new[] { 1, 0, 0 }, StartMonth = track.Month, PaidMonths = 1, Tracks = new[] { track }
            };
            original = new CampaignState
            {
                Id = Guid.NewGuid(), Month = track.Month, RandomState = 7, CompanyName = "Campaign mission fixture",
                CommanderId = pilot.Id, LocationSystemId = "test-world", Pilots = new[] { pilot }, Units = new[] { unit }, Treasury = 30_000_000,
                Extensions = new[] { new CampaignExtension { Id = "contracts/registry", Version = 1,
                    Payload = CampaignContracts.Encode(new ContractLedger { Active = contract }) } },
                PendingActions = new[] { new CampaignPendingAction { Id = track.Id, Label = "Battle", RelatedId = contract.Offer.Id } }
            };
            store.Create(original);
            var catalog = new FixtureCatalog();
            var economy = new CampaignEconomy(catalog);
            var personnel = new CampaignPersonnel(null, economy);
            var workshop = new CampaignWorkshop(catalog, economy);
            contracts = new CampaignContracts(null, economy, personnel, workshop);
            workspace = new CampaignBattleWorkspace(store, original, track, null, Path.Combine(folder, "Battles"));
            session = new CampaignSession(store, original.Id);
            var allied = Force(new BattlePilot(pilot.Id, pilot.Name, "", pilot.Skill, Array.Empty<AbilityTag>()),
                FixtureCatalog.Profile().WithCampaignCondition(new CampaignUnitCondition { Armor = 1, FireControl = 1 }));
            allied.CampaignEdge = new CampaignEdgeTrack();
            allied.CampaignEdge.Register(pilot.Id, 2, Array.Empty<CampaignEdgeUse>(), true);
            var enemy = Force(new BattlePilot(Guid.NewGuid(), "Opponent", "", 4, Array.Empty<AbilityTag>()), FixtureCatalog.Profile());
            setup = new ArmyBattleSetup(allied, enemy, MissionTemplates.Create(track.Mission, Team.Allied, ForceScale.Scale1, track.Seed, 3),
                MapSize.Small, new ArmyAutomation(ArmyPlayback.Manual, AiDifficulty.Normal, AiDifficulty.Normal, (uint)track.Seed, 1, false, false))
            {
                Mode = TacticalMode.Skirmish,
                Rules = new ArmyBuilderView.RuleState(AttackMethod.Standard, true, true, true, true, true, OptionalBattleRules.All),
                CampaignWeather = new CampaignWeather(BattlefieldTemperature.Cold, BattlefieldAtmosphere.Thin, .85m)
            };
        }

        [TearDown]
        public void Cleanup() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        [Test]
        public void ResolvedBattleRoundTripsAndSettlesOnlyOnce()
        {
            var full = AutomatedBattleFactory.Create(setup.BoardSize, setup.Mission, setup.Force(Team.Allied).ForSimulation(),
                setup.Force(Team.Enemy).ForSimulation(), workspace.Seed, AiDifficulty.Normal, AiDifficulty.Normal,
                campaignWeather: setup.CampaignWeather);
            Assert.That(full.Turn.CheckpointMap.Environment.Gravity, Is.EqualTo(.85m));
            for (int i = 0; i < 40; i++)
            {
                Assert.That(full.Step(), Is.True);
                if (full.Turn.Number == 2 && full.Turn.CanCheckpoint) break;
            }
            var starting = full.Turn.Mission.Results.Single(row => row.Unit.Team == Team.Allied);
            Assert.That(starting.Unit.Readout.Received(CriticalKind.FireControl), Is.EqualTo(1));
            var graph = BattleCheckpointCodec.CaptureText(full.Turn, full);
            var reload = BattleCheckpointCodec.RestoreText(graph, typeof(BattleTurn), typeof(AutomatedBattle));
            var restored = (AutomatedBattle)reload[1];
            restored.Turn.ReconnectCheckpoint();
            restored.ReconnectCheckpoint(null, null, null);
            var resumedUnit = restored.Turn.Mission.Results.Single(row => row.Unit.Team == Team.Allied).Unit;
            Assert.That(restored.Turn.CampaignEdgeRemaining(resumedUnit), Is.EqualTo(full.Turn.CampaignEdgeRemaining(starting.Unit)));
            Assert.That(restored.Turn.AutomatesCampaignEdge(resumedUnit), Is.True);
            while (full.Step()) { }
            while (restored.Step()) { }
            Assert.That(restored.Status, Is.EqualTo(AutomatedBattleStatus.Completed), restored.Result().Detail);
            Assert.That(restored.Result().StateFingerprint, Is.EqualTo(full.Result().StateFingerprint));
            var report = workspace.Complete(restored.Turn, setup.Force(Team.Allied));
            Assert.That(workspace.ReadResult().Vp, Is.EqualTo(report.Vp));
            var settlement = session.PreviewAction(contracts.Settle(report.ForSettlement(original)));
            Assert.That(settlement.CanConfirm, Is.True, string.Join("; ", settlement.Blockers));
            Assert.That(store.Load(original.Id).Revision, Is.Zero);
            Assert.That(session.Confirm(settlement), Is.True);
            Assert.That(session.Confirm(settlement), Is.False);
            var saved = store.Load(original.Id);
            Assert.That(CampaignContracts.Current(saved).Tracks.Single().Outcome, Is.Not.EqualTo(TrackOutcome.Pending));
            Assert.That(CampaignWorkshop.Read(saved).SettledTracks, Does.Contain(workspace.Track));
            Assert.That(CampaignPersonnel.Read(saved).SettledTracks, Does.Contain(workspace.Track));
            Assert.Throws<InvalidOperationException>(() => workspace.EnsureCurrent());
        }

        [UnityTest]
        public IEnumerator StandaloneSceneLaunchResumesTheCampaignCheckpoint()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            yield return null;
            var scene = Object.FindAnyObjectByType<BattlefieldView>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var start = typeof(BattlefieldView).GetMethod("BeginCampaignBattle", flags);
            Assert.That(start.Invoke(scene, new object[] { workspace, setup, false }), Is.Null);
            var units = (BattlefieldUnits)typeof(BattlefieldView).GetField("units", flags).GetValue(scene);
            var initial = units.Turn;
            Assert.That(initial.CheckpointMap.Environment.Gravity, Is.EqualTo(.85m));
            Assert.That(workspace.HasCheckpoint, Is.True);
            typeof(BattlefieldView).GetField("campaignBattle", flags).SetValue(scene, null);
            Assert.That(start.Invoke(scene, new object[] { workspace, null, false }), Is.Null);
            Assert.That(units.Turn, Is.Not.SameAs(initial));
            Assert.That(units.Turn.CheckpointMap.Environment.Temperature, Is.EqualTo(BattlefieldTemperature.Cold));
            Assert.That(units.Turn.Number, Is.EqualTo(initial.Number));
            typeof(BattlefieldView).GetField("campaignBattle", flags).SetValue(scene, null);
        }

        [Test]
        public void ApprovedNaturalTwelveUsesTheIndependentBaseBeforeModifiers()
        {
            for (int die = 10; die <= 12; die++)
                Assert.That(ContractRules.Initial(ContractTerm.Command, die, ContractKind.Raid, ContractEmployer.Noble), Is.EqualTo(11));
            Assert.That(ContractRules.Initial(ContractTerm.Command, 12, ContractKind.Invasion, ContractEmployer.House), Is.EqualTo(7));
        }

        [Test]
        public void SalvageSettlementCreditsPrintedPvAndSellsRecoverableConditionOnce()
        {
            var unit = original.Units.Single();
            var result = new CampaignTrackResult
            {
                Track = workspace.Track, Objectives = 1, TotalObjectives = 1, Vp = 2,
                Equipment = new[] { new WorkshopBattleDamage { UnitId = unit.Id, Participated = true } },
                Personnel = new CampaignPersonnelResult
                {
                    Pilots = new[] { new CampaignTrackPilot { UnitId = unit.Id, PilotId = unit.PilotId.Value } }
                },
                Salvage = new[] {
                    new CampaignSalvageCandidate { Side = Team.Enemy, Slot = 0, Variant = unit.VariantId,
                        Name = "Recoverable", PrintedPv = 40, Cause = TacticalLoss.CriticalDestroyed, Departure = MissionDeparture.Destroyed },
                    new CampaignSalvageCandidate { Side = Team.Enemy, Slot = 1, Variant = unit.VariantId,
                        Name = "Crash", PrintedPv = 40, Cause = TacticalLoss.Crash, Departure = MissionDeparture.Destroyed }
                }
            };
            var finish = session.PreviewAction(contracts.Settle(result));
            Assert.That(finish.CanConfirm, Is.True, string.Join("; ", finish.Blockers));
            Assert.That(session.Confirm(finish), Is.True);
            Assert.That(session.Confirm(finish), Is.False);
            var contract = CampaignContracts.Current(store.Load(original.Id));
            var track = contract.Tracks.Single();
            Assert.That(track.SalvageShare, Is.EqualTo(4_000_000));
            Assert.That(CampaignContracts.SalvageCredit(40, -2), Is.EqualTo(2_000_000));
            var lot = track.SalvageLots.Single();
            Assert.That(lot.Price, Is.EqualTo(CampaignPricing.Resale(CampaignPricing.EquipmentEpv(40))));
            var buy = session.PreviewAction(contracts.ClaimSalvage(contract.Offer.Id, track.Id, lot.Id));
            Assert.That(buy.CanConfirm, Is.True, string.Join("; ", buy.Blockers));
            Assert.That(session.Confirm(buy), Is.True);
            Assert.That(session.Confirm(buy), Is.False);
            var saved = store.Load(original.Id);
            Assert.That(saved.Units.Count(item => item.Id == lot.Id), Is.EqualTo(1));
            Assert.That(CampaignWorkshop.TrackCondition(saved, lot.Id).Damage, Is.EqualTo(CampaignRepairLevel.RecoverableDestroyed));
            Assert.That(session.PreviewAction(contracts.ClaimSalvage(contract.Offer.Id, track.Id, lot.Id)).CanConfirm, Is.False);
        }

        [Test]
        public void TerrainRelocationPreservesProtectedCellsAndRoundsDistanceDown()
        {
            var map = MapDocument.Blank(MapSize.Small);
            var source = Hex.FromOffset(8, 8);
            var reserve = source.Neighbor(HexDirection.North);
            var road = source.Neighbor(HexDirection.South);
            map.cells[map.Index(source)] = new MapCell(new Tile("woods", 0));
            map.cells[map.Index(road)].roadPorts = 9;
            var first = CampaignBattlePlan.Relocate(map, new[] { reserve }, 1, 3, 14, out int count);
            Assert.That(count, Is.EqualTo(1));
            var target = first.HexAt(Array.FindIndex(first.cells, cell => cell.terrain == "woods"));
            Assert.That(target.Distance(source), Is.EqualTo(1));
            Assert.That(target, Is.Not.EqualTo(reserve));
            Assert.That(first.cells[first.Index(road)].roadPorts, Is.EqualTo(9));
            Assert.That(map.cells[map.Index(source)].terrain, Is.EqualTo("woods"));
            var another = CampaignBattlePlan.Relocate(map, new[] { reserve }, 1, 3, 14, out _);
            Assert.That(another.cells, Is.EqualTo(first.cells));
            CampaignBattlePlan.Relocate(map, Array.Empty<Hex>(), 1, 1, 14, out int unchanged);
            Assert.That(unchanged, Is.Zero);
        }

        private static ArmyBattleForce Force(BattlePilot pilot, UnitDefinition unit) => new(new[] { unit }, new[] { pilot }, 0,
            Array.Empty<int>(), Array.Empty<CommandAbility>(), 0, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[1]);

        private sealed class FixtureCatalog : IWorkshopCatalog, ICampaignEconomyData
        {
            internal static UnitDefinition Profile() => new("test-variant", "Test BattleMech", 10,
                new UnitProfile("Test", UnitKind.BattleMech, false, 40, 4, 2, 1, "3", "2", "1", 0, 5, 4));
            public bool TryEquipment(string variant, out WorkshopEquipment equipment)
            { equipment = new WorkshopEquipment("test", "Test", 50, false, false, Profile()); return true; }
            public IEnumerable<string> Variants(string chassis) => Array.Empty<string>();
            public bool RefitEligible(CampaignState campaign, string variant, string faction) => false;
            public bool PilotCompatible(CampaignState campaign, CampaignUnit unit, string variant) => true;
            public bool Facility(CampaignState campaign, WorkshopEquipment equipment) => false;
            public int? PrintedPv(string variant) => 40;
            public string UnitName(string variant) => variant;
            public string MarketFaction(CampaignState campaign) => null;
            public CampaignMarket GenerateMarket(CampaignState campaign, string faction) => null;
            public bool IsOfferLegal(CampaignState campaign, string faction, CampaignStock stock) => false;
            public CampaignPilot Recruit(CampaignState campaign, CampaignStock stock, string faction) => default;
            public string Requisition(CampaignState campaign, int table, int row, out string variant, out bool adapted)
            { variant = null; adapted = false; return "Unavailable"; }
        }
    }
}
