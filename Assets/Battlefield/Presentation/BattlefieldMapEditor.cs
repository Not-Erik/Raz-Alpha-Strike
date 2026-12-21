using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private MapEditHistory editorHistory;
        private MapEditorView mapEditor;
        private MapLibrary mapLibrary;
        private MapDocument editedBoard;
        private bool editingPreview, mapEditorSuspended, editorLevels;
        private bool editorFromMainMenu;
        private MapSize editorReturnSize;
        private BattlefieldFixture editorReturnFixture;
        private ArmyBattleSetup editorReturnArmy, editorReturnMission;
        private (AttackMethod, bool, bool, bool, OptionalBattleRules) editorReturnRules;
        private bool allowEditorQuit;
        private MapEditorCommand editorTool = MapEditorCommand.Draw;
        private MapEditorAssets editorCatalog;
        private MapEditorAsset editorAsset;
        private MapEraseLayer eraseLayer;
        private int bridgeMode;
        private int movingFeature = -1;
        private bool editDepth;
        private string editorTerrain = "clear";
        private bool editorRoundedWoods;
        private int brushRadius, editorHeight = 1, editorDepth = 2, assetFacing, buildingHeight = 1;
        private Hex? bridgeStart;
        private string editorMapSource = "Existing";

        private void OpenMapEditor()
        {
            if (scenarioMode && editorHistory != null) { SwitchScenarioEditor(false); return; }
            OpenTerrainEditor();
        }

        private void OpenTerrainEditor()
        {
            if (animation.Busy) return;
            if (editorHistory == null)
            {
                editorFromMainMenu = hud.HasMainMenu;
                editorMapSource = generatedBoard != null ? "Generated" : editedBoard != null ? "Custom" : "Existing";
                var document = editedBoard?.Copy() ?? MapDocument.Capture(map, generatedBoard?.RoadPorts ??
                    streetLayout.ToDictionary(pair => pair.Key, pair => pair.Value.Ports));
                if (editedBoard == null && generatedBoard != null) AddGeneratedAssets(document, generatedBoard);
                editorHistory = new MapEditHistory(document);
                editorReturnSize = currentSize;
                editorReturnFixture = fixture;
                editorReturnArmy = constructedBattle;
                editorReturnMission = missionFixture;
                editorReturnRules = constructedRules;
            }
            proceduralCatalog ??= RazgrizTerrainCatalog.Load();
            var palette = new MapEditorAssets(terrains.Select(item => (item.Key, item.Value.label,
                new Color(item.Value.color[0], item.Value.color[1], item.Value.color[2]))), proceduralCatalog);
            palette.ApplyDatabaseOverrides();
            if (terrainEditorView == null)
            {
                editorCatalog = palette;
                editorAsset = editorCatalog.Find("clear");
                terrainEditorView = hud.CreateMapEditor(editorCatalog, ChooseMapEditorCommand,
                    SelectMapAsset, EditMapName, SyncMapEditor);
            }
            else
                editorCatalog.Replace(Enum.GetValues(typeof(EditorAssetTab)).Cast<EditorAssetTab>().SelectMany(palette.For));
            mapEditor = terrainEditorView;
            mapLibrary ??= new MapLibrary(Path.Combine(Application.persistentDataPath, "Maps"), terrains.Keys);
            mapEditorSuspended = false;
            hud.SetMapEditor(mapEditor, true);
            RebuildMapEditor(false);
        }

        private bool ConfirmMapQuit()
        {
            if (allowEditorQuit || editorHistory?.Dirty != true && !ScenarioDirty) return true;
            mapEditor.Visible(true);
            mapEditor.Confirm("Unsaved editor work", "Quit the game and discard unsaved editor changes?", "Quit", () =>
            {
                allowEditorQuit = true;
                Application.Quit();
            }, () => { if (!editingPreview || mapEditorSuspended) mapEditor.Visible(false); });
            return false;
        }

        private void RebuildMapEditor(bool keepCamera = true)
        {
            ResetEditorPreview();
            mapEditor.Validation(null);
            movingFeature = -1;
            var before = focus;
            float oldZoom = zoom;
            ShowMap(editorHistory.Document.Size, 0, editPreview: editorHistory.Document);
            if (keepCamera)
            {
                focus = before;
                zoom = oldZoom;
                MoveCamera(Vector2.zero, 0, 0, 0);
                UpdateCamera();
            }
            SyncMapEditor();
            if (scenarioMode) DrawScenarioMarkers();
        }

        private void SyncMapEditor()
        {
            if (scenarioMode) { SyncScenarioEditor(); return; }
            ResetEditorPreview();
            var active = mapEditor.Current?.Name ?? "No asset";
            string caption = editorTool == MapEditorCommand.Draw ? "Draw / Place" :
                editorTool == MapEditorCommand.Select ? "Select / Move" : editorTool.ToString();
            var context = EditorContext();
            var summary = string.Join(" · ", context.Take(2).Select(option => option.Label + " " + option.Value));
            mapEditor.Refresh(editorHistory, editorTool, $"{caption} · {mapEditor.Current?.Detail ?? active}\n{summary}", context);
        }

        private void SelectMapAsset(MapEditorAsset asset)
        {
            if (asset.Tab == EditorAssetTab.System) return;
            editorAsset = asset;
            if (asset.Kind == EditorAssetKind.Ground)
            {
                editorTerrain = asset.SourceId;
                editorRoundedWoods = asset.RoundedWoods;
            }
            bridgeStart = null;
        }

        private void EditMapName(string name)
        {
            try
            {
                if (editorHistory != null && editorHistory.RenameDraft(ArmyFile.CheckedSaveName(name)))
                    mapEditor.Validation(null);
            }
            catch (Exception issue) when (issue is IOException or InvalidDataException) { mapEditor.Status(issue.Message); }
            if (editorHistory != null) SyncMapEditor();
        }

        private void SelectEditorTool(MapEditorCommand tool)
        {
            editorTool = tool;
            bridgeStart = null;
            movingFeature = -1;
            SyncMapEditor();
        }

        private void ChooseMapEditorCommand(MapEditorCommand command)
        {
            if (scenarioMode) { ChooseScenarioCommand(command); return; }
            if (editorHistory.Editing) FinishEditorStroke();
            if (scenarioFile != null && command is (MapEditorCommand.New or MapEditorCommand.Generate or MapEditorCommand.Load))
            {
                SwitchScenarioEditor(true);
                ChooseScenarioMap();
                return;
            }
            switch (command)
            {
                case MapEditorCommand.New:
                    BeforeReplacing(() => mapEditor.Choose("New map", new[]
                    {
                        ("Small","Blank · Small"), ("Standard","Blank · Standard"), ("Large","Blank · Large"),
                        ("crossing","Example · River crossing"), ("district","Example · Stacked district"), ("mountain","Example · Mountain pass")
                    }, key =>
                    {
                        if (Enum.TryParse<MapSize>(key, out var size)) OpenDocument(MapDocument.Blank(size), false);
                        else GenerateEditorExample(key);
                    }));
                    return;
                case MapEditorCommand.Generate:
                    BeforeReplacing(ChooseEditorGeneration);
                    return;
                case MapEditorCommand.Load:
                    BeforeReplacing(() =>
                    {
                        string[] entries = mapLibrary.List();
                        if (entries.Length == 0) { mapEditor.Status("There are no saved maps."); return; }
                        mapEditor.Choose("Load map", entries.Select(name => (name, name)), name =>
                            ReportMapError(() => OpenDocument(mapLibrary.Read(name).Document, true)));
                    });
                    return;
                case MapEditorCommand.Save:
                case MapEditorCommand.Duplicate:
                    NameMap(command == MapEditorCommand.Duplicate, null);
                    return;
                case MapEditorCommand.Validate:
                    ValidateEditorMap();
                    return;
                case MapEditorCommand.Playtest:
                    HideEditorPreview();
                    mapEditorSuspended = true;
                    hud.SetMapEditor(mapEditor, false);
                    hud.OpenEditedMapArmyBuilder(editorHistory.Document.Copy(), ReturnFromMapArmyBuilder);
                    return;
                case MapEditorCommand.Return:
                    if (scenarioFile != null) { SwitchScenarioEditor(true); return; }
                    BeforeReplacing(() =>
                    {
                        HideEditorPreview();
                        editorHistory = null;
                        hud.SetMapEditor(mapEditor, false);
                        constructedBattle = editorReturnArmy;
                        missionFixture = editorReturnMission;
                        constructedRules = editorReturnRules;
                        ShowMap(editorReturnSize, 0, scenario: editorReturnFixture);
                        RestoreEditorMenu();
                    });
                    return;
                case MapEditorCommand.Undo:
                case MapEditorCommand.Redo:
                    if (command == MapEditorCommand.Undo ? editorHistory.Undo() : editorHistory.Redo()) RebuildMapEditor();
                    return;
                case MapEditorCommand.SwitchEditor:
                    OpenScenarioEditor();
                    return;
                case MapEditorCommand.Rotate:
                    assetFacing = (assetFacing + 1) % 6;
                    SelectEditorTool(MapEditorCommand.Rotate);
                    return;
                default:
                    SelectEditorTool(command);
                    return;
            }
        }

        private void GenerateEditorExample(string key)
        {
            switch (key)
            {
                case "crossing": OpenGeneratedDocument(MapSize.Small, new MapGenerationSettings(55211, MapBiome.Grassland, MapBiome.Forest, water: 66, roads: 70)); break;
                case "district": OpenGeneratedDocument(MapSize.Standard, new MapGenerationSettings(84192, MapBiome.Urban, MapBiome.Industrial, urban: 85, roads: 85)); break;
                default: OpenGeneratedDocument(MapSize.Large, new MapGenerationSettings(91757, MapBiome.Arctic, MapBiome.Mountain, elevation: 85, water: 80)); break;
            }
        }

        private void ChooseEditorGeneration()
        {
            mapEditor.Choose("Generated map size", Enum.GetNames(typeof(MapSize)).Select(item => (item, item)), size =>
            mapEditor.Choose("Biome", Enum.GetNames(typeof(MapBiome)).Select(item => (item, item)), biome =>
            mapEditor.Ask("Map seed", "7301", text =>
            {
                if (!int.TryParse(text, out int seed)) throw new FormatException("Enter a signed 32-bit seed.");
                OpenGeneratedDocument(Enum.Parse<MapSize>(size), new MapGenerationSettings(seed, Enum.Parse<MapBiome>(biome)));
            })));
        }

        private void OpenGeneratedDocument(MapSize size, MapGenerationSettings settings)
        {
            if (!ProceduralMapGenerator.TryGenerate(size, settings, null, out var board, out string issue))
            { mapEditor.Status(issue); return; }
            var document = MapDocument.Capture(board.Create(null, null, out _), board.RoadPorts);
            document.name = $"{settings.Biome} {settings.Seed}";
            AddGeneratedAssets(document, board);
            OpenDocument(document, false);
            editorMapSource = "Generated";
        }

        private void OpenDocument(MapDocument document, bool clean)
        {
            editorHistory = new MapEditHistory(document, clean);
            editorMapSource = "Custom";
            lastEditorHex = null;
            bridgeStart = null;
            mapEditor.Status(null);
            RebuildMapEditor(false);
        }

        private void BeforeReplacing(Action action)
        {
            if (!editorHistory.Dirty) { action(); return; }
            mapEditor.Confirm("Unsaved map", "Discard the unsaved changes? Cancel to return and save the current map.", "Discard", action);
        }

        private void NameMap(bool duplicate, string typed)
        {
            mapEditor.Ask(duplicate ? "Duplicate map" : "Save map", typed ?? editorHistory.Document.name + (duplicate ? " Copy" : ""), name =>
            {
                string expected = mapLibrary.Original(name);
                if (expected == null) SaveMap(name, null);
                else mapEditor.Confirm("Overwrite saved map?", $"Replace “{name}” with this map?", "Overwrite",
                    () => ReportMapError(() => SaveMap(name, expected)), () => NameMap(duplicate, name));
            });
        }

        private void SaveMap(string name, string expected)
        {
            var saved = mapLibrary.Save(editorHistory.Document, name, expected);
            editorHistory.RenameSaved(saved.name);
            SyncMapEditor();
            mapEditor.Status($"Saved {saved.name}.");
        }

        private string CheckEditorAssets()
        {
            var document = editorHistory.Document;
            foreach (var feature in document.features.Where(item => !string.IsNullOrEmpty(item.asset)))
            {
                var entry = proceduralCatalog?.Find(feature.asset);
                if (entry?.prefab == null) return $"Missing local prefab for {feature.label}. The logical structure is preserved.";
                if (!proceduralCatalog.TryPlace(entry, document.HexAt(feature.cells[0]), feature.rotation, out _, out var cells) ||
                    cells.Length != feature.cells.Length || cells.Any(cell => !document.Contains(cell) || !feature.cells.Contains(document.Index(cell))))
                    return $"{feature.label} does not match the installed rotated footprint.";
                if (!string.IsNullOrEmpty(feature.upper) &&
                    !RazgrizTerrainCatalog.CanStack(entry, proceduralCatalog.Find(feature.upper)))
                    return $"{feature.label} has an incompatible or missing upper storey.";
            }
            return null;
        }

        private void ReportMapError(Action action)
        {
            try { action(); }
            catch (Exception issue) when (issue is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException)
            { mapEditor.Status(issue.Message); }
        }

        private void ReturnFromMapArmyBuilder()
        {
            mapEditorSuspended = false;
            hud.SetMapEditor(mapEditor, true);
        }

        private void RestoreEditorMenu()
        {
            if (!editorFromMainMenu) return;
            editorFromMainMenu = false;
            hud.OpenEditorsMenu();
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Action openMapEditor;
        private MapEditorView mapEditorView;
        internal void ConfigureMapEditor(Action open) => openMapEditor = open;

        internal void OpenEditorsMenu()
        {
            OpenMainMenu();
            SetDrawer(Drawer.Editors);
        }

        internal MapEditorView CreateMapEditor(MapEditorAssets assets,
            Action<MapEditorCommand> command, Action<MapEditorAsset> selected, Action<string> rename, Action sync, bool scenario = false)
        {
            mapEditorView = new MapEditorView(canvasRect, assets, command, selected, rename, sync, ShowHint, scenario);
            mapEditorView.Layout(width, height, touch);
            return mapEditorView;
        }

        internal void SetMapEditor(MapEditorView editor, bool active)
        {
            SetDrawer(Drawer.None);
            if (active) { mapEditorView = editor; editor.Layout(width, height, touch); }
            editor.Visible(active);
            turnPanel.gameObject.SetActive(!active);
            phaseAction.gameObject.SetActive(!active);
            menuButton.gameObject.SetActive(!active);
            terrain.gameObject.SetActive(false);
            if (active && actionBarRect != null) actionBarRect.gameObject.SetActive(false);
            ShowUnit(null);
        }
    }
}
