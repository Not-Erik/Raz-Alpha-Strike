using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private MapDocument originalScenarioMap;

        private void ChooseScenarioCommand(MapEditorCommand command)
        {
            ScenarioError(() =>
            {
                switch (command)
                {
                    case MapEditorCommand.SwitchEditor: SwitchScenarioEditor(false); return;
                    case MapEditorCommand.New:
                        BeforeScenarioReplace(() => OpenScenarioFile(NewScenario(), clean: false)); return;
                    case MapEditorCommand.Load:
                        BeforeScenarioReplace(() => mapEditor.Choose("Load scenario", scenarioLibrary.List().Select(name => (name, name)),
                            name => ScenarioError(() => OpenScenarioFile(scenarioLibrary.Load(name), clean: true)))); return;
                    case MapEditorCommand.Import:
                        BeforeScenarioReplace(() => mapEditor.Ask("Import scenario JSON", "", path =>
                        {
                            var imported = scenarioLibrary.Import(path);
                            imported.Id = Guid.NewGuid();
                            OpenScenarioFile(imported, clean: false);
                        }));
                        return;
                    case MapEditorCommand.Export:
                        mapEditor.Ask("Export scenario JSON", "", path =>
                        {
                            scenarioLibrary.Export(ScenarioSnapshot(), path);
                            mapEditor.Status("Scenario exported.");
                        }); return;
                    case MapEditorCommand.Save: NameScenario(false); return;
                    case MapEditorCommand.Duplicate: NameScenario(true); return;
                    case MapEditorCommand.Generate: ChooseScenarioMap(); return;
                    case MapEditorCommand.Validate: ValidateScenarioEditor(play: false); return;
                    case MapEditorCommand.Playtest: ValidateScenarioEditor(play: true); return;
                    case MapEditorCommand.Return: BeforeScenarioReplace(CloseScenarioEditor); return;
                    case MapEditorCommand.Undo: RestoreScenarioStep(true); return;
                    case MapEditorCommand.Redo: RestoreScenarioStep(false); return;
                    case MapEditorCommand.Fill: EditScenarioDetails(); return;
                    case MapEditorCommand.Elevation: EditScenarioForces(); return;
                    default: SelectEditorTool(command); return;
                }
            });
        }

        private ScenarioFile NewScenario()
        {
            var file = new ScenarioFile();
            file.SetMap(editorHistory.Document, scenarioFile.MapSource);
            return file;
        }

        private void BeforeScenarioReplace(Action action)
        {
            if (ScenarioDirty)
                mapEditor.Confirm("Unsaved scenario", "Discard unsaved scenario and terrain changes?", "Discard", action);
            else action();
        }

        private void OpenScenarioFile(ScenarioFile file, bool clean)
        {
            scenarioFile = file;
            editorMapSource = file.MapSource;
            editorHistory = new MapEditHistory(file.GetMap());
            if (clean) MarkScenarioSaved();
            else { savedScenario = null; savedScenarioMap = null; savedScenarioMapName = null; }
            scenarioUndo.Clear(); scenarioRedo.Clear();
            RefreshScenarioAssets();
            RebuildMapEditor(false);
        }

        private ScenarioFile ScenarioSnapshot()
        {
            var snapshot = scenarioFile.Copy();
            snapshot.SetMap(editorHistory.Document);
            if (!Newtonsoft.Json.Linq.JToken.DeepEquals(snapshot.Map, scenarioFile.Map)) snapshot.MapSource = "Custom";
            return snapshot;
        }

        private void NameScenario(bool fork)
        {
            var draft = ScenarioSnapshot();
            mapEditor.Ask(fork ? "Duplicate scenario" : "Save scenario", draft.Name + (fork ? " Copy" : ""), name =>
            {
                var expected = scenarioLibrary.Original(name);
                if (expected != null)
                    mapEditor.Confirm("Overwrite scenario", $"Replace the saved scenario {name}?", "Overwrite",
                        () => ScenarioError(() => SaveScenario(draft, name, expected, fork)));
                else SaveScenario(draft, name, null, fork);
            });
        }

        private void SaveScenario(ScenarioFile draft, string name, string expected, bool fork)
        {
            scenarioFile = scenarioLibrary.Save(draft, name, expected, fork || !string.Equals(draft.Name, name, StringComparison.OrdinalIgnoreCase));
            editorHistory.RenameSaved(editorHistory.Document.name);
            MarkScenarioSaved();
            SyncScenarioEditor();
            mapEditor.Status($"Saved {scenarioFile.Name}.");
        }

        private void ChooseScenarioMap() => mapEditor.Choose("Scenario map source", new[]
        {
            ("current", "Opening battlefield"), ("custom", "Saved custom map"), ("blank", "Blank map"), ("generated", "Generate tactical map")
        }, key =>
        {
            switch (key)
            {
                case "current":
                    ReplaceScenarioMap(originalScenarioMap ?? editorHistory.Document, "Existing");
                    break;
                case "custom":
                    mapEditor.Choose("Saved custom maps", mapLibrary.List().Select(name => (name, name)),
                        name => ScenarioError(() => ReplaceScenarioMap(mapLibrary.Read(name).Document, "Custom")));
                    break;
                case "blank":
                    ChooseEnum<MapSize>("Blank map dimensions", size => ReplaceScenarioMap(MapDocument.Blank(size), "Custom"));
                    break;
                default:
                    ChooseEnum<MapSize>("Map dimensions", size => ChooseEnum<MapBiome>("Primary biome", biome =>
                        AskInt("Map seed", scenarioFile.LayoutSeed, int.MinValue, int.MaxValue, seed =>
                        {
                            var board = GenerateScenarioBoard(scenarioFile, hud.ScenarioCatalog, size, new MapGenerationSettings(seed, biome));
                            var document = MapDocument.Capture(board.Create(null, null, out _), board.RoadPorts);
                            AddGeneratedAssets(document, board);
                            document.name = $"{biome} {seed}";
                            ReplaceScenarioMap(document, "Generated");
                        })));
                    break;
            }
        });

        internal static ProceduralBoard GenerateScenarioBoard(ScenarioFile file, LocalUnitDatabase catalog, MapSize size,
            MapGenerationSettings settings)
        {
            // A replacement board clears authored positions, zones and sites. Reserve terrain for the retained template.
            var template = MissionTemplates.Create(file.Template, file.Attacker, file.Scale, file.LayoutSeed,
                file.Turns == 0 ? null : file.Turns);
            var mission = new MissionDefinition(template.Kind, template.Attacker, template.Scale, template.TurnLimit,
                template.Objectives, file.LayoutSeed, new ScenarioLayout(Array.Empty<ScenarioZone>(),
                    Array.Empty<(Team, int, ScenarioUnitStart)>(), ScenarioVictory.Template, false,
                    alliedHome: file.AlliedHome, enemyHome: file.EnemyHome));
            var forces = file.Forces.Select(force => force == null || catalog == null ? null : ArmyDraft.FromFile(catalog, force)
                .Slots.Where(slot => slot.Definition != null).ToArray()).ToArray();
            if (!ProceduralMapGenerator.TryGenerate(size, settings, mission, out var board, out string error,
                forces[0]?.Select(slot => slot.Definition).ToArray(), forces[1]?.Select(slot => slot.Definition).ToArray(),
                Commander(0), Commander(1), file.Rules)) throw new InvalidDataException(error);
            return board;

            int Commander(int side) => forces[side] == null ? -1 : Array.FindIndex(forces[side], slot => slot.Officer == ArmyOfficer.Commander);
        }

        private void ReplaceScenarioMap(MapDocument document, string source)
        {
            void Apply()
            {
                RememberScenarioEdit(scenarioFile.Copy(), editorHistory);
                scenarioFile.SetMap(document, source);
                editorMapSource = source;
                foreach (var unit in scenarioFile.Units) unit.Cell = null;
                scenarioFile.Zones.Clear();
                scenarioFile.Sites = null;
                editorHistory = new MapEditHistory(document);
                RefreshScenarioAssets();
                RebuildMapEditor(false);
                mapEditor.Status("Map changed. Review objective site references.");
            }
            if (editorHistory.Dirty || scenarioFile.Units.Any(item => item.Cell.HasValue) || scenarioFile.Zones.Count > 0 || scenarioFile.Sites?.Count > 0)
                mapEditor.Confirm("Replace scenario map", "Replace terrain and reset manual positions, zones, and sites? Forces and objective definitions are retained.",
                    "Replace", Apply);
            else Apply();
        }

        private void CloseScenarioEditor()
        {
            HideScenarioMarkers();
            HideEditorPreview();
            hud.SetMapEditor(mapEditor, false);
            scenarioFile = null; editorHistory = null; savedScenario = null; originalScenarioMap = null;
            savedScenarioMap = null; savedScenarioMapName = null;
            scenarioMode = scenarioPlaytest = false;
            scenarioUndo.Clear(); scenarioRedo.Clear();
            constructedBattle = editorReturnArmy;
            missionFixture = editorReturnMission;
            constructedRules = editorReturnRules;
            ShowMap(editorReturnSize, 0, scenario: editorReturnFixture);
            if (returnToSandbox)
            {
                returnToSandbox = false;
                OpenTacticalBuilder(TacticalMode.Sandbox);
            }
            else RestoreEditorMenu();
        }

        private void ChooseEnum<T>(string title, Action<T> accept) where T : struct, Enum =>
            mapEditor.Choose(title, Enum.GetNames(typeof(T)).Select(item => (item, item)), value => ScenarioError(() => accept(Enum.Parse<T>(value))));

        private void AskInt(string title, int current, int min, int max, Action<int> accept) =>
            mapEditor.Ask(title, current.ToString(), text =>
            {
                if (!int.TryParse(text, out int number) || number < min || number > max)
                    throw new InvalidDataException($"Enter a whole number from {min} to {max}.");
                accept(number);
            });

        private void EditScenarioDatabase()
        {
            if (animation.Busy || painterOpen) return;
            HideEditorPreview();
            mapEditorSuspended = true;
            hud.SetMapEditor(mapEditor, false);
            OpenDatabaseEditor(() =>
            {
                ReturnFromMapArmyBuilder();
                mapEditor.Validation(null);
                RefreshScenarioAssets();
                SyncScenarioEditor();
            });
        }

        private void EditScenarioForces()
        {
            HideEditorPreview();
            mapEditorSuspended = true;
            hud.SetMapEditor(mapEditor, false);
            hud.OpenScenarioArmyBuilder(ScenarioSnapshot(), edited =>
            {
                ReturnFromMapArmyBuilder();
                if (edited == null) return;
                EditScenario(() =>
                {
                    scenarioFile.Forces = edited.Forces;
                    scenarioFile.Year = edited.Year;
                    scenarioFile.Scale = edited.Scale;
                    scenarioFile.Historical = edited.Historical;
                    scenarioFile.SandboxSharedPv = edited.SandboxSharedPv;
                    scenarioFile.SandboxSharedCapacity = edited.SandboxSharedCapacity;
                    var slots = edited.Forces.SelectMany(force => force.Units).Select(unit => unit.Id).ToHashSet();
                    scenarioFile.Units.RemoveAll(unit => !slots.Contains(unit.Id));
                });
            });
        }
    }
}
