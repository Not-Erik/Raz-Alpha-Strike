using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class TacticalBattleTests
    {
        private string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Tactical-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [Test]
        public void SandboxRestrictionsAreIndependentAndImplementationLocksRemain()
        {
            var catalog = Catalog();
            var force = new ArmyDraft(catalog) { Year = 3061, FactionId = "mul:34", Historical = true, FactionRestriction = false };
            Assert.That(force.SelectionBlock("other"), Is.Null);
            force.FactionRestriction = true;
            Assert.That(force.SelectionBlock("other"), Does.Contain("UnlistedInEra"));
            force.Historical = false;
            Assert.That(force.SelectionBlock("late"), Is.Null, "Faction membership can be checked without the battle year.");
            Assert.That(force.SelectionBlock("locked"), Is.Not.Null);
            force.FactionRestriction = false;
            Assert.That(force.SelectionBlock("other"), Is.Null);
            Assert.That(force.SelectionBlock("locked"), Is.Not.Null);
            Assert.That(force.TryAdd("early", out _), Is.Null);
            force.CustomCapacity = 1;
            force.CustomBudget = 1;
            force.PvRestriction = true;
            force.CapacityRestriction = true;
            var rules = new ArmySetupRules(true, true, true, true);
            Assert.That(force.Blocks(rules), Has.Some.Contains("Over the PV limit"));
            Assert.That(force.Blocks(rules), Has.Some.Contains("Capacity"));
            force.PvRestriction = false;
            Assert.That(force.Blocks(rules), Has.None.Contains("Over the PV limit"));
            Assert.That(force.Blocks(rules), Has.Some.Contains("Capacity"));
            force.CapacityRestriction = false;
            Assert.That(force.Blocks(rules), Is.Empty);
        }

        [Test]
        public void QuickForceGenerationUsesTrackLimitsAndRepeatsFromSeed()
        {
            var catalog = Catalog();
            var drafts = new[] { Force(catalog, 0), Force(catalog, 0) };
            foreach (var draft in drafts) { draft.Scale = ForceScale.Scale1; draft.Historical = true; }
            var mission = MissionTemplates.Create(MissionKind.IndividualDuel, Team.Enemy, ForceScale.Scale1);
            var rules = new ArmySetupRules(true, true, true, true);
            Assert.That(ArmyBuilderView.TryQuickForces(drafts, mission, rules, new System.Random(39), out var first, out var issue), Is.True, issue);
            Assert.That(ArmyBuilderView.TryQuickForces(drafts, mission, rules, new System.Random(39), out var second, out issue), Is.True, issue);
            for (int side = 0; side < 2; side++)
            {
                Assert.That(first[side].Slots.Count, Is.EqualTo(1));
                Assert.That(first[side].Slots.Select(slot => (slot.VariantId, slot.Pilot.Name, slot.Pilot.Callsign)),
                    Is.EqualTo(second[side].Slots.Select(slot => (slot.VariantId, slot.Pilot.Name, slot.Pilot.Callsign))));
                Assert.That(first[side].TotalPv, Is.LessThanOrEqualTo(100));
                Assert.That(first[side].SupportBudget, Is.EqualTo(ForceScaleDefinition.For(ForceScale.Scale1).Value.AvailableBsp(first[side].TotalPv)));
            }
        }

        [UnityTest]
        public IEnumerator MenuWorkflowsDeployPersistAndRematch()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var hud = Field<PrototypeHud>(view, "hud");
            var catalog = Catalog();
            hud.ConfigureUnitBrowser(catalog);
            MainMenuTestNavigation.Open();
            Assert.That(Button("Custom Battle"), Is.Not.Null);
            Assert.That(GameObject.Find("Skirmish"), Is.Null);
            Assert.That(GameObject.Find("Sandbox"), Is.Null);

            var maps = new MapLibrary(Path.Combine(root, "Maps"), new[] { "clear", "water", "rough", "woods" });
            var library = new ArmyLibrary(Path.Combine(root, "Armies"));
            var blue = Force(catalog, 1).ToFile(Guid.NewGuid(), "Saved Blue");
            var red = Force(catalog, 2).ToFile(Guid.NewGuid(), "Saved Red");
            library.Save(blue);
            library.Save(red);

            hud.OpenTacticalBuilder(TacticalMode.Skirmish, maps, null, root, library);
            Click("Catalog details");
            Assert.That(GameObject.Find("Close Unit Browser"), Is.Not.Null);
            Click("Close Unit Browser");
            Click("Battle setup preset");
            Pick("Custom · Configurable restrictions and limits");
            Assert.That(Button("Battle setup preset").GetComponentInChildren<HudText>().text, Is.EqualTo("Setup · Custom"));
            Click("Battle setup preset");
            Pick("Standard · Historical and scale limits");
            Click("Sandbox PV limit"); // The reused action opens Quick Battle in Skirmish.
            var deploy = Button("Deploy mission");
            Assert.That(deploy.interactable, Is.True);
            deploy.onClick.Invoke();
            var first = Field<ArmyBattleSetup>(view, "constructedBattle");
            Assert.That(first.Mode, Is.EqualTo(TacticalMode.Skirmish));
            Assert.That(first.Generated, Is.Not.Null);
            Assert.That(first.Automation.AlliedAi, Is.False);
            Assert.That(first.Automation.EnemyAi, Is.True);
            var skirmish = TacticalDraftFile.Read(Path.Combine(root, "Skirmish.json"), TacticalMode.Skirmish, maps);
            Assert.That(skirmish.Historical, Is.True);
            Assert.That(skirmish.MapRecipe.Seed, Is.EqualTo(first.Generated.Settings.Seed));
            Assert.That(skirmish.LayoutSeed, Is.EqualTo(first.Mission.Seed));

            hud.ShowBattleEnd(BattleConclusion.Draw);
            Assert.That(Button("Restart mission").GetComponentInChildren<HudText>().text, Is.EqualTo("Rematch"));
            Click("Restart mission");
            Assert.That(Field<ArmyBattleSetup>(view, "constructedBattle"), Is.SameAs(first));
            hud.ShowBattleEnd(BattleConclusion.Draw);
            Click("Edit battle setup");
            Assert.That(hud.HasOpenArmyBuilder, Is.True);
            Click("Close Army Builder");

            ScenarioFile authored = null;
            hud.OpenTacticalBuilder(TacticalMode.Sandbox, maps, (file, _) => authored = file, root, library);
            Click("BLUFOR Load");
            Pick("Saved Blue");
            Click("Load saved army");
            Click("Confirm library operation");
            Click("REDFOR Load");
            Pick("Saved Red");
            Click("Load saved army");
            Click("Confirm library operation");

            var budget = GameObject.Find("PV budget").GetComponent<TMP_InputField>();
            budget.text = "1";
            Assert.That(Button("Start army battle").interactable, Is.False);
            Click("Selection mode");
            Pick("PV limit · On");
            hud.UpdateArmyBuilder(true);
            Assert.That(Button("Start army battle").interactable, Is.True);
            Click("Mission roles");
            Pick("Mission parameters");
            Pick("Turn limit · 6");
            GameObject.Find("Group field").GetComponent<TMP_InputField>().text = "1";
            Click("Apply group field");
            Click("Start army battle");
            Assert.That(GameObject.Find("Deploy mission"), Is.Null, "A one-turn mission cannot complete its two-turn engagement goal.");
            Click("Mission roles");
            Pick("Mission parameters");
            Pick("Turn limit · 1");
            GameObject.Find("Group field").GetComponent<TMP_InputField>().text = "2";
            Click("Apply group field");
            Click("Sandbox PV limit");
            Assert.That(authored?.TacticalMode, Is.EqualTo(TacticalMode.Sandbox));
            Assert.That(authored.Turns, Is.EqualTo(2));
            Assert.That(authored.Forces[0].Units[0].Pilot.Id, Is.EqualTo(blue.Units[0].Pilot.Id));
            Assert.That(authored.Forces[1].Units.Length, Is.EqualTo(2));
            var authoredSetup = BattlefieldView.PrepareScenario(authored, catalog, maps, out _);
            Assert.That(authoredSetup.Mode, Is.EqualTo(TacticalMode.Sandbox));

            hud.OpenTacticalBuilder(TacticalMode.Sandbox, maps, null, root, library);
            Click("Start army battle");
            Click("Deploy mission");
            var sandbox = Field<ArmyBattleSetup>(view, "constructedBattle");
            Assert.That(sandbox.Mode, Is.EqualTo(TacticalMode.Sandbox));
            Assert.That(sandbox.Force(Team.Allied).Units.Count, Is.EqualTo(1));
            Assert.That(sandbox.Force(Team.Enemy).Units.Count, Is.EqualTo(2));
            var disk = TacticalDraftFile.Read(Path.Combine(root, "Sandbox.json"), TacticalMode.Sandbox, maps);
            Assert.That(disk.Pv, Is.False);
            Assert.That(disk.Turns, Is.EqualTo(2));
            Assert.That(disk.Forces[0].Units[0].Pilot.Id, Is.EqualTo(blue.Units[0].Pilot.Id));
            var battle = Field<BattlefieldUnits>(view, "units").Turn;
            for (int i = 0; i < 48 && battle.Conclusion == BattleConclusion.Ongoing; i++)
            {
                if (battle.Phase == TurnPhase.Movement && battle.ActiveTeam is { } moving) battle.PassMovementSide(moving);
                else if (battle.Phase == TurnPhase.Combat && battle.ActiveTeam is { } attacking) battle.FinishCombatSide(attacking);
                else if (battle.Phase == TurnPhase.End) battle.AdvanceEnd();
                else if (battle.Phase == TurnPhase.Initiative) battle.RollInitiative();
            }
            Assert.That(battle.Conclusion, Is.Not.EqualTo(BattleConclusion.Ongoing));
            hud.ShowBattleEnd(battle.Conclusion);
            Click("Close mission results");
            Assert.That(GameObject.Find("Custom Battle"), Is.Not.Null);

            var scenarios = new ScenarioLibrary(Path.Combine(root, "Scenarios"), maps);
            var saved = scenarios.Save(authored, "Local two-turn mission", expected: null, fork: true);
            hud.ConfigureSavedScenarios(scenarios.List, name =>
            {
                var setup = BattlefieldView.PrepareScenario(scenarios.Load(name), catalog, maps, out var warnings);
                return (setup, warnings);
            });
            Click("Scenarios");
            Click("Custom Scenarios");
            MainMenuTestNavigation.FilterScenario("two-turn");
            Click("Saved scenario Local two-turn mission");
            Assert.That(GameObject.Find("Main Menu"), Is.Not.Null);
            Click("Start saved scenario");
            Assert.That(GameObject.Find("Main Menu"), Is.Null);
            Assert.That(Field<ArmyBattleSetup>(view, "constructedBattle").Scenario.Id, Is.EqualTo(saved.Id));
        }

        private static ArmyDraft Force(LocalUnitDatabase catalog, int count)
        {
            var draft = new ArmyDraft(catalog) { Historical = false, FactionId = "mul:34" };
            for (int i = 0; i < count; i++) Assert.That(draft.TryAdd("early", out _), Is.Null);
            return draft;
        }

        [Test]
        public void CampaignCreationValidatesHistoricalStartsAndKeepsRosterLocks()
        {
            var catalog = Catalog();
            var service = new CampaignCreation(catalog, CampaignAtlas(), new StrategicHistoryPolicy());
            CampaignStart Start(string system = "terra", string faction = "mul:34", int month = 306101,
                CampaignCareer career = CampaignCareer.Mercenary, bool wide = false) =>
                new("Test Company", month, career, faction, system, CampaignCreation.DefaultTreasury,
                    CommanderSurvival.Protected, wide);

            Assert.That(service.Block(Start()), Is.Null);
            Assert.That(service.Block(Start(system: "independent")), Is.Null);
            Assert.That(service.Block(Start(system: "connector")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "contested")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "abandoned")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(month: 306201)), Does.Contain("locked"));
            Assert.That(service.Block(Start(career: CampaignCareer.Military)), Does.Contain("starting faction"));
            Assert.That(service.Block(Start(faction: "mul:30", career: CampaignCareer.Military)), Is.Null);
            Assert.That(service.Block(Start(system: "independent", faction: "mul:30", career: CampaignCareer.Military)),
                Does.Contain("starting system"));

            var roster = new ArmyDraft(catalog);
            CampaignCreation.ConfigureRoster(roster, Start());
            Assert.That(roster.SelectionBlock("other"), Is.Not.Null);
            CampaignCreation.ConfigureRoster(roster, Start(wide: true));
            Assert.That(roster.SelectionBlock("other"), Is.Null);
            Assert.That(roster.SelectionBlock("late"), Is.Not.Null);
            Assert.That(roster.SelectionBlock("locked"), Is.Not.Null);
            for (int i = 0; i < 5; i++) Assert.That(roster.TryAdd("early", out _), Is.Null);
            var issues = CampaignCreation.RosterBlocks(roster).ToArray();
            Assert.That(issues, Has.Some.Contains("Capacity"));
            Assert.That(issues, Has.Some.Contains("Over the PV limit"));
            Assert.That(issues, Has.Some.Contains("deployable commander"));
            var store = new CampaignFileStore(Path.Combine(root, "Campaigns"));
            Assert.Throws<InvalidDataException>(() => service.Create(Start(wide: true), roster, Guid.NewGuid(), 42, store));
            Assert.That(store.Entries(), Is.Empty);
            Assert.That(roster.Remove(roster.Slots.Last()), Is.True);
            roster.Slots.First().Officer = ArmyOfficer.Commander;
            Assert.That(roster.TotalPv, Is.EqualTo(96));
            Assert.That(roster.UsedCapacity, Is.EqualTo(8));
            var state = service.Create(Start(wide: true), roster, Guid.NewGuid(), 42, store);
            Assert.That(state.Treasury, Is.EqualTo(CampaignCreation.DefaultTreasury), "Unused PV stays outside the treasury.");
            Assert.That(CampaignCreation.ReadOpeningRoster(state.Extensions.Single(extension => extension.Id == CampaignCreation.ExtensionId)).EraWide, Is.True);
        }

        [Test]
        public void CampaignMarketKeepsFactionRestrictionsAndUsesVerifiedProductionAndRarity()
        {
            var catalog = Catalog();
            var atlas = CampaignAtlas();
            var world = atlas.Systems["terra"];
            world.Facts = world.Facts.Concat(new[] { new StrategicFact { Date = 30600101, Key = "production",
                Values = new[] { "other" }, Evidence = StrategicEvidence.Override } }).ToArray();
            var extractor = new CampaignEconomyCatalog(catalog, atlas, new System.Collections.Generic.Dictionary<string, string[]>());
            var service = new CampaignEconomy(extractor);
            var state = new CampaignState { Id = Guid.NewGuid(), Month = 306101, LocationSystemId = "terra" };
            var market = service.Market(state);
            Assert.That(market.Faction, Is.EqualTo("mul:30"));
            Assert.That(market.Stock.Where(row => row.Variant != null).Select(row => row.Variant), Is.EqualTo(new[] { "other" }));
            Assert.That(market.Stock.Single(row => row.Variant == "other").Source, Is.EqualTo(CampaignStockSource.Manufactured));
            Assert.That(catalog.MarketWeights("other", "CLAN", "mul:30")?.Trade, Is.EqualTo(45));
            Assert.That(catalog.MarketWeights("other", "CLAN", "mul:34"), Is.Null);
            state.Career = CampaignCareer.Military;
            state.AllegianceFactionId = "mul:30";
            Assert.That(extractor.Requisition(state, 2, 2, out var requested, out bool adapted), Is.Null);
            Assert.That(requested, Is.EqualTo("other"));
            Assert.That(adapted, Is.True);
            state.LocationSystemId = "abandoned";
            Assert.That(service.Market(state).Stock, Is.Empty);
        }

        [UnityTest]
        public IEnumerator CampaignCreationUsesArmyBuilderAndResumesStrategicMap()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var hud = Field<PrototypeHud>(view, "hud");
            hud.ConfigureUnitBrowser(Catalog());
            var store = new CampaignFileStore(Path.Combine(root, "Campaigns"));
            var atlas = Task.FromResult(CampaignAtlas());
            MainMenuTestNavigation.Open();
            Assert.That(Button("Open campaign setup"), Is.Not.Null);
            hud.OpenCampaignSetup(store, atlas);
            hud.TickCampaignSetup(true);
            GameObject.Find("Company name").GetComponent<TMP_InputField>().text = "Calendar Company";
            Click("Starting system");
            Pick("Terra");
            Click("Commander survival");
            Pick("Permadeath · death ends campaign");
            Click("Choose campaign force");
            Assert.That(hud.HasOpenArmyBuilder, Is.True);
            Assert.That(GameObject.Find("REDFOR column"), Is.Null);
            Assert.That(Button("Found campaign").interactable, Is.False);
            Click("BLUFOR quick random force");
            var builder = Field<ArmyBuilderView>(hud, "armyBuilder");
            var roster = Field<ArmyDraft[]>(builder, "drafts")[0];
            Assert.That(roster.Slots.Count, Is.GreaterThan(0));
            Assert.That(roster.TotalPv, Is.LessThanOrEqualTo(100));
            Assert.That(roster.UsedCapacity, Is.LessThanOrEqualTo(8));
            var commander = roster.Slots.Single(slot => slot.Officer == ArmyOfficer.Commander);
            Click("Campaign commander");
            Pick(commander.Pilot.DisplayName + " · " + commander.DisplayName);
            Assert.That(Field<PilotEditorView>(builder, "pilotEditor").IsOpen, Is.True);
            GameObject.Find("Pilot name input").GetComponent<TMP_InputField>().text = "Test Commander";
            Click("Apply pilot");
            Assert.That(commander.Pilot.Name, Is.EqualTo("Test Commander"));
            Click("Close Army Builder");
            Assert.That(hud.HasOpenCampaignSetup, Is.True);
            Click("Choose campaign force");
            Assert.That(roster.Slots, Does.Contain(commander));
            Assert.That(Button("Found campaign").interactable, Is.True);
            Click("Found campaign");
            Assert.That(hud.HasOpenStrategicMap, Is.True);

            var entry = store.Entries().Single();
            var state = store.Load(entry.Id);
            Assert.That(state.CommanderId, Is.EqualTo(commander.Pilot.Id));
            Assert.That(state.Pilots.Single(pilot => pilot.Id == state.CommanderId).Name, Is.EqualTo("Test Commander"));
            Assert.That(state.Month, Is.EqualTo(306101));
            Assert.That(state.Treasury, Is.EqualTo(30_000_000));
            Assert.That(state.GeneralReputation, Is.EqualTo(1));
            Assert.That(state.FactionReputation.Single().Reputation, Is.EqualTo(1));
            var opening = CampaignCreation.ReadOpeningRoster(state.Extensions.Single(extension => extension.Id == CampaignCreation.ExtensionId));
            Assert.That(opening.Survival, Is.EqualTo(CommanderSurvival.Permadeath));
            Assert.That(opening.Army.Units.Single(unit => unit.Pilot.Id == commander.Pilot.Id).Pilot.Portrait, Is.Not.Empty);
            Assert.That(state.Units.Select(unit => unit.Id), Is.EqualTo(roster.Slots.Select(slot => slot.Id)));
            var strategic = Field<StrategicMapView>(hud, "strategicMap");
            Assert.That(strategic.PlayerSystemId, Is.EqualTo("terra"));
            var deadline = Time.realtimeSinceStartup + 5;
            while (Field<StrategicSystem>(strategic, "selected") == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Field<StrategicSystem>(strategic, "selected")?.Id, Is.EqualTo("terra"));
            Assert.That(GameObject.Find("Strategic date").GetComponent<TMP_InputField>().readOnly, Is.True);
            Assert.That(Button("Campaign menu").GetComponentInChildren<ActionGlyph>()?.Icon, Is.EqualTo(BattleAction.Menu));
            Click("Personnel");
            Assert.That(GameObject.Find("Personnel roster"), Is.Not.Null);
            Click("Edit campaign pilot identity");
            Assert.That(GameObject.Find("Increase pilot skill rating"), Is.Null);
            GameObject.Find("Pilot name input").GetComponent<TMP_InputField>().text = "Edited campaign pilot";
            Click("Apply pilot");
            Assert.That(store.Load(state.Id).Pilots.Single(pilot => pilot.Id == state.CommanderId).Name, Is.EqualTo("Edited campaign pilot"));
            Click("Change equipment or reserve");
            Pick("Send to reserve");
            Click("Confirm personnel transaction");
            Assert.That(store.Load(state.Id).Units.Any(unit => unit.PilotId == state.CommanderId), Is.False);
            Click("Close campaign personnel");
            Click("Market");
            Assert.That(GameObject.Find("Campaign economy"), Is.Not.Null);
            Click("Switch campaign economy");
            Click("Preview Advance Month");
            Assert.That(Button("Confirm transaction").interactable, Is.True);
            Click("Confirm transaction");
            var advanced = store.Load(state.Id);
            Assert.That(advanced.Month, Is.EqualTo(306102));
            Assert.That(advanced.Treasury, Is.LessThan(state.Treasury));
            Assert.That(CampaignEconomy.Read(advanced).Markets.Single().Month, Is.EqualTo(306102));
            Click("Close campaign economy");
            Click("Campaign menu");
            Click("Return to main menu");

            hud.CampaignAtlasForSave = () => atlas;
            Click("Load Game");
            Click("Campaign Saves");
            Click("Load campaign " + state.Id);
            hud.TickMainMenu();
            Assert.That(hud.HasOpenStrategicMap, Is.True);
            Assert.That(Field<StrategicMapView>(hud, "strategicMap").PlayerSystemId, Is.EqualTo("terra"));
            Click("Campaign menu");
            Click("Return to main menu");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CampaignPersonnelPreservesCommanderSurvivalAndBlocksFurtherTurnsAfterDeath(bool ends)
        {
            var survival = ends ? CommanderSurvival.Permadeath : CommanderSurvival.Protected;
            var catalog = Catalog();
            var roster = new ArmyDraft(catalog);
            var atlas = CampaignAtlas();
            var start = new CampaignStart("Command", 306101, CampaignCareer.Mercenary, "mul:34", "terra",
                CampaignCreation.DefaultTreasury, survival, false);
            CampaignCreation.ConfigureRoster(roster, start);
            Assert.That(roster.TryAdd("early", out var unit), Is.Null);
            unit.Officer = ArmyOfficer.Commander;
            var store = new CampaignFileStore(Path.Combine(root, "Command"));
            var state = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy()).Create(start, roster, Guid.NewGuid(), 42, store);
            var economy = new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas));
            var personnel = new CampaignPersonnel(catalog, economy);
            var session = new CampaignSession(store, state.Id, new CampaignCalendarEngine(new ICampaignMonthlyRule[] { economy, personnel }));
            var proposal = session.PreviewAction(personnel.ResolveTrack(new CampaignPersonnelResult
            {
                TrackId = "fatal", Scale = 1, Pilots = new[] { new CampaignTrackPilot { PilotId = state.CommanderId.Value,
                    UnitId = unit.Id, Destroyed = true, KilledCritical = true } }
            }));
            Assert.That(session.Confirm(proposal), Is.True);
            var ledger = CampaignPersonnel.Read(store.Load(state.Id));
            Assert.That(ledger.Ended, Is.EqualTo(ends));
            Assert.That(ledger.Find(state.CommanderId.Value).Wounds, Is.EqualTo(ends ? 0 : 3));
            Assert.That(session.PreviewAdvance().CanConfirm, Is.EqualTo(!ends));
        }

        [Test]
        public void CampaignPersonnelAcceptsOnlyQuotedTemporaryHiresAndRetainsEligibleVeterans()
        {
            var catalog = Catalog();
            var atlas = CampaignAtlas();
            var roster = new ArmyDraft(catalog);
            var start = new CampaignStart("Hires", 306101, CampaignCareer.Mercenary, "mul:34", "terra",
                CampaignCreation.DefaultTreasury, CommanderSurvival.Protected, false);
            CampaignCreation.ConfigureRoster(roster, start);
            Assert.That(roster.TryAdd("early", out var unit), Is.Null);
            unit.Officer = ArmyOfficer.Commander;
            var store = new CampaignFileStore(Path.Combine(root, "Hires"));
            var state = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy()).Create(start, roster, Guid.NewGuid(), 42, store);
            var economy = new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas));
            var personnel = new CampaignPersonnel(catalog, economy);
            var session = new CampaignSession(store, state.Id, new CampaignCalendarEngine(new ICampaignMonthlyRule[] { economy, personnel }));
            var hire = new CampaignHireOffer { ContractId = "defend", Unit = new CampaignUnit { Id = Guid.NewGuid(), VariantId = "early" },
                Pilot = new CampaignPilot { Id = Guid.NewGuid(), Name = "Hired", Skill = 4, FactionBornId = "mul:30" } };
            Guid[] selected = { unit.Id };
            Assert.That(session.PreviewAction(personnel.AcceptHire(hire, 1, selected)).CanConfirm, Is.False);
            hire.TrackHirePrice = 300_000;
            var signed = session.PreviewAction(personnel.AcceptHire(hire, 1, selected));
            Assert.That(signed.CanConfirm, Is.True, string.Join(", ", signed.Blockers));
            Assert.That(session.Confirm(signed), Is.True);
            Assert.That(economy.Maintenance(session.Snapshot()), Is.EqualTo(economy.Maintenance(state)));
            Assert.That(session.PreviewAction(personnel.Train(hire.Pilot.Id, CampaignTraining.Skill)).CanConfirm, Is.False);
            Assert.That(session.PreviewAction(personnel.FinishHire(hire.Pilot.Id, "defend", true, 700_000)).CanConfirm, Is.False);
            Assert.That(session.Confirm(session.PreviewAction(personnel.ResolveTrack(new CampaignPersonnelResult
            {
                TrackId = "contract-a", Scale = 1, Successful = true, Pilots = new[]
                {
                    new CampaignTrackPilot { PilotId = hire.Pilot.Id, UnitId = hire.Unit.Id }
                }
            }))), Is.True);
            Assert.That(session.Confirm(session.PreviewAction(personnel.FinishHire(hire.Pilot.Id, "defend", true, 700_000))), Is.True);
            var saved = store.Load(state.Id);
            Assert.That(CampaignPersonnel.Read(saved).Find(hire.Pilot.Id).Temporary, Is.False);
            Assert.That(saved.Pilots.Single(pilot => pilot.Id == hire.Pilot.Id).FactionBornId, Is.EqualTo("mul:30"));
            Assert.That(economy.Maintenance(saved), Is.EqualTo(2 * economy.Maintenance(state)));
        }

        private static StrategicAtlas CampaignAtlas()
        {
            StrategicSystem Site(string id, double x, params string[] owners) => new()
            {
                Id = id, Name = id == "terra" ? "Terra" : id, X = x, Connector = id == "connector",
                Facts = new[] { new StrategicFact { Date = 30590101, Key = "faction", Values = owners } }
            };
            return new StrategicAtlas(new StrategicCatalog
            {
                Factions = new[] { new StrategicFaction { Id = "FWL", Name = "Free Worlds League", ExistingId = "mul:30" } },
                Systems = new[] { Site("terra", 0, "FWL"), Site("independent", 20, "IND"), Site("connector", 25),
                    Site("contested", 40, "FWL", "OTHER"), Site("abandoned", 60, "ABN") }
            });
        }

        private LocalUnitDatabase Catalog()
        {
            const string unit = "{\"id\":\"early\",\"chassisId\":\"mech\",\"unitClass\":\"BattleMech\",\"introductionYear\":3059," +
                "\"metadata\":{\"chassis\":\"Test\",\"model\":\"TEST\",\"displayName\":\"Test\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":24,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":4,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"1\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":12,\"primary\":true}],\"simulationAbilities\":[]}";
            const string support = "\"nativeAvailability\":{\"factions\":[{\"id\":34,\"name\":\"Mercenary\"},{\"id\":30,\"name\":\"Free Worlds League\"}]}," +
                "\"historyFactions\":[{\"id\":\"FWL\",\"name\":\"Free Worlds League\",\"mulIds\":[30],\"periods\":[{\"start\":2271,\"end\":3081}]}]," +
                "\"availability\":[{\"variantId\":\"early\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[34]}]}," +
                "{\"variantId\":\"other\",\"nativeKnown\":true,\"weightedMatch\":\"exact\",\"weightedByEra\":{\"CLAN\":{\"30\":[45,7],\"34\":[0,1]}}," +
                "\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[30]}]}," +
                "{\"variantId\":\"late\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"REP\",\"factionIds\":[34]}]}]";
            var variants = new[]
            {
                unit, unit.Replace("\"early\"", "\"other\""), unit.Replace("\"early\"", "\"late\"").Replace("3059", "3082"),
                unit.Replace("\"early\"", "\"locked\"").Replace("\"simulationAbilities\":[]", "\"simulationAbilities\":[],\"unsupportedAbilities\":[\"TEST\"]")
            };
            string path = Path.Combine(root, "catalog.json");
            File.WriteAllText(path, "{\"schemaVersion\":3,\"chassis\":[{\"id\":\"mech\",\"name\":\"Test\",\"unitClass\":\"BattleMech\"," +
                "\"modelReferenceId\":\"placeholder\"}],\"modelReferences\":[{\"id\":\"placeholder\"}],\"variants\":[" +
                string.Join(",", variants) + "]," + support + "}");
            return LocalUnitDatabase.Load(path);
        }

        private static T Field<T>(object instance, string name) => (T)instance.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

        private static Button Button(string name)
        {
            var target = GameObject.Find(name);
            Assert.That(target, Is.Not.Null, name);
            return target.GetComponent<Button>();
        }

        private static void Click(string name) => Button(name).onClick.Invoke();

        private static void Pick(string title)
        {
            Canvas.ForceUpdateCanvases();
            var option = Object.FindObjectsByType<Button>().FirstOrDefault(button =>
                button.GetComponentInChildren<HudText>()?.text == title);
            Assert.That(option, Is.Not.Null, title);
            option.onClick.Invoke();
        }
    }
}
