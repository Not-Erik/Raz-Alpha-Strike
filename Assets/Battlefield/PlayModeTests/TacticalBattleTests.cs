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
    public sealed partial class TacticalBattleTests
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
                new("Test Company", month, career, faction, "mul:30", system, CampaignCreation.DefaultTreasury,
                    CommanderSurvival.Protected, wide);

            Assert.That(service.Block(Start()), Is.Null);
            Assert.That(service.Block(Start(system: "independent")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "minor")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "connector")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "contested")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(system: "abandoned")), Does.Contain("starting system"));
            Assert.That(service.Block(Start(month: 306201)), Does.Contain("locked"));
            Assert.That(service.Block(Start(career: CampaignCareer.Military)), Does.Contain("starting faction"));
            Assert.That(service.Block(Start(faction: "mul:30", career: CampaignCareer.Military)), Is.Null);
            Assert.That(service.Block(Start(system: "minor", faction: "mul:30", career: CampaignCareer.Military)), Is.Null);
            Assert.That(service.Block(Start(faction: "mul:30")), Does.Contain("Mercenary"));
            Assert.That(service.SetupBlock(Start(system: null)), Is.Null);
            Assert.That(service.Resolve(Start(system: null), new System.Random(4)).System, Is.EqualTo("terra"));
            Assert.That(service.SetupBlock(Start(month: 302501)), Does.Contain("hiring hall"));
            Assert.That(service.Block(Start(system: "independent", faction: "mul:30", career: CampaignCareer.Military)),
                Does.Contain("starting system"));

            var roster = new ArmyDraft(catalog);
            CampaignCreation.ConfigureRoster(roster, Start());
            Assert.That(roster.SelectionBlock("other"), Is.Null);
            Assert.That(roster.SelectionBlock("early"), Is.Not.Null);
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
            var extension = state.Extensions.Single(entry => entry.Id == CampaignCreation.ExtensionId);
            Assert.That(CampaignCreation.ReadOpeningRoster(extension).EraWide, Is.True);
            extension.Payload = extension.Payload.Replace(",\"StartingTerritory\":\"mul:30\"", "")
                .Replace(",\"StartingSystem\":\"terra\"", "");
            Assert.That(extension.Payload, Does.Not.Contain("StartingTerritory"));
            Assert.That(CampaignCreation.ReadOpeningRoster(extension).Army.Units.Length, Is.EqualTo(4));
        }

        [Test]
        public void MilitaryOpeningAvoidsAnIsolatedStationAndUsesTheNativeNameForSharedFactionIds()
        {
            var catalog = Catalog(canopus: true);
            var source = CampaignAtlas().Catalog;
            source.Factions = source.Factions.Prepend(new StrategicFaction { Id = "AA", Name = "Augustine Alliance", ExistingId = "mul:30" })
                .Append(new StrategicFaction { Id = "MOC", Name = "Magistracy of Canopus", ExistingId = "mul:33" }).ToArray();
            source.Systems = source.Systems.Append(new StrategicSystem { Id = "remote", Name = "Remote", X = -1000,
                Facts = new[] { new StrategicFact { Key = "faction", Values = new[] { "FWL" } } } })
                .Append(new StrategicSystem { Id = "border", Name = "Border", X = -15,
                    Facts = new[] { new StrategicFact { Key = "faction", Values = new[] { "MOC" } } } }).ToArray();
            var atlas = new StrategicAtlas(source);
            var service = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy());
            var start = new CampaignStart("Officers", 306101, CampaignCareer.Military, "mul:30", "mul:30", null,
                30_000_000, CommanderSurvival.Protected, false);
            Assert.That(CampaignCreation.FactionName(catalog, atlas, "mul:30", start.Month), Is.EqualTo("Free Worlds League"));
            for (int seed = 0; seed < 12; seed++)
            {
                var resolved = service.Resolve(start, new System.Random(seed));
                Assert.That(resolved.System, Is.EqualTo("terra").Or.EqualTo("minor"));
                Assert.That(service.Resolve(resolved, null).System, Is.EqualTo(resolved.System));
            }
        }

        [Test]
        public void MercenaryHallGradesAndEvidenceRespectTheMediumThreshold()
        {
            foreach (var value in new[] { "STANDARD", "GREAT", "A", "B", "C", "D" })
            {
                var hall = new StrategicFact { Key = "hiringHall", Values = new[] { value } };
                Assert.That(CampaignCreation.QualifyingHall(hall), Is.True, value);
                hall.Evidence = StrategicEvidence.Override;
                Assert.That(CampaignCreation.QualifyingHall(hall), Is.True, value);
                hall.Evidence = StrategicEvidence.Inferred;
                Assert.That(CampaignCreation.QualifyingHall(hall), Is.False, value);
                hall.Evidence = StrategicEvidence.Procedural;
                Assert.That(CampaignCreation.QualifyingHall(hall), Is.False, value);
            }
            foreach (var value in new[] { "E", "F", "MINOR", "QUESTIONABLE", "NONE", "UNKNOWN" })
                Assert.That(CampaignCreation.QualifyingHall(new StrategicFact { Values = new[] { value } }), Is.False, value);
            Assert.That(CampaignCreation.QualifyingHall(null), Is.False);
        }

        [Test]
        public void MercenaryLocationsFollowTheHallAndOwnerWithoutMilitaryOrders()
        {
            var data = CampaignAtlas().Catalog;
            data.Factions = data.Factions.Append(new StrategicFaction { Id = "MOC", Name = "Magistracy of Canopus", ExistingId = "mul:33" }).ToArray();
            var remote = new StrategicSystem
            {
                Id = "remote", Name = "Remote", X = 5000,
                Facts = new[]
                {
                    new StrategicFact { Key = "faction", Values = new[] { "MOC" } },
                    new StrategicFact { Date = 30610102, Key = "hiringHall", Values = new[] { "D" } },
                    new StrategicFact { Date = 30610301, Key = "faction", Values = new[] { "FWL" } },
                    new StrategicFact { Date = 30610401, Key = "hiringHall", Values = new[] { "NONE" } }
                }
            };
            data.Systems = data.Systems.Append(remote).ToArray();
            var service = new CampaignCreation(Catalog(canopus: true), new StrategicAtlas(data), new StrategicHistoryPolicy());
            string[] Keys(int date) => service.Territories(date, CampaignCareer.Mercenary).Select(f => f.Key).ToArray();
            Assert.That(Keys(306101), Is.EqualTo(new[] { "mul:30" }));
            Assert.That(Keys(306102), Is.EqualTo(new[] { "mul:30", "mul:33" }));
            var start = new CampaignStart("Company", 306102, CampaignCareer.Mercenary, "mul:34", "mul:33",
                null, 0, CommanderSurvival.Protected, false);
            Assert.That(service.Resolve(start, new System.Random(0)).System, Is.EqualTo(remote.Id));
            Assert.That(Keys(306103), Is.EqualTo(new[] { "mul:30" }));
            Assert.That(Keys(306104), Is.EqualTo(new[] { "mul:30" }));
            Assert.That(Keys(306102), Does.Contain("mul:33"));
        }

        [Test, Explicit("Requires the installed MekHQ and MekBay snapshots.")]
        public void MercenaryLocationDropdownMatchesEveryDatedPool()
        {
            var source = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_ATLAS");
            var units = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            if (!File.Exists(source) || !File.Exists(units)) Assert.Ignore("Requires the external atlas and unit catalog.");
            var atlas = new StrategicAtlas(StrategicCatalogFile.Read(source));
            var catalog = LocalUnitDatabase.Load(units);
            var canvas = new GameObject("Location test", typeof(Canvas));
            try
            {
                var view = new CampaignCreationView((RectTransform)canvas.transform, catalog, Task.FromResult(atlas), _ => { }, () => { });
                view.Layout(1600, 900, 38);
                view.Show(true);
                view.Tick(false);
                var date = GameObject.Find("Starting month").GetComponent<TMP_InputField>();
                var location = Button("Starting location");
                var months = new[] { 200501, 257101, 264912, 265001, 276702, 276801, 277904, 278101, 290101,
                    300001, 302001, 302501, 303001, 303101, 304002, 304101, 304912, 305001, 305201, 305202,
                    305701, 305710, 305711, 305712, 305801, 306101, 306112, 306201, 302501 };
                foreach (var month in months.Concat(StrategicMapView.LoadHistoricalPresets()
                    .Where(preset => preset.Date <= 30611231).Select(preset => preset.Date / 100)))
                {
                    date.text = $"{month / 100}-{month % 100:00}";
                    var expected = view.Service.Territories(month, CampaignCareer.Military)
                        .Where(f => f.Key != "mul:27" || month < 303001 || month >= 305202).ToArray();
                    Assert.That(location.interactable, Is.EqualTo(expected.Length != 0), date.text);
                    Assert.That(Button("Choose campaign force").interactable, Is.EqualTo(expected.Length != 0), date.text);
                    Assert.That(Button("Starting faction").interactable, Is.False);
                    if (expected.Length == 0) continue;
                    var labels = expected.Select(f => f.Label).ToArray();
                    location.onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    var popup = GameObject.Find("Choose Starting location");
                    var scroll = popup.GetComponentInChildren<ScrollRect>();
                    var actual = new System.Collections.Generic.List<string>();
                    for (int row = 0; row <= labels.Length; row += 8)
                    {
                        scroll.content.anchoredPosition = new Vector2(0, row * 42);
                        scroll.onValueChanged.Invoke(Vector2.zero);
                        actual.AddRange(scroll.content.GetComponentsInChildren<HudText>().Where(t => t.name == "Row text")
                            .Select(t => t.text).Take(8));
                    }
                    Assert.That(actual, Is.EqualTo(labels.Prepend("Random")), date.text + " expected " + string.Join(", ", labels) + " actual " + string.Join(", ", actual));
                    scroll.content.anchoredPosition = Vector2.zero;
                    scroll.onValueChanged.Invoke(Vector2.one);
                    Pick("Random");
                    foreach (var label in labels)
                    {
                        location.onClick.Invoke();
                        var list = GameObject.Find("Choose Starting location").GetComponentInChildren<ScrollRect>();
                        if (GameObject.Find("Filter options") is { } filter)
                            filter.GetComponent<TMP_InputField>().text = label;
                        else
                        {
                            var offset = Mathf.Max(0, list.content.rect.height - list.viewport.rect.height);
                            list.content.anchoredPosition = new Vector2(0, Mathf.Min(offset, (Array.IndexOf(labels, label) + 1) * 42));
                            list.onValueChanged.Invoke(Vector2.zero);
                        }
                        Pick(label);
                        Assert.That(location.GetComponentInChildren<HudText>().text, Is.EqualTo(label));
                        Assert.That(Button("Choose campaign force").interactable, Is.True);
                    }
                    location.onClick.Invoke();
                    Pick("Random");
                }
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void MercenaryFallbackUsesDatedCapitalWithoutReplacingHallHistory()
        {
            var data = CampaignAtlas().Catalog;
            data.Factions[0].CapitalSystemId = "z";
            data.Factions[0].Facts = new[] { new StrategicFact { Key = "capitalId", Date = 30610201, Values = new[] { "a" } } };
            foreach (var id in new[] { "z", "a", "empty" })
                data.Systems = data.Systems.Append(new StrategicSystem
                {
                    Id = id, Name = id, X = id == "z" ? 100 : id == "a" ? 200 : 300,
                    Facts = new[]
                    {
                        new StrategicFact { Key = "faction", Values = new[] { "FWL" } },
                        new StrategicFact { Key = "population", Values = new[] { id == "empty" ? "0" : "100" } }
                    }
                }).ToArray();
            var original = data.Systems.Single(s => s.Id == "terra");
            original.Facts = original.Facts.Append(new StrategicFact { Key = "hiringHall", Date = 30610101, Values = new[] { "NONE" } })
                .Append(new StrategicFact { Key = "hiringHall", Date = 30610301, Values = new[] { "GREAT" } }).ToArray();
            var atlas = new StrategicAtlas(data);
            var units = Catalog();
            var service = new CampaignCreation(units, atlas, new StrategicHistoryPolicy());
            var catalog = new CampaignContractCatalog(units, atlas, null, null, service);
            var contracts = new CampaignContracts(catalog, null, null, null);
            var state = new CampaignState { LocationSystemId = "z", Month = 306101 };
            Assert.That(contracts.OfferBlock(new CampaignState { Month = 305001 },
                new ContractOffer { Employer = "mul:27" }), Does.Contain("suspended"));
            Assert.That(CampaignCreation.PublicHiringSuspended("mul:27", 302912), Is.False);
            Assert.That(CampaignCreation.PublicHiringSuspended("mul:27", 303001), Is.True);
            Assert.That(CampaignCreation.PublicHiringSuspended("mul:27", 305201), Is.True);
            Assert.That(CampaignCreation.PublicHiringSuspended("mul:27", 305202), Is.False);
            Assert.That(service.AdaptedHalls(306101), Is.EquivalentTo(new[] { "z" }));
            Assert.That(catalog.HiringHall(state), Is.EqualTo(3));
            Assert.That(contracts.WorkshopPercent(state), Is.EqualTo(75));
            Assert.That(atlas.Systems["z"].At("hiringHall", 30610101), Is.Null);
            Assert.That(service.AdaptedHalls(306102), Is.EquivalentTo(new[] { "a" }));
            Assert.That(service.AdaptedHalls(306103), Is.Empty);
            Assert.That(service.AdaptedHalls(306101), Is.EquivalentTo(new[] { "z" }));
            state.LocationSystemId = "terra";
            Assert.That(catalog.HiringHall(state), Is.Zero);
            Assert.That(catalog.UngradedOfferCount(state), Is.EqualTo(1));
            state.Month = 306103;
            Assert.That(catalog.HiringHall(state), Is.Zero);
            Assert.That(catalog.UngradedOfferCount(state), Is.EqualTo(3));
        }

        [Test]
        public void FederatedEquipmentUsesParentsOnlyWhenTheWholeEraListIsMissing()
        {
            Catalog(historical: true);
            var path = Path.Combine(root, "catalog.json");
            var data = File.ReadAllText(path);
            foreach (var (id, name, start) in new[] { (29, "Federated Suns", 2317), (60, "Lyran Commonwealth", 2341),
                (84, "Federated Commonwealth", 3028) })
            {
                data = data.Replace("\"factions\":[", $"\"factions\":[{{\"id\":{id},\"name\":\"{name}\"}},")
                    .Replace("\"historyFactions\":[", $"\"historyFactions\":[{{\"id\":\"{name}\",\"name\":\"{name}\"," +
                        $"\"mulIds\":[{id}],\"periods\":[{{\"start\":{start}}}]}} ,");
            }
            data = data.Replace("\"factionIds\":[30,25,74]", "\"factionIds\":[29]")
                .Replace("\"factionIds\":[30,25]", "\"factionIds\":[60]")
                .Replace("\"era\":\"CLAN\",\"factionIds\":[34]", "\"era\":\"CLAN\",\"factionIds\":[84]");
            File.WriteAllText(path, data);
            var units = LocalUnitDatabase.Load(path);
            const string fc = "mul:84";
            Assert.That(units.GetHistoricalAvailability("other", 3025, factionId: fc), Is.EqualTo(HistoricalAvailability.FactionInactive));
            Assert.That(units.GetHistoricalAvailability("other", 3041, factionId: fc), Is.EqualTo(HistoricalAvailability.ListedInEra));
            Assert.That(units.PlayableFactionIds(3041), Does.Contain(fc));
            Assert.That(units.GetHistoricalAvailability("other", 3061, factionId: fc), Is.EqualTo(HistoricalAvailability.UnlistedInEra));
            Assert.That(units.GetHistoricalAvailability("early", 3050, factionId: fc), Is.EqualTo(HistoricalAvailability.BeforeIntroduction));
            Assert.That(units.GetHistoricalAvailability("early", 3061, factionId: fc), Is.EqualTo(HistoricalAvailability.ListedInEra));
            Assert.That(units.Query(new UnitCatalogQuery { Year = 3041, FactionId = fc, PlayableOnly = true }).Select(u => u.Id),
                Is.EquivalentTo(new[] { "other" }));
        }

        [Test, Explicit("Requires the installed MekBay snapshot.")]
        public void FederatedEquipmentMatchesTheHistoricalParentUnionAndNativeList()
        {
            var catalog = LocalUnitDatabase.Load(Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG"));
            string[] Pool(int year, string faction) => catalog.Query(new UnitCatalogQuery
                { Year = year, FactionId = faction, PlayableOnly = true }).Select(unit => unit.Id).ToArray();
            foreach (int year in new[] { 3028, 3041, 3049 })
            {
                var parents = Pool(year, "mul:29").Union(Pool(year, "mul:60")).ToArray();
                Assert.That(parents, Is.Not.Empty);
                Assert.That(Pool(year, "mul:84"), Is.EquivalentTo(parents));
                Debug.Log($"FC {year}: {parents.Length} deployable parent-list variants");
            }
            Assert.That(Pool(3025, "mul:84"), Is.Empty);
            foreach (int year in new[] { 3050, 3061 })
            {
                var native = Pool(year, "mul:84");
                Assert.That(native, Is.Not.Empty);
                Assert.That(Pool(year, "mul:29").Union(Pool(year, "mul:60")).Except(native), Is.Not.Empty);
                Debug.Log($"FC {year}: {native.Length} native deployable variants");
            }
        }

        [Test, Explicit("Checks every supported month using the installed atlas and unit catalog.")]
        public void MercenaryHallCoverageByMonth()
        {
            var atlas = new StrategicAtlas(StrategicCatalogFile.Read(Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_ATLAS")));
            var catalog = LocalUnitDatabase.Load(Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG"));
            var service = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy());
            var contracts = new CampaignContractCatalog(catalog, atlas, null, null, service);
            var coverage = new System.Collections.Generic.List<string>();
            var missing = new System.Collections.Generic.HashSet<string>();
            var recordedWorlds = atlas.Named.Values.Where(w => w.Facts.Any(f => f.Key == "hiringHall")).ToArray();
            int checkedMonths = 0, total = 0;
            for (int year = 2005; year <= 3061; year++)
            for (int m = 1; m <= 12; m++)
            {
                int month = year * 100 + m;
                var expected = service.Territories(month, CampaignCareer.Military).Select(f => f.Key)
                    .Where(id => id != "mul:27" || month < 303001 || month >= 305202).ToArray();
                var actual = service.Territories(month, CampaignCareer.Mercenary).Select(f => f.Key).ToArray();
                foreach (var id in expected.Except(actual)) missing.Add($"{month} {id}");
                Assert.That(actual.Except(expected), Is.Empty, month.ToString());
                var adapted = service.AdaptedHalls(month);
                var start = new CampaignStart("Company", month, CampaignCareer.Mercenary, "mul:34",
                    null, null, 0, CommanderSurvival.Protected, false);
                var count = adapted.Count;
                foreach (var world in recordedWorlds)
                {
                    var profile = new StrategicPlanetaryProfile(world, month * 100 + 1);
                    if (!CampaignCreation.QualifyingHall(profile.Primary("hiringHall"))) continue;
                    var ownership = world.Ownership(profile.Date);
                    if (ownership.State != StrategicOwnership.Owned) continue;
                    var owner = atlas.Factions[ownership.Owners[0]];
                    if (owner.MulIds.Append(owner.ExistingId).Any(actual.Contains)) count++;
                }
                var draws = Enumerable.Range(0, count).Select(i => service.Resolve(start, new HallDraw(i, count))).ToArray();
                Assert.That(draws.Select(d => d.Territory).Distinct(), Is.EquivalentTo(actual), month.ToString());
                Assert.That(draws.Select(d => d.System).Distinct().Count(), Is.EqualTo(count));
                foreach (var site in draws)
                {
                    var world = atlas.Systems[site.System];
                    var profile = new StrategicPlanetaryProfile(world, month * 100 + 1);
                    if (adapted.Contains(site.System))
                    {
                        Assert.That(profile.Population, Is.Not.EqualTo(0));
                        Assert.That(profile.Primary("hiringHall")?.Value, Is.Null.Or.EqualTo("MINOR").Or.EqualTo("QUESTIONABLE"));
                        Assert.That(contracts.HiringHall(new CampaignState { Month = month, LocationSystemId = site.System }), Is.EqualTo(3));
                    }
                    else Assert.That(CampaignCreation.QualifyingHall(profile.Primary("hiringHall")), Is.True);
                }
                total += actual.Length;
                checkedMonths++;
                if (month is 302501 or 304101 or 305001 or 306101)
                    coverage.Add(month + " " + string.Join(", ", draws.Select(d => d.Territory + " " +
                        atlas.Systems[d.System].Name + (adapted.Contains(d.System) ? " [C]" : " [recorded]"))));
            }
            Debug.Log($"Hall coverage: {checkedMonths} months, {total} territory-months, missing {missing.Count}\n" +
                string.Join("\n", coverage) + "\n" + string.Join(", ", missing.Take(10)));
            Assert.That(missing, Is.Empty);
        }

        private sealed class HallDraw : System.Random
        {
            private readonly int index, count;
            internal HallDraw(int index, int count) => (this.index, this.count) = (index, count);
            public override int Next(int maxValue)
            {
                Assert.That(maxValue, Is.EqualTo(count));
                return index;
            }
        }

        [Test]
        public void CampaignCreationFiltersHistoricalFactionsAndPinsARandomHall()
        {
            var catalog = Catalog(historical: true);
            var atlas = CampaignAtlas().Catalog;
            AddFaction(25, "Clan Wolf");
            AddFaction(74, "Marik-Stewart Commonwealth");
            var service = new CampaignCreation(catalog, new StrategicAtlas(atlas), new StrategicHistoryPolicy());
            Assert.That(service.Territories(302501, CampaignCareer.Military).Select(f => f.Key), Is.EqualTo(new[] { "mul:30" }));
            var start = new CampaignStart("Star Pilots", 302501, CampaignCareer.Mercenary, "mul:34",
                null, null, 0, CommanderSurvival.Protected, false);
            var chosen = service.Resolve(start, new System.Random(2));
            Assert.That(chosen.System, Is.EqualTo("terra"));
            Assert.That(chosen.Territory, Is.EqualTo("mul:30"));
            Assert.That(service.Resolve(chosen, null).System, Is.EqualTo(chosen.System));
            var military = new CampaignStart("Officer", 302501, CampaignCareer.Military, "mul:30",
                "mul:30", null, 0, CommanderSurvival.Protected, false);
            var officer = service.Resolve(military, new System.Random(3));
            Assert.That(officer.System, Is.EqualTo("terra").Or.EqualTo("minor"));
            var roster = new ArmyDraft(catalog);
            CampaignCreation.ConfigureRoster(roster, officer);
            Assert.That(roster.TryAdd("other", out var unit), Is.Null);
            var pilot = unit.Pilot;
            var custom = new BattlePilot(pilot.Id, pilot.Name, pilot.Callsign, pilot.Skill, pilot.Abilities.ToArray(),
                pilot.Portrait, "mul:25", pilot.CultureId);
            Assert.That(roster.ApplyPilot(unit, custom, ArmyOfficer.Commander, null, CampaignCreation.RosterRules), Is.Null);
            var store = new CampaignFileStore(Path.Combine(root, "Officer"));
            var state = service.Create(officer, roster, Guid.NewGuid(), 42, store);
            var saved = store.Load(state.Id);
            Assert.That(saved.LocationSystemId, Is.EqualTo(officer.System));
            Assert.That(saved.AllegianceFactionId, Is.EqualTo("mul:30"));
            Assert.That(saved.Pilots.Single().FactionBornId, Is.EqualTo("mul:25"));
            var clanStart = new CampaignStart("Company", 306101, CampaignCareer.Mercenary, "mul:34",
                "mul:25", null, 0, CommanderSurvival.Protected, false);
            Assert.That(service.SetupBlock(clanStart), Is.Null);
            Assert.That(service.AdaptedHalls(306101), Does.Contain("Clan Wolf"));
            Assert.That(service.Territories(306101, CampaignCareer.Military).Select(f => f.Key), Does.Contain("mul:25"));

            void AddFaction(int id, string name)
            {
                atlas.Factions = atlas.Factions.Append(new StrategicFaction { Id = name, Name = name, ExistingId = $"mul:{id}" }).ToArray();
                atlas.Systems = atlas.Systems.Append(new StrategicSystem
                {
                    Id = name, Name = name, X = id + 100,
                    Facts = new[] { new StrategicFact { Date = 30200101, Key = "faction", Values = new[] { name } },
                          new StrategicFact { Date = 30200101, Key = "population", Values = new[] { "100" } } }
                }).ToArray();
            }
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
            var company = GameObject.Find("Company name").GetComponent<TMP_InputField>();
            string initialName = company.text;
            Assert.That(initialName, Is.Not.Empty);
            Assert.That(Button("Random company name").transform.parent, Is.SameAs(company.transform));
            Click("Random company name");
            Assert.That(company.text, Is.Not.EqualTo(initialName));
            company.text = "   ";
            Assert.That(Button("Choose campaign force").interactable, Is.False);
            Button("Choose campaign force").onClick.Invoke();
            Assert.That(hud.HasOpenArmyBuilder, Is.False);
            company.text = "Calendar Company";
            Assert.That(Button("Starting faction").interactable, Is.False);
            Assert.That(Button("Starting location").GetComponentInChildren<HudText>().text, Is.EqualTo("Random"));
            Click("Career");
            Pick("Military");
            Assert.That(Button("Starting location").interactable, Is.False);
            Assert.That(Button("Starting faction").interactable, Is.True);
            Assert.That(Button("Choose campaign force").interactable, Is.False);
            Click("Starting faction");
            Pick("Free Worlds League");
            Assert.That(Button("Choose campaign force").interactable, Is.True);
            Click("Career");
            Pick("Mercenary");
            Click("Starting location");
            Pick("Free Worlds League");
            Click("Commander survival");
            Pick("Permadeath · death ends campaign");
            Click("Choose campaign force");
            Assert.That(hud.HasOpenArmyBuilder, Is.True);
            var start = Field<CampaignStart>(hud, "campaignStart");
            Assert.That(start.System, Is.EqualTo("terra"));
            Assert.That(start.Territory, Is.EqualTo("mul:30"));
            Assert.That(start.Faction, Is.EqualTo("mul:34"));
            Assert.That(GameObject.Find("REDFOR column"), Is.Null);
            var searchHint = (TMP_Text)GameObject.Find("Catalog search").GetComponent<TMP_InputField>().placeholder;
            Assert.That(searchHint.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
            Assert.That(searchHint.overflowMode, Is.EqualTo(TextOverflowModes.Ellipsis));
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
            Assert.That(Field<CampaignStart>(hud, "campaignStart").System, Is.EqualTo(start.System));
            Assert.That(roster.Slots, Does.Contain(commander));
            Assert.That(roster.Slots.All(slot => slot.VariantId == "other"), Is.True);
            CaptureCampaign("StartingForce", builder);
            Assert.That(roster.Slots.All(slot => slot.Pilot.FactionBorn == "mul:30"), Is.True);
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
            Assert.That(opening.StartingTerritory, Is.EqualTo("mul:30"));
            Assert.That(opening.StartingSystem, Is.EqualTo("terra"));
            Assert.That(state.AllegianceFactionId, Is.EqualTo("mul:34"));
            Assert.That(state.Pilots.All(pilot => pilot.AllegianceFactionId == "mul:34"), Is.True);
            Assert.That(state.Pilots.All(pilot => pilot.FactionBornId == "mul:30"), Is.True);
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
            Assert.That(GameObject.Find("Campaign company"), Is.Null);
            Assert.That(GameObject.Find("Strategic map viewport").GetComponent<RectTransform>().anchorMin.x, Is.Zero);
            Assert.That(GameObject.Find("Strategic panel title").transform.parent.name, Is.EqualTo("Strategic Map"));
            Assert.That(GameObject.Find("Set route origin"), Is.Null);
            Assert.That(GameObject.Find("Historical presets"), Is.Null);
            Assert.That(GameObject.Find("System information").GetComponent<HudText>().text, Does.Contain("Local market"));
            Assert.That(GameObject.Find("Contract scale"), Is.Null);
            Assert.That(GameObject.Find("Employer transportation coverage"), Is.Null);
            Assert.That(Button("Review campaign travel").interactable, Is.False);
            Click("Campaign menu");
            Click("Company overview");
            Assert.That(GameObject.Find("Company overview dialog"), Is.Not.Null);
            Click("Military service");
            Assert.That(Button("Confirm transaction").interactable, Is.True);
            Assert.That(Object.FindObjectsByType<HudText>().Any(label => label.text.Contains("Minimum commitment")), Is.True);
            CaptureCampaign("ServiceReview");
            Click("Cancel");
            Assert.That(store.Load(state.Id).Career, Is.EqualTo(CampaignCareer.Mercenary));
            Click("Campaign menu");
            Click("Company overview");
            Click("Close company overview");
            Click("Factions");
            Assert.That(GameObject.Find("Factions window"), Is.Not.Null);
            Assert.That(GameObject.Find("Company overview dialog"), Is.Null);
            Assert.That(GameObject.Find("Neutral marker"), Is.Not.Null);
            Assert.That(GameObject.Find("Factions window").GetComponentsInChildren<HudText>()
                .Any(label => label.text.Contains("Free Worlds League · Local")), Is.True);
            CaptureCampaign("Factions");
            Click("Close campaign economy");
            GameObject.Find("Find system").GetComponent<TMP_InputField>().text = "independent";
            Click("Strategic search result 1");
            var info = GameObject.Find("System information").GetComponent<HudText>();
            StringAssert.Contains("Independent", info.text);
            StringAssert.Contains("From Terra", info.text);
            StringAssert.Contains("1 jump · 20 LY", info.text);
            StringAssert.Contains("Hiring hall · MINOR", info.text);
            StringAssert.DoesNotContain("Original", info.text);
            StringAssert.DoesNotContain("Population:", info.text);
            Click("Planetary details");
            StringAssert.Contains("Population:", info.text);
            StringAssert.DoesNotContain("[source", info.text);
            Click("Planetary details");
            CaptureCampaign("MapDestination");
            var mode = (RectTransform)Button("Strategic map mode").transform;
            var search = (RectTransform)GameObject.Find("Find system").transform;
            Assert.That(mode.offsetMax.y, Is.LessThanOrEqualTo(0));
            Assert.That(search.offsetMax.y, Is.LessThanOrEqualTo(mode.offsetMin.y));
            Click("Review campaign travel");
            Assert.That(Button("Confirm transaction").interactable, Is.True);
            Assert.That(GameObject.Find("Switch campaign economy"), Is.Null);
            Assert.That(Object.FindObjectsByType<HudText>().Any(label => label.text.Contains("Employer reimbursement")), Is.True);
            CaptureCampaign("MapReview");
            Click("Cancel");
            Assert.That(store.Load(state.Id).Revision, Is.EqualTo(state.Revision));
            Assert.That(strategic.PlayerSystemId, Is.EqualTo("terra"));
            Click("Contracts");
            Assert.That(GameObject.Find("Generate local offers"), Is.Null);
            Assert.That(GameObject.Find("Contract Available"), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<Button>().Any(b => b.name.StartsWith("Review enlistment", StringComparison.Ordinal)), Is.False);
            var firstBoard = store.Load(state.Id);
            var offers = CampaignContracts.Read(firstBoard).Offers;
            Assert.That(offers, Has.Length.EqualTo(2));
            Assert.That(offers.All(offer => offer.Employer == "mul:30"), Is.True);
            Assert.That(firstBoard.AllegianceFactionId, Is.EqualTo("mul:34"));
            CaptureCampaign("ContractsAvailable");
            foreach (var label in GameObject.Find("Contract cards").GetComponentsInChildren<HudText>())
            {
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, label.text);
                Assert.That(label.textInfo.characterCount, Is.Positive, label.text);
            }
            Click("Contract Active");
            Assert.That(GameObject.Find("Contract cards").GetComponentsInChildren<HudText>().Any(label =>
                label.text.Contains("No active contract")), Is.True);
            Click("Contract History");
            Click("Contract Available");
            Assert.That(Button("Review contract acceptance").interactable, Is.False);
            CaptureCampaign("ContractsBlocked");
            Click("Close contracts");
            Click("Contracts");
            Assert.That(store.Load(state.Id).Revision, Is.EqualTo(firstBoard.Revision));
            Assert.That(store.Load(state.Id).RandomState, Is.EqualTo(firstBoard.RandomState));
            Click("Close contracts");
            Click("Personnel");
            Assert.That(GameObject.Find("Personnel roster"), Is.Not.Null);
            CaptureCampaign("Personnel");
            Click("Category Mech");
            Assert.That(Button("Edit campaign pilot identity"), Is.Not.Null);
            Click("Category VTOL");
            Assert.That(GameObject.Find("Edit campaign pilot identity"), Is.Null);
            Click("Category All");
            Click("Recruit personnel");
            Assert.That(GameObject.Find("Return to personnel"), Is.Not.Null);
            Click("Return to personnel");
            Click("Edit campaign pilot identity");
            Assert.That(GameObject.Find("Increase pilot skill rating"), Is.Null);
            GameObject.Find("Pilot name input").GetComponent<TMP_InputField>().text = "Edited campaign pilot";
            Click("Apply pilot");
            var edited = store.Load(state.Id).Pilots.Single(pilot => pilot.Id == state.CommanderId);
            Assert.That(edited.Name, Is.EqualTo("Edited campaign pilot"));
            Assert.That(edited.FactionBornId, Is.EqualTo("mul:30"));
            Assert.That(edited.AllegianceFactionId, Is.EqualTo("mul:34"));
            Click("Change equipment or reserve");
            Pick("Send to reserve");
            Click("Confirm personnel transaction");
            Assert.That(store.Load(state.Id).Units.Any(unit => unit.PilotId == state.CommanderId), Is.False);
            Click("Close campaign personnel");
            Assert.That(GameObject.Find("Workshop"), Is.Null);
            GameObject.Find("Headquarters navigation").transform.Find("Units").GetComponent<Button>().onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            Assert.That(GameObject.Find("Campaign Units"), Is.Not.Null);
            Assert.That(GameObject.Find("Army unit card"), Is.Not.Null);
            Assert.That(GameObject.Find("Unit condition icon"), Is.Not.Null);
            Assert.That(GameObject.Find("Deployment eligibility icon"), Is.Not.Null);
            Assert.That(GameObject.Find("Unit condition icon").GetComponent<HudIconGraphic>().Icon, Is.EqualTo(HudIcon.Structure));
            Assert.That(GameObject.Find("Deployment eligibility icon").GetComponent<HudIconGraphic>().Icon,
                Is.EqualTo(HudIcon.Confirm).Or.EqualTo(HudIcon.Miss));
            CaptureCampaign("Units");
            Assert.That(GameObject.Find("Paint unit model"), Is.Not.Null);
            GameObject.Find("Equipment search").GetComponent<TMP_InputField>().text = "Test TEST";
            Assert.That(GameObject.Find("Army unit card"), Is.Not.Null);
            GameObject.Find("PV Max").GetComponent<TMP_InputField>().text = "0";
            Assert.That(GameObject.Find("Army unit card"), Is.Null);
            Click("Reset equipment filters");
            GameObject.Find("Equipment search").GetComponent<TMP_InputField>().text = "No matching chassis";
            Assert.That(GameObject.Find("Army unit card"), Is.Null);
            Click("Reset equipment filters");
            GameObject.Find("Long Max").GetComponent<TMP_InputField>().text = "0";
            Assert.That(GameObject.Find("Army unit card"), Is.Null);
            Click("Reset equipment filters");
            var uncrewed = Object.FindObjectsByType<Button>().Single(button =>
                button.name == "Unit card body" && button.transform.Find("Edit card pilot")?.gameObject.activeSelf == false);
            uncrewed.onClick.Invoke();
            Click("Assign crew");
            Pick("Edited campaign pilot · Skill 4");
            Click("Confirm Workshop order");
            Assert.That(store.Load(state.Id).Units.Any(unit => unit.PilotId == state.CommanderId), Is.True);
            Assert.That(GameObject.Find("Army unit card"), Is.Not.Null);
            Click("Close campaign units");
            Click("Market");
            Assert.That(GameObject.Find("Campaign economy"), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<HudText>().Any(label => label.text.StartsWith("Terra · ")), Is.True);
            Assert.That(GameObject.Find("Army unit card"), Is.Not.Null);
            Assert.That(GameObject.Find("Edit card pilot"), Is.Null);
            Assert.That(GameObject.Find("Paint unit model"), Is.Null);
            Assert.That(GameObject.Find("Equipment transaction").GetComponent<HudText>().text, Does.Contain("C-Bills"));
            Assert.That(GameObject.Find("Recruit personnel"), Is.Null);
            Click("Market sell");
            Assert.That(GameObject.Find("Sell equipment"), Is.Not.Null);
            Click("Market buy");
            Assert.That(GameObject.Find("Buy equipment"), Is.Not.Null);
            CaptureCampaign("Market");
            long price = CampaignEconomy.Read(store.Load(state.Id)).Markets.Single().Stock.Single(s => s.Variant == "other").Price;
            Click("Buy equipment");
            Assert.That(Button("Confirm transaction").interactable, Is.True);
            Click("Confirm transaction");
            var bought = store.Load(state.Id);
            Assert.That(bought.Units.Length, Is.EqualTo(state.Units.Length + 1));
            Assert.That(bought.Units.Single(unit => !unit.PilotId.HasValue).VariantId, Is.EqualTo("other"));
            Assert.That(bought.Treasury, Is.EqualTo(state.Treasury - price));
            Click("Switch campaign economy");
            Assert.That(GameObject.Find("Finances window"), Is.Not.Null);
            Assert.That(GameObject.Find("Transaction history").GetComponentsInChildren<HudText>()
                .Any(text => text.text.Contains("Equipment purchase")), Is.True);
            Click("Maintenance breakdown");
            var projected = Field<CampaignSession>(strategic, "campaignSession").PreviewAdvance();
            var finance = GameObject.Find("Finances window");
            var amounts = finance.GetComponentsInChildren<HudText>();
            Assert.That(amounts.Any(text => text.text == $"{projected.ProjectedBalance:N0} C-Bills"), Is.True);
            Assert.That(amounts.Any(text => text.text == $"-{projected.Maintenance.Value.Cost:N0}" && text.color.r > text.color.g), Is.True);
            Assert.That(amounts.Any(text => text.text.Contains("Personnel · ")), Is.True);
            Assert.That(store.Load(state.Id).Revision, Is.EqualTo(bought.Revision));
            CaptureCampaign("Finances");
            Click("Preview Advance Month");
            Assert.That(Button("Confirm transaction").interactable, Is.True);
            Click("Confirm transaction");
            var advanced = store.Load(state.Id);
            Assert.That(advanced.Month, Is.EqualTo(306102));
            Assert.That(advanced.Treasury, Is.EqualTo(projected.ProjectedBalance));
            Assert.That(advanced.Treasury, Is.LessThan(state.Treasury));
            Assert.That(CampaignEconomy.Read(advanced).Markets.Single().Month, Is.EqualTo(306102));
            Click("Close campaign economy");
            yield return null;
            Click("Review campaign travel");
            Click("Confirm transaction");
            var arrived = store.Load(state.Id);
            Assert.That(arrived.LocationSystemId, Is.EqualTo("independent"));
            Assert.That(arrived.Treasury, Is.EqualTo(advanced.Treasury - 1_000_000));
            Assert.That(strategic.PlayerSystemId, Is.EqualTo("independent"));
            Assert.That(Button("Review campaign travel").interactable, Is.False);
            Click("Campaign menu");
            Click("Return to main menu");

            hud.CampaignAtlasForSave = () => atlas;
            Click("Load Game");
            Click("Campaign Saves");
            Click("Load campaign " + state.Id);
            hud.TickMainMenu();
            Assert.That(hud.HasOpenStrategicMap, Is.True);
            Assert.That(Field<StrategicMapView>(hud, "strategicMap").PlayerSystemId, Is.EqualTo("independent"));
            Click("Campaign menu");
            Click("Return to main menu");

            var unavailable = state.Copy();
            unavailable.Id = System.Guid.NewGuid();
            unavailable.LocationSystemId = "absent-from-local-atlas";
            store.Create(unavailable);
            File.SetLastWriteTimeUtc(Path.Combine(root, "Campaigns", $"campaign-{unavailable.Id:N}.json"),
                System.DateTime.UtcNow.AddMinutes(1));
            var lastSave = store.RecentFiles().First();
            Assert.That(lastSave.Id, Is.EqualTo(unavailable.Id));
            var loading = new System.Threading.Tasks.TaskCompletionSource<StrategicAtlas>();
            hud.CampaignAtlasForSave = () => loading.Task;
            Click("Continue");
            Assert.That(hud.HasOpenStrategicMap, Is.False);
            Assert.That(Button("Continue").interactable, Is.False);
            loading.SetResult(atlas.Result);
            hud.TickMainMenu(); // The latest campaign references an unavailable world.
            hud.TickMainMenu(); // The older campaign still resolves on the same atlas.
            Assert.That(hud.HasOpenStrategicMap, Is.True);
            Assert.That(Field<StrategicMapView>(hud, "strategicMap").PlayerSystemId, Is.EqualTo("independent"));
            Assert.That(store.Load(unavailable.Id).LocationSystemId, Is.EqualTo("absent-from-local-atlas"));
            Click("Campaign menu");
            Click("Return to main menu");
        }

        [Test]
        public void CampaignTransactionRowsMakeRoomForWrappedDescriptionsWhenScaleChanges()
        {
            var canvas = new GameObject("Finances canvas", typeof(Canvas));
            try
            {
                var content = HudWidgets.Rect(canvas.transform, "Transaction history");
                content.sizeDelta = new Vector2(620, 90);
                var row = HudWidgets.Rect(content, "Purchase");
                row.anchorMin = new Vector2(0, 1);
                row.anchorMax = Vector2.one;
                var label = HudWidgets.Label(row, "Description", "3025-01   Equipment purchase · J-37 Ordnance Transport (Original)", 15);
                HudWidgets.Fill(label.rectTransform, 5);
                label.rectTransform.offsetMax = new Vector2(-125, -5);
                label.textWrappingMode = TextWrappingModes.Normal;
                var initial = CampaignRowLayout.Fit(row, label, 30, 10);
                var next = HudWidgets.Rect(content, "Next transaction");
                next.anchoredPosition = new Vector2(0, -initial - 3);
                content.sizeDelta = new Vector2(290, 90);
                Canvas.ForceUpdateCanvases();
                Assert.That(row.rect.height, Is.GreaterThan(initial));
                Assert.That(-next.anchoredPosition.y, Is.EqualTo(row.rect.height + 3).Within(.1f));
                Assert.That(content.rect.height, Is.EqualTo(90 + row.rect.height - initial).Within(.1f));
                content.sizeDelta = new Vector2(620, content.rect.height);
                Assert.That(row.rect.height, Is.EqualTo(initial));
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [UnityTest]
        public IEnumerator CampaignUnitsApplyRepairAndHistoricalRefitAcrossMonthlyReload()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var catalog = Catalog();
            var data = CampaignAtlas().Catalog;
            var world = data.Systems.Single(system => system.Id == "terra");
            world.Facts = world.Facts.Append(new StrategicFact { Key = "repairFacility", Date = 30610101,
                Values = new[] { "yes" }, Evidence = StrategicEvidence.Override }).ToArray();
            var atlas = new StrategicAtlas(data);
            var store = new CampaignFileStore(Path.Combine(root, "Refit"));
            var start = new CampaignStart("Test Company", 306101, CampaignCareer.Mercenary, "mul:34", "mul:30", "terra",
                30_000_000, CommanderSurvival.Protected, false);
            var draft = new ArmyDraft(catalog);
            CampaignCreation.ConfigureRoster(draft, start);
            Assert.That(draft.TryAdd("other", out var slot), Is.Null);
            slot.Officer = ArmyOfficer.Commander;
            var state = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy()).Create(start, draft, Guid.NewGuid(), 44, store);
            var economy = new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas));
            var personnel = new CampaignPersonnel(catalog, economy);
            var workshop = new CampaignWorkshop(new CampaignWorkshopCatalog(catalog, atlas, personnel), economy);
            var calendar = new CampaignCalendarEngine(new ICampaignMonthlyRule[] { workshop, economy, personnel });
            var session = new CampaignSession(store, state.Id, calendar);
            var damage = session.PreviewAction(workshop.RecordTrack("damage", null, new[]
            {
                new WorkshopBattleDamage { UnitId = slot.Id, Armor = 1, Participated = true }
            }));
            Assert.That(session.Confirm(damage), Is.True);
            var canvas = GameObject.Find("Battlefield HUD").transform as RectTransform;
            var window = new CampaignWorkshopView(canvas, session, workshop, _ => { }, catalog, personnel, null);
            var repair = GameObject.Find("Unit details and orders").GetComponentsInChildren<Button>()
                .Single(button => button.name.StartsWith("Repair · ", StringComparison.Ordinal));
            repair.onClick.Invoke();
            Click("Confirm Workshop order");
            Assert.That(CampaignWorkshop.TrackCondition(store.Load(state.Id), slot.Id).Damage, Is.EqualTo(CampaignRepairLevel.Fit));
            Click("Change variant");
            var options = GameObject.Find("Available options").GetComponentsInChildren<Button>();
            Assert.That(options, Has.Length.EqualTo(1));
            options.Single().onClick.Invoke();
            Assert.That(Button("Confirm Workshop order").interactable, Is.True);
            CaptureCampaign("AcceptanceRefit");
            Click("Confirm Workshop order");
            var job = store.Load(state.Id);
            Assert.That(CampaignWorkshop.DeploymentBlock(job, slot.Id), Does.Contain("3061-02"));
            Assert.That(GameObject.Find("Deployment eligibility icon").GetComponent<HudIconGraphic>().Icon, Is.EqualTo(HudIcon.Miss));
            CaptureCampaign("AcceptanceRefitScheduled");
            window.Back();
            var reopened = new CampaignSession(store, state.Id, calendar);
            var forecast = reopened.PreviewAdvance();
            Assert.That(reopened.Confirm(forecast), Is.True);
            var saved = store.Load(state.Id);
            Assert.That(saved.Units.Single().VariantId, Is.EqualTo("early"));
            Assert.That(saved.Units.Single().PilotId, Is.EqualTo(state.CommanderId));
            Assert.That(saved.Treasury, Is.EqualTo(forecast.ProjectedBalance));
            Assert.That(CampaignWorkshop.DeploymentBlock(saved, slot.Id), Is.Null);
        }

        [Test]
        public void CampaignPaintPersistsThroughReloadAndTacticalProjection()
        {
            var catalog = Catalog();
            var atlas = CampaignAtlas();
            var store = new CampaignFileStore(Path.Combine(root, "Paint"));
            var service = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy());
            var start = new CampaignStart("Painters", 306101, CampaignCareer.Mercenary, "mul:34", "mul:30", "terra",
                30_000_000, CommanderSurvival.Protected, false);
            var roster = new ArmyDraft(catalog);
            CampaignCreation.ConfigureRoster(roster, start);
            Assert.That(roster.TryAdd("other", out var slot), Is.Null);
            slot.Officer = ArmyOfficer.Commander;
            var state = service.Create(start, roster, Guid.NewGuid(), 42, store);
            var economy = new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas));
            var personnel = new CampaignPersonnel(catalog, economy);
            var workshop = new CampaignWorkshop(new CampaignWorkshopCatalog(catalog, atlas, personnel), economy);
            var session = new CampaignSession(store, state.Id);
            string asset = MechGameplayVisuals.AssetIdFor(slot.Definition);
            if (asset == null) Assert.Ignore("Install the miniature catalog to test painting.");
            var preview = session.PreviewAction(workshop.Paint(slot.Id, asset, "Unit-Test"));
            Assert.That(preview.CanConfirm, Is.True, string.Join(" ", preview.Blockers));
            Assert.That(session.Confirm(preview), Is.True);
            var saved = store.Load(state.Id);
            Assert.That(saved.Treasury, Is.EqualTo(state.Treasury));
            Assert.That(saved.Units.Single().PaintAssetId, Is.EqualTo(asset));
            Assert.That(saved.Units.Single().PaintSchemeId, Is.EqualTo("Unit-Test"));
            Assert.That(personnel.PrepareTrackPilot(saved, slot.Id, out var definition, out _), Is.Null);
            Assert.That(definition.VisualPaint, Is.EqualTo("Unit-Test"));
            var card = CampaignCard.Owned(saved, saved.Units.Single(), personnel, CampaignWorkshop.Read(saved), catalog);
            Assert.That(ArmyDraft.RosterPaintFor(card.Slot), Is.EqualTo("Unit-Test"));
            Assert.That(ArmyDraft.ResolvePaint(slot.Definition, null, "unrelated-model", "Unit-Test"), Is.Not.EqualTo("Unit-Test"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CampaignPersonnelPreservesCommanderSurvivalAndBlocksFurtherTurnsAfterDeath(bool ends)
        {
            var survival = ends ? CommanderSurvival.Permadeath : CommanderSurvival.Protected;
            var catalog = Catalog();
            var roster = new ArmyDraft(catalog);
            var atlas = CampaignAtlas();
            var start = new CampaignStart("Command", 306101, CampaignCareer.Mercenary, "mul:34", "mul:30", "terra",
                CampaignCreation.DefaultTreasury, survival, false);
            CampaignCreation.ConfigureRoster(roster, start);
            Assert.That(roster.TryAdd("other", out var unit), Is.Null);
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
            var start = new CampaignStart("Hires", 306101, CampaignCareer.Mercenary, "mul:34", "mul:30", "terra",
                CampaignCreation.DefaultTreasury, CommanderSurvival.Protected, false);
            CampaignCreation.ConfigureRoster(roster, start);
            Assert.That(roster.TryAdd("other", out var unit), Is.Null);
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

        [UnityTest]
        public IEnumerator ContractForceRejectsLockedAndExcessUnitsWhilePreservingReservesAndTerms()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var catalog = Catalog();
            var atlas = CampaignAtlas();
            var graph = new StrategicJumpGraph(atlas.Catalog.Systems);
            var economy = new CampaignEconomy(new CampaignEconomyCatalog(catalog, atlas));
            var crew = new CampaignPersonnel(catalog, economy);
            var workshop = new CampaignWorkshop(new CampaignWorkshopCatalog(catalog, atlas, crew), economy);
            var rules = new CampaignContracts(new CampaignContractCatalog(catalog, atlas, graph, crew), economy, crew, workshop);
            var offer = new ContractOffer { Id = "test", Employer = "mul:30", Enemy = "mul:34", System = "terra",
                Kind = ContractKind.Raid, Focus = "Raid", Terms = new[] { 7, 7, 8, 8, 8 } };
            var ledger = new ContractLedger { OfferMonth = 306101, OfferSystem = "terra", Offers = new[] { offer } };
            var state = new CampaignState
            {
                Id = Guid.NewGuid(), CompanyName = "Reserve test", Month = 306101, LocationSystemId = "terra",
                GeneralReputation = 2, RandomState = 32, Treasury = 30_000_000,
                Units = new[] { "other", "other", "other", "other", "other", "late" }
                    .Select(variant => new CampaignUnit { VariantId = variant, Id = Guid.NewGuid() }).ToArray(),
                Extensions = new[] { new CampaignExtension { Id = "contracts/registry", Version = 1, Payload = CampaignContracts.Encode(ledger) } }
            };
            var store = new CampaignFileStore(Path.Combine(root, "Reserve"));
            store.Create(state);
            var session = new CampaignSession(store, state.Id);
            var view = new CampaignContractsView((RectTransform)GameObject.Find("Battlefield HUD").transform,
                session, rules, economy, atlas, graph, _ => { }, store, catalog, crew);
            Button Adjustment(string prefix, string sign) => GameObject.Find("Contract details").GetComponentsInChildren<HudText>()
                .Single(t => t.text.StartsWith(prefix, StringComparison.Ordinal)).transform.parent.Find(sign).GetComponent<Button>();
            Assert.That(Adjustment("Command ", "+").interactable, Is.False);
            Adjustment("Pay ", "+").onClick.Invoke();
            Assert.That(Adjustment("Pay ", "+").interactable, Is.False);
            Assert.That(Adjustment("Transport ", "−").interactable, Is.True);
            Adjustment("Transport ", "−").onClick.Invoke();
            Adjustment("Transport ", "−").onClick.Invoke();
            StringAssert.Contains("2/3", GameObject.Find("Negotiation points").GetComponentInChildren<HudText>().text);
            Assert.That(Adjustment("Transport ", "−").interactable, Is.False);
            Click("Select Force");
            string Key(int i) => "Select force unit " + state.Units[i].Id;
            var grid = GameObject.Find("Army roster").GetComponent<ScrollRect>();
            void ShowCard(int index)
            {
                if (GameObject.Find(Key(index)) != null) return;
                grid.verticalNormalizedPosition = 0;
                grid.onValueChanged.Invoke(grid.normalizedPosition);
                if (GameObject.Find(Key(index)) != null) return;
                grid.verticalNormalizedPosition = 1;
                grid.onValueChanged.Invoke(grid.normalizedPosition);
            }
            Assert.That(Button(Key(5)).interactable, Is.False);
            StringAssert.Contains("era", Button(Key(5)).GetComponent<HudHint>().Explanation);
            Assert.That(GameObject.Find("Army pilot name").GetComponent<HudText>().text, Is.EqualTo("Unassigned"));
            for (int i = 0; i < 4; i++) { ShowCard(i); Click(Key(i)); }
            ShowCard(4);
            Assert.That(Button(Key(4)).interactable, Is.False);
            StringAssert.Contains("capacity", Button(Key(4)).GetComponent<HudHint>().Explanation);
            ShowCard(0);
            Click(Key(0));
            ShowCard(4);
            Click(Key(4));
            Click("Return from force selection");
            Assert.That(Button("Review contract acceptance").interactable, Is.True);
            Click("Contract Scale 1");
            Assert.That(Button("Review contract acceptance").interactable, Is.False);
            Click("Contract Scale 2");
            Click("Contract Scale 3");
            Click("Review contract acceptance");
            var effects = GameObject.Find("Contract effects").GetComponentsInChildren<HudText>();
            Assert.That(effects.Any(t => t.text.Contains($"{5_500_000:N0} C-Bills/month")), Is.True,
                string.Join(" | ", effects.Select(t => t.text)));
            Click("Cancel contract transaction");
            Assert.That(session.Snapshot().Revision, Is.Zero);
            view.Back();

            // A signed reserve can remain uncrewed, but it cannot join the track.
            var pilot = new CampaignPilot { Id = Guid.NewGuid(), Name = "Track pilot", Skill = 4 };
            state.Id = Guid.NewGuid();
            state.Pilots = new[] { pilot };
            state.Units[0].PilotId = pilot.Id;
            ledger.Offers = Array.Empty<ContractOffer>();
            ledger.Active = new CampaignContract
            {
                Offer = offer, Terms = offer.Terms, Scale = 1, StartMonth = state.Month, PaidMonths = 1,
                Schedule = new[] { 1, 0, 0 }, Roster = state.Units.Take(4).Select(unit => unit.Id).ToArray(),
                Tracks = new[] { new ContractTrack { Id = "track", Month = state.Month, Scale = 1, Seed = 22 } }
            };
            state.Extensions[0].Payload = CampaignContracts.Encode(ledger);
            store.Create(state);
            session = new CampaignSession(store, state.Id);
            view = new CampaignContractsView((RectTransform)GameObject.Find("Battlefield HUD").transform,
                session, rules, economy, atlas, graph, _ => { }, store, catalog, crew);
            Click("Select Force");
            grid = GameObject.Find("Army roster").GetComponent<ScrollRect>();
            ShowCard(1);
            Assert.That(Button(Key(1)).interactable, Is.False);
            StringAssert.Contains("pilot", Button(Key(1)).GetComponent<HudHint>().Explanation);
            ShowCard(4);
            Assert.That(Button(Key(4)).interactable, Is.False);
            StringAssert.Contains("signed contract", Button(Key(4)).GetComponent<HudHint>().Explanation);
            ShowCard(0);
            Click(Key(0));
            StringAssert.Contains("24/100 Combat PV", GameObject.Find("Force totals").GetComponent<HudText>().text);
            Click("Return from force selection");
            Click("Review deployment");
            Assert.That(Button("Confirm contract transaction").interactable, Is.False);
            Click("Cancel contract transaction");
            view.Back();
        }

        [UnityTest]
        public IEnumerator CanopusBoardAndMilitaryOrdersUseSeparateCareersAndSavedTerms()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var hud = Object.FindAnyObjectByType<BattlefieldView>().Hud;
            var catalog = Catalog(canopus: true);
            hud.ConfigureUnitBrowser(catalog);
            var atlas = new StrategicAtlas(new StrategicCatalog
            {
                Factions = new[]
                {
                    new StrategicFaction { Id = "MOC", Name = "Magistracy of Canopus", ExistingId = "mul:33" },
                    new StrategicFaction { Id = "FWL", Name = "Free Worlds League", ExistingId = "mul:30" }
                },
                Systems = new[]
                {
                    new StrategicSystem { Id = "canopus", Name = "Canopus IV", Facts = new[]
                    {
                        new StrategicFact { Key = "faction", Values = new[] { "MOC" } },
                        new StrategicFact { Key = "hiringHall", Values = new[] { "C" } }
                    } },
                    new StrategicSystem { Id = "adjacent", Name = "Border", X = 24, Facts = new[]
                    {
                        new StrategicFact { Key = "faction", Values = new[] { "FWL" } }
                    } }
                }
            });
            var store = new CampaignFileStore(Path.Combine(root, "Canopus"));
            var service = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy());
            var load = Task.FromResult(atlas);
            MainMenuTestNavigation.Open();
            hud.OpenCampaignSetup(store, load);
            foreach (var career in new[] { CampaignCareer.Mercenary, CampaignCareer.Military })
            {
                string allegiance = career == CampaignCareer.Mercenary ? "mul:34" : "mul:33";
                var start = new CampaignStart("Canopus test", 306101, career, allegiance, "mul:33", "canopus",
                    CampaignCreation.DefaultTreasury, CommanderSurvival.Protected, false);
                var roster = new ArmyDraft(catalog);
                CampaignCreation.ConfigureRoster(roster, start);
                for (int i = 0; i < 4; i++) Assert.That(roster.TryAdd("other", out _), Is.Null);
                roster.Slots.First().Officer = ArmyOfficer.Commander;
                var state = service.Create(start, roster, Guid.NewGuid(), 30, store);
                hud.OpenStrategicMap(state, load);
                var map = Field<StrategicMapView>(hud, "strategicMap");
                float deadline = Time.realtimeSinceStartup + 10;
                while (!map.BenchmarkReady && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(map.BenchmarkReady, Is.True);
                Click("Finances");
                if (career == CampaignCareer.Military)
                {
                    Assert.That(GameObject.Find("Loans"), Is.Null);
                    Assert.That(GameObject.Find("Finances window").GetComponentsInChildren<HudText>()
                        .Any(text => text.text == "Military funding"), Is.True);
                    CaptureCampaign("MilitaryFinances");
                }
                else
                {
                    Click("Loans");
                    Assert.That(GameObject.Find("Loans window"), Is.Not.Null);
                    var input = GameObject.Find("Request loan amount").GetComponent<TMP_InputField>();
                    input.text = "20000001";
                    Assert.That(Button("Request loan").interactable, Is.False);
                    input.text = "1000001";
                    Assert.That(Button("Request loan").interactable, Is.True);
                    Assert.That(GameObject.Find("Loans window").GetComponentsInChildren<HudText>()
                        .Any(text => text.text == $"-{1_200_002:N0}"), Is.True);
                    CaptureCampaign("LoanQuote");
                    Click("Request loan");
                    Click("Cancel");
                    Assert.That(store.Load(state.Id).Revision, Is.EqualTo(state.Revision));
                    GameObject.Find("Request loan amount").GetComponent<TMP_InputField>().text = "1000001";
                    Click("Request loan");
                    Click("Confirm transaction");
                    Assert.That(CampaignEconomy.Read(store.Load(state.Id)).Loan.Balance, Is.EqualTo(1_200_002));
                    GameObject.Find("Repay loan amount").GetComponent<TMP_InputField>().text = "50000";
                    Click("Repay loan");
                    Click("Confirm transaction");
                    Assert.That(CampaignEconomy.LoanDue(CampaignEconomy.Read(store.Load(state.Id)).Loan), Is.EqualTo(50_001));
                    CaptureCampaign("LoanRepayment");
                    Click("Repay loan");
                    Click("Confirm transaction");
                    Assert.That(CampaignEconomy.Read(store.Load(state.Id)).Loan, Is.Null);
                    Click("Return to finances");
                }
                Click("Close campaign economy");
                Click("Factions");
                Assert.That(GameObject.Find("Factions window").GetComponentsInChildren<HudText>()
                    .Any(text => text.text.Contains("Magistracy of Canopus")), Is.True);
                CaptureCampaign("Factions" + career);
                Assert.That(GameObject.Find("Factions window").GetComponentsInChildren<HudText>().Any(text =>
                    text.text.Contains("Neutral   0")), Is.True);
                Click("Close campaign economy");
                Click("Contracts");
                var original = store.Load(state.Id);
                var ledger = CampaignContracts.Read(original);
                if (career == CampaignCareer.Mercenary)
                {
                    Assert.That(ledger.Offers.Length, Is.EqualTo(2));
                    Assert.That(ledger.Offers.Any(offer => offer.Employer == "mul:33"), Is.True);
                    Assert.That(original.AllegianceFactionId, Is.EqualTo("mul:34"));
                    Assert.That(original.Pilots.All(p => p.AllegianceFactionId == "mul:34"), Is.True);
                    Assert.That(original.Pilots.All(p => p.FactionBornId != "mul:34"), Is.True);
                    var offer = ledger.Offers.First(item => item.Employer == "mul:33");
                    Click("Select contract " + offer.Id);
                    Assert.That(GameObject.Find("Contract Scale 1"), Is.Not.Null);
                    var pay = Object.FindObjectsByType<HudText>().Single(label => label.text.StartsWith("Pay ", StringComparison.Ordinal));
                    var points = GameObject.Find("Negotiation points");
                    StringAssert.Contains("1/1", points.GetComponentInChildren<HudText>().text);
                    var hint = points.GetComponent<HudHint>();
                    hint.OnPointerEnter(null);
                    StringAssert.Contains("General reputation", GameObject.Find("Negotiation tooltip").GetComponentInChildren<HudText>().text);
                    hint.OnPointerExit(null);
                    var gain = pay.transform.parent.Find("+").GetComponent<Button>();
                    Assert.That(gain.interactable, Is.True);
                    gain.onClick.Invoke();
                    StringAssert.Contains("0/1", GameObject.Find("Negotiation points").GetComponentInChildren<HudText>().text);
                    var details = GameObject.Find("Contract details");
                    Assert.That(details.GetComponentsInChildren<HudText>().Any(t => t.text.Contains(
                        $"Offered · {ContractRules.MonthlyPay(1, offer.Terms[0]):N0} C-Bills/month")), Is.True);
                    Assert.That(details.GetComponentsInChildren<HudText>().Any(t => t.text.Contains(
                        $"Negotiated · {ContractRules.MonthlyPay(1, offer.Terms[0] + 1):N0} C-Bills/month")), Is.True);
                    Assert.That(details.GetComponentsInChildren<Button>().Where(b => b.name == "+").All(b => !b.interactable), Is.True);
                    Click("Reset offered terms");
                    StringAssert.Contains("1/1", GameObject.Find("Negotiation points").GetComponentInChildren<HudText>().text);
                    Object.FindObjectsByType<HudText>().Single(t => t.text.StartsWith("Pay ", StringComparison.Ordinal))
                        .transform.parent.Find("+").GetComponent<Button>().onClick.Invoke();
                    CaptureCampaign("Canopus");
                    Assert.That(store.Load(state.Id).Revision, Is.EqualTo(original.Revision));
                }
                else
                {
                    Assert.That(ledger.Offers, Is.Empty);
                    Assert.That(GameObject.Find("Contract Scale 1"), Is.Null);
                    Click("Faction command · native catalog");
                    Click("Confirm contract transaction");
                    Assert.That(CampaignMilitary.Read(store.Load(state.Id)).Parent, Is.EqualTo("native"));
                    CaptureCampaign("Orders");
                }
                var review = career == CampaignCareer.Military ? "Review orders" : "Review contract acceptance";
                Assert.That(Button(review).interactable, Is.False);
                Click("Select Force");
                Assert.That(GameObject.Find("Contract force selection"), Is.Not.Null);
                Assert.That(GameObject.Find("Equipment search"), Is.Not.Null);
                var first = "Select force unit " + original.Units[0].Id;
                Click(first);
                Assert.That(Button(first).GetComponentInChildren<HudText>().text, Is.EqualTo("Remove"));
                Click(first);
                Assert.That(Button(first).GetComponentInChildren<HudText>().text, Is.EqualTo("Add"));
                foreach (var unit in original.Units) Click("Select force unit " + unit.Id);
                StringAssert.Contains("96/150 Combat PV · 4/4 capacity", GameObject.Find("Force totals").GetComponent<HudText>().text);
                Click("Category VTOL");
                Assert.That(GameObject.Find(first), Is.Null);
                Click("Category All");
                Assert.That(Button(first).GetComponentInChildren<HudText>().text, Is.EqualTo("Remove"));
                Click("Return from force selection");
                Assert.That(Button(review).interactable, Is.True);
                if (career == CampaignCareer.Mercenary)
                    StringAssert.Contains("0/1", GameObject.Find("Negotiation points").GetComponentInChildren<HudText>().text);
                Click(career == CampaignCareer.Military ? "Review orders" : "Review contract acceptance");
                Assert.That(Button("Confirm contract transaction").interactable, Is.True);
                Assert.That(GameObject.Find("Contract effects").GetComponentsInChildren<HudText>().Any(label =>
                    label.text.Contains("Magistracy of Canopus")), Is.True);
                CaptureCampaign(career == CampaignCareer.Military ? "OrdersReview" : "ContractReview");
                Click("Confirm contract transaction");
                var signed = store.Load(state.Id);
                var active = CampaignContracts.Current(signed);
                Assert.That(active.Offer.Employer, Is.EqualTo("mul:33"));
                Assert.That(active.Roster, Is.EquivalentTo(original.Units.Select(unit => unit.Id)));
                Assert.That(signed.AllegianceFactionId, Is.EqualTo(allegiance));
                if (career == CampaignCareer.Military)
                    Assert.That(active.Terms, Is.EqualTo(CampaignMilitary.Terms(1, false)));
                else Assert.That(active.Terms[0], Is.EqualTo(active.Offer.Terms[0] + 1));
                Assert.That(GameObject.Find("Contract card " + active.Offer.Id), Is.Not.Null);
                CaptureCampaign("ContractsActive" + career);
                if (career == CampaignCareer.Mercenary)
                {
                    Click("Review breach");
                    Click("Confirm contract transaction");
                    var closed = CampaignContracts.Read(store.Load(state.Id));
                    Assert.That(closed.Archive.Single().Outcome, Is.EqualTo(ContractOutcome.Breach));
                    Assert.That(closed.Offers.Single().Id, Is.EqualTo(ledger.Offers.Single(item => item.Id != active.Offer.Id).Id));
                    Assert.That(GameObject.Find("Contract card " + active.Offer.Id), Is.Not.Null);
                    CaptureCampaign("ContractsHistory");
                    Click("Contract Available");
                    Assert.That(GameObject.Find("Contract card " + active.Offer.Id), Is.Null);
                    signed = store.Load(state.Id);
                }
                Click("Close contracts");
                Click("Contracts");
                Assert.That(store.Load(state.Id).Revision, Is.EqualTo(signed.Revision));
                if (career == CampaignCareer.Mercenary) Click("Contract History");
                Assert.That(GameObject.Find("Contract card " + active.Offer.Id), Is.Not.Null);
                Click("Close contracts");
                Click("Finances");
                var displayed = GameObject.Find("Finances window").GetComponentsInChildren<HudText>();
                var forecast = Field<CampaignSession>(map, "campaignSession").PreviewAdvance();
                Assert.That(displayed.Any(text => text.text == $"{forecast.ProjectedBalance:N0} C-Bills"), Is.True);
                if (forecast.Income > 0)
                    Assert.That(displayed.Any(text => text.text == $"+{forecast.Income:N0}" && text.color.g > text.color.r), Is.True);
                Assert.That(store.Load(state.Id).Revision, Is.EqualTo(signed.Revision));
                CaptureCampaign("FinanceForecast" + career);
                Click("Close campaign economy");
                Click("Campaign menu");
                Click("Return to main menu");
                yield return null;
            }
        }

        private static StrategicAtlas CampaignAtlas()
        {
            StrategicSystem Site(string id, double x, params string[] owners) => new()
            {
                Id = id, Name = id == "terra" ? "Terra" : id, X = x, Connector = id == "connector",
                Facts = new[]
                {
                    new StrategicFact { Date = 30200101, Key = "faction", Values = owners },
                    new StrategicFact { Date = 30200101, Key = "hiringHall", Values = new[] { id == "terra" ? "STANDARD" : "MINOR" } }
                }
            };
            return new StrategicAtlas(new StrategicCatalog
            {
                Factions = new[] { new StrategicFaction { Id = "FWL", Name = "Free Worlds League", ExistingId = "mul:30" } },
                Systems = new[] { Site("terra", 0, "FWL"), Site("minor", 10, "FWL"), Site("independent", 20, "IND"), Site("connector", 25),
                    Site("contested", 40, "FWL", "OTHER"), Site("abandoned", 60, "ABN") }
            });
        }

        private LocalUnitDatabase Catalog(bool historical = false, bool canopus = false)
        {
            const string unit = "{\"id\":\"early\",\"chassisId\":\"mech\",\"unitClass\":\"BattleMech\",\"introductionYear\":3059," +
                "\"metadata\":{\"chassis\":\"Test\",\"model\":\"TEST\",\"displayName\":\"Test\",\"tons\":50}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":24,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":4,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"1\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":12,\"primary\":true}],\"simulationAbilities\":[]}";
            string support = "\"nativeAvailability\":{\"factions\":[{\"id\":34,\"name\":\"Mercenary\"},{\"id\":30,\"name\":\"Free Worlds League\"}]}," +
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
            if (historical)
            {
                variants[1] = variants[1].Replace("3059", "3020");
                support = support.Replace("\"nativeAvailability\":{\"factions\":[", "\"nativeAvailability\":{\"factions\":[" +
                    "{\"id\":25,\"name\":\"Clan Wolf\"},{\"id\":74,\"name\":\"Marik-Stewart Commonwealth\"},")
                    .Replace("\"historyFactions\":[", "\"historyFactions\":[" +
                        "{\"id\":\"CW\",\"name\":\"Clan Wolf\",\"mulIds\":[25],\"periods\":[{\"start\":2800,\"end\":0}]}," +
                        "{\"id\":\"MS\",\"name\":\"Marik-Stewart Commonwealth\",\"mulIds\":[74],\"periods\":[{\"start\":3082,\"end\":0}]},")
                    .Replace("\"factionIds\":[30]", "\"factionIds\":[30,25]},{\"era\":\"SW-LR\",\"factionIds\":[30,25,74]");
            }
            if (canopus)
            {
                support = support.Replace("\"nativeAvailability\":{\"factions\":[", "\"nativeAvailability\":{\"factions\":[" +
                    "{\"id\":33,\"name\":\"Magistracy of Canopus\"},")
                    .Replace("\"historyFactions\":[", "\"historyFactions\":[" +
                        "{\"id\":\"MOC\",\"name\":\"Magistracy of Canopus\",\"mulIds\":[33],\"periods\":[{\"start\":2530,\"end\":0}]},")
                    .Replace("\"factionIds\":[30]", "\"factionIds\":[33,30]");
            }
            string path = Path.Combine(root, "catalog.json");
            File.WriteAllText(path, "{\"schemaVersion\":3,\"chassis\":[{\"id\":\"mech\",\"name\":\"Test\",\"unitClass\":\"BattleMech\"," +
                "\"modelReferenceId\":\"placeholder\"}],\"modelReferences\":[{\"id\":\"placeholder\"}],\"variants\":[" +
                string.Join(",", variants) + "]," + support + "}");
            return LocalUnitDatabase.Load(path);
        }

        private static void CaptureCampaign(string name, ArmyBuilderView builder = null, float renderScale = 1.2f)
        {
#if UNITY_EDITOR
            string directory = Environment.GetEnvironmentVariable("ALPHASTRIKE_CAMPAIGN_CAPTURE");
            if (string.IsNullOrEmpty(directory)) return;
            var canvas = GameObject.Find("Battlefield HUD").GetComponent<Canvas>();
            var camera = Camera.main;
            var original = canvas.renderMode;
            var scaler = canvas.GetComponent<CanvasScaler>();
            float scale = scaler.scaleFactor;
            var layout = new RenderTexture(1920, 1080, 24);
            var dimensions = builder == null ? default : (Field<float>(builder, "width"), Field<float>(builder, "height"), Field<float>(builder, "touch"));
            int mask = camera.cullingMask;
            using var capture = new MechRegionTests.Capture(camera, 1920, 1080);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + .1f;
                camera.cullingMask |= 1 << canvas.gameObject.layer;
                camera.targetTexture = layout;
                canvas.scaleFactor = scaler.scaleFactor = renderScale;
                builder?.Layout(1920 / renderScale, 1080 / renderScale, 38);
                Canvas.ForceUpdateCanvases();
                if (name.StartsWith("Map", StringComparison.Ordinal))
                    Object.FindAnyObjectByType<BattlefieldView>().Hud.TickStrategicMap(false);
                foreach (var preview in Object.FindObjectsByType<Camera>())
                    if (preview != camera && preview.targetTexture != null) preview.Render();
                Directory.CreateDirectory(directory);
                capture.Save(Path.Combine(directory, "CampaignUI_" + name + ".png"));
                if (name.StartsWith("Acceptance", StringComparison.Ordinal)) InspectLabels(directory, name);
                foreach (var row in Object.FindObjectsByType<HudText>().Where(text =>
                    text.name == "Army movement statistics" || text.name == "Army damage statistics"))
                {
                    row.ForceMeshUpdate();
                    Assert.That(row.isTextOverflowing, Is.False, row.name);
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(layout);
                canvas.scaleFactor = scaler.scaleFactor = scale;
                builder?.Layout(dimensions.Item1, dimensions.Item2, dimensions.Item3);
                canvas.renderMode = original;
                camera.cullingMask = mask;
            }
#endif
        }

        private static T Field<T>(object instance, string name) => (T)instance.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

        private static Button Button(string name)
        {
            var target = GameObject.Find(name);
            Assert.That(target, Is.Not.Null, name);
            return target.GetComponent<Button>();
        }

        private static void Click(string name)
        {
            var button = Button(name);
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.interactable, Is.True, name);
            button.onClick.Invoke();
        }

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
