using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class ScenarioEditorTests
    {
        private string root;
        private MapLibrary maps;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Scenario-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            maps = new MapLibrary(Path.Combine(root, "Maps"), new[] { "clear", "water", "woods", "planted-fields", "rough", "paved" });
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [Test]
        public void NamedScenariosRoundTripDuplicateAndExportOnlyLogicalReferences()
        {
            var catalog = Catalog();
            var initial = File(catalog, MissionKind.Strike);
            initial.EnemyAi = true;
            initial.EnemyDifficulty = AiDifficulty.Hard;
            var map = initial.GetMap();
            initial.Units.Add(new ScenarioUnitFile { Id = initial.Forces[0].Units[0].Id, Cell = map.Index(Hex.FromOffset(3, 5)),
                Turn = 0, Facing = HexDirection.SouthEast, ArmorDamage = 2, Heat = HeatStage.One });
            initial.Sites = new List<ScenarioSiteFile> { new() { Id = "hq", Name = "Relay", Cell = map.Index(Hex.FromOffset(7, 8)),
                Height = 2, Hidden = true, Construction = 6 } };
            var library = new ScenarioLibrary(Path.Combine(root, "Scenarios"), maps);
            library.Save(initial, "City relay", null, fork: false);
            var revision = library.Original("City relay");
            var restored = library.Load("City relay");
            Assert.That(restored.MapId, Is.EqualTo(initial.MapId));
            Assert.That(restored.Forces[0].Units[0].Pilot.Id, Is.EqualTo(initial.Forces[0].Units[0].Pilot.Id));
            Assert.That(restored.Units.Single().Heat, Is.EqualTo(HeatStage.One));
            Assert.That(restored.Sites.Single().Hidden, Is.True);
            Assert.That(restored.EnemyDifficulty, Is.EqualTo(AiDifficulty.Hard));
            var duplicate = library.Save(restored, "City relay copy", null, fork: true);
            Assert.That(duplicate.Id, Is.Not.EqualTo(restored.Id));
            library.Save(restored, "City relay", revision, fork: false);
            Assert.Throws<IOException>(() => library.Save(restored, "City relay", null, fork: false));
            string path = Path.Combine(root, "Export.json");
            library.Export(restored, path);
            Assert.That(System.IO.File.ReadAllText(path), Does.Contain("\"variantId\": \"scenario-mech\"").And.Not.Contain("m_Mesh"));
            Assert.That(library.Import(path).Units.Single().Cell, Is.EqualTo(restored.Units.Single().Cell));
            Assert.Throws<IOException>(() => library.Export(restored, path));
        }

        [Test]
        public void SavedMapIdentitySurvivesScenarioSelectionAndLegacyOverwrite()
        {
            string folder = Path.Combine(root, "Maps");
            Directory.CreateDirectory(folder);
            var old = MapDocument.Blank(MapSize.Small);
            old.name = "Legacy";
            System.IO.File.WriteAllText(Path.Combine(folder, "Legacy.json"), JsonUtility.ToJson(old));
            var (source, revision) = maps.Read(old.name);
            var first = new ScenarioFile();
            first.SetMap(source, "Custom");
            var updated = maps.Save(source, old.name, revision);
            var second = new ScenarioFile();
            second.SetMap(maps.Read(old.name).Document, "Custom");
            Assert.That(second.MapId, Is.EqualTo(first.MapId));
            Assert.That(maps.Save(updated, "Copy", null).id, Is.Not.EqualTo(updated.id));
        }

        [Test]
        public void GeneratedBoardSupportsSelectedMissionAndForces()
        {
            var catalog = Catalog();
            var file = File(catalog, MissionKind.ObjectiveRaid);
            file.Attacker = Team.Enemy;
            var recipe = new MapGenerationSettings(55211, MapBiome.Grassland);
            var board = BattlefieldView.GenerateScenarioBoard(file, catalog, MapSize.Small, recipe);
            file.SetMap(MapDocument.Capture(board.Create(null, null, out _), board.RoadPorts), "Generated");
            var setup = BattlefieldView.PrepareScenario(file, catalog, maps, out _);
            Assert.That(setup.Mission.Attacker, Is.EqualTo(Team.Enemy));
            Assert.That(setup.Mission.Kind, Is.EqualTo(MissionKind.ObjectiveRaid));
        }

        [TestCase(MissionKind.Strike)]
        [TestCase(MissionKind.Retreat)]
        [TestCase(MissionKind.ObjectiveRaid)]
        public void CoreDeploymentUsesAuthoredReinforcementFacingDamageHeatAndExit(MissionKind kind)
        {
            var catalog = Catalog();
            var file = File(catalog, kind);
            var document = file.GetMap();
            var blue = Hex.FromOffset(1, 7);
            var red = Hex.FromOffset(6, 9);
            var exit = Hex.FromOffset(0, 6);
            file.Forces[1].Units[0].Officer = ArmyOfficer.Commander;
            file.Units.Add(new ScenarioUnitFile { Id = file.Forces[0].Units[0].Id, Cell = document.Index(blue), Turn = 0 });
            file.Units.Add(new ScenarioUnitFile { Id = file.Forces[1].Units[0].Id, Turn = 2, ArmorDamage = 2, Heat = HeatStage.Two,
                Facing = HexDirection.NorthWest });
            file.Zones.Add(new ScenarioZoneFile { Side = Team.Enemy, Kind = ScenarioZoneKind.Reinforcement, First = 2, Last = 2,
                Cells = new List<int> { document.Index(red) } });
            file.Zones.Add(new ScenarioZoneFile { Side = Team.Allied, Kind = ScenarioZoneKind.Extraction, First = 2, Last = 3,
                Cells = new List<int> { document.Index(exit) } });
            var setup = BattlefieldView.PrepareScenario(file, catalog, maps, out _);
            var battleMap = setup.Edited.Create(setup.Mission, null, out var sites);
            var roster = new UnitRoster(battleMap);
            var turn = new BattleTurn(roster, 9, battlefieldSupport: false, optionalRules: OptionalBattleRules.None);
            BattleDeployment.Install(turn, setup.Force(Team.Allied).ForSimulation(), setup.Force(Team.Enemy).ForSimulation(),
                setup.Mission, sites, reserveSupport: false);
            Assert.That(turn.Mission.Results.Single().Unit.Position, Is.EqualTo(blue));
            Assert.That(setup.Mission.CanExitAt(battleMap, Team.Allied, exit, 1), Is.False);
            Assert.That(setup.Mission.CanExitAt(battleMap, Team.Allied, exit, 2), Is.True);
            Assert.That(setup.Mission.CanExitAt(battleMap, Team.Allied, Hex.FromOffset(0, 7), 2), Is.False);
            Assert.That(turn.RollInitiative(), Is.True);
            for (int i = 0; i < 50 && turn.Number < 2; i++) Step(turn);
            if (turn.Phase == TurnPhase.Initiative) Assert.That(turn.RollInitiative(), Is.True);
            var commander = turn.Mission.Commander(Team.Enemy);
            Assert.That(commander, Is.Not.Null);
            Assert.That(commander.Position, Is.EqualTo(red));
            Assert.That(commander.Facing, Is.EqualTo(HexDirection.NorthWest));
            Assert.That(commander.Readout.Heat, Is.EqualTo(HeatStage.Two));
            Assert.That(commander.Readout.Armor, Is.EqualTo(3));
        }

        [Test]
        public void CustomObjectivesDetectContradictoryWindowsLinksAndExtractionZones()
        {
            var catalog = Catalog();
            var file = File(catalog, MissionKind.Assault);
            file.Turns = 4;
            var hold = new ScenarioObjectiveFile { Name = "Hold", Site = "centerLine", First = 3, Consecutive = 3 };
            file.Objectives = new List<ScenarioObjectiveFile> { hold };
            Assert.Throws<InvalidDataException>(() => BattlefieldView.PrepareScenario(file, catalog, maps, out _));
            hold.Consecutive = 1;
            hold.Dependency = hold.Id;
            Assert.Throws<ArgumentException>(() => BattlefieldView.PrepareScenario(file, catalog, maps, out _));
            hold.Dependency = null;
            var exit = new ScenarioObjectiveFile { Name = "Depart", Kind = ObjectiveKind.Extract };
            file.Objectives.Add(exit);
            Assert.Throws<InvalidDataException>(() => BattlefieldView.PrepareScenario(file, catalog, maps, out _));
            file.Zones.Add(new ScenarioZoneFile { Side = Team.Allied, Kind = ScenarioZoneKind.Extraction, First = 2, Last = 4,
                Cells = new List<int> { file.GetMap().Index(Hex.FromOffset(0, 8)) } });
            exit.EligiblePilots = new[] { file.Forces[1].Units[0].Pilot.Id };
            Assert.Throws<InvalidDataException>(() => BattlefieldView.PrepareScenario(file, catalog, maps, out _));
            exit.EligiblePilots = new[] { file.Forces[0].Units[0].Pilot.Id };
            var mission = BattlefieldView.PrepareScenario(file, catalog, maps, out _).Mission;
            Assert.That(mission.Objectives.Count, Is.EqualTo(2));
            Assert.That(mission.Objectives[1].Includes(UnitKind.BattleMech, exit.EligiblePilots[0]), Is.True);
            Assert.That(mission.Objectives[1].Includes(UnitKind.BattleMech, file.Forces[1].Units[0].Pilot.Id), Is.False);
            exit.Required = 2;
            Assert.That(Assert.Throws<InvalidDataException>(() => BattlefieldView.PrepareScenario(file, catalog, maps, out _)).Message,
                Does.Contain("only 1 are eligible"));
        }

        [UnityTest]
        public IEnumerator SidebarPlacesMarkerUndoesAndKeepsItAcrossTerrainMode()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            MainMenuTestNavigation.Open();
            Click("Editors");
            var map = GameObject.Find("Map Editor").GetComponent<RectTransform>();
            var scenario = GameObject.Find("Scenario Editor").GetComponent<RectTransform>();
            Assert.That(map.anchoredPosition, Is.Not.EqualTo(scenario.anchoredPosition));
            view.OpenScenarioEditor();
            Assert.That(GameObject.Find("Map editor title").GetComponent<HudText>().text, Is.EqualTo("Scenario Editor"));
            Click("Map tab Objects");
            Pick("Objective sites");
            Pick("Cargo");
            view.PressScenarioHex(Hex.FromOffset(3, 8));
            Assert.That(GameObject.Find("Selected asset name").GetComponent<HudText>().text, Is.EqualTo("Cargo"));
            Click("Map editor Undo");
            Assert.That(GameObject.Find("Map editor Redo").GetComponent<Button>().interactable, Is.True);
            Click("Map editor Redo");
            Click("Map editor Menu");
            Click("Map editor SwitchEditor");
            Assert.That(GameObject.Find("Map editor title").GetComponent<HudText>().text, Is.EqualTo("Map Editor"));
            Click("Map editor Menu");
            Click("Map editor SwitchEditor");
            Assert.That(GameObject.Find("Map editor title").GetComponent<HudText>().text, Is.EqualTo("Scenario Editor"));
            Assert.That(GameObject.Find("Unsaved indicator").GetComponent<HudText>().text, Is.Not.Empty);
            Click("Map tab System");
            Pick("Battle");
            Pick("Mission and battle settings");
            Click("Map editor Details");
            Pick("Open Database Editor");
            Assert.That(GameObject.Find("Map editor title"), Is.Null);
            Click("Return from Database Editor");
            Assert.That(GameObject.Find("Map editor title").GetComponent<HudText>().text, Is.EqualTo("Scenario Editor"));
            Assert.That(GameObject.Find("Unsaved indicator").GetComponent<HudText>().text, Is.Not.Empty);
            Click("Map editor Menu");
            Click("Map editor Generate");
            Pick("Blank map");
            Pick("Small");
            Click("Map editor Replace");
            Click("Map tab Objects");
            Pick("Objective sites");
            Assert.That(Object.FindObjectsByType<Button>().Count(button => button.GetComponentInChildren<HudText>()?.text == "Cargo"), Is.EqualTo(1));
            Click("Map editor Undo");
            Assert.That(Object.FindObjectsByType<Button>().Count(button => button.GetComponentInChildren<HudText>()?.text == "Cargo"), Is.EqualTo(2));
            Click("Map editor Redo");
            Assert.That(Object.FindObjectsByType<Button>().Count(button => button.GetComponentInChildren<HudText>()?.text == "Cargo"), Is.EqualTo(1));

            static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
            static void Pick(string title)
            {
                Canvas.ForceUpdateCanvases();
                var match = Object.FindObjectsByType<Button>().FirstOrDefault(button =>
                    button.GetComponentInChildren<HudText>()?.text == title);
                Assert.That(match, Is.Not.Null, $"Visible control: {title}");
                match.onClick.Invoke();
            }
        }

        private static ScenarioFile File(LocalUnitDatabase catalog, MissionKind kind)
        {
            var file = new ScenarioFile { Template = kind, Historical = false, BattlefieldSupport = false };
            file.SetMap(MapDocument.Blank(MapSize.Small), "Custom");
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            {
                var draft = new ArmyDraft(catalog) { Historical = false, Budget = 100, Year = 3061 };
                Assert.That(draft.TryAdd("scenario-mech", out _), Is.Null);
                file.Forces[(int)side] = draft.ToFile(Guid.NewGuid(), side.ToString());
            }
            return file;
        }

        private LocalUnitDatabase Catalog()
        {
            const string json = "{\"schemaVersion\":3,\"chassis\":[{\"id\":\"chassis\",\"name\":\"Test\",\"unitClass\":\"BattleMech\",\"modelReferenceId\":\"model\"}]," +
                "\"modelReferences\":[{\"id\":\"model\",\"assetKey\":\"test-model\"}],\"variants\":[{\"id\":\"scenario-mech\",\"chassisId\":\"chassis\"," +
                "\"unitClass\":\"BattleMech\",\"introductionYear\":3059,\"metadata\":{\"chassis\":\"Test\"},\"card\":{\"TP\":\"BM\",\"PV\":25,\"SZ\":2," +
                "\"TMM\":2,\"OV\":1,\"Arm\":5,\"Str\":3,\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"1\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":10,\"primary\":true}],\"simulationAbilities\":[]}]}";
            string path = Path.Combine(root, "catalog.json");
            System.IO.File.WriteAllText(path, json);
            return LocalUnitDatabase.Load(path);
        }

        private static void Step(BattleTurn turn)
        {
            if (turn.Phase == TurnPhase.Movement && turn.ActiveTeam is { } move) turn.PassMovementSide(move);
            else if (turn.Phase == TurnPhase.Combat && turn.ActiveTeam is { } fire) turn.FinishCombatSide(fire);
            else if (turn.Phase == TurnPhase.End) turn.AdvanceEnd();
            else if (turn.Phase == TurnPhase.Initiative) turn.RollInitiative();
        }
    }
}
