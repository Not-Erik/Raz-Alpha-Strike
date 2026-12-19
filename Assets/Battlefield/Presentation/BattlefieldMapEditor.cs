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
        private MapSize editorReturnSize;
        private BattlefieldFixture editorReturnFixture;
        private ArmyBattleSetup editorReturnArmy, editorReturnMission;
        private (AttackMethod, bool, bool, bool, OptionalBattleRules) editorReturnRules;
        private bool allowEditorQuit;
        private MapEditorCommand editorTool = MapEditorCommand.Terrain;
        private string editorTerrain = "clear";
        private int brushRadius, editorHeight = 1, editorDepth = 2, assetFacing, buildingHeight = 1;
        private BuildingKind buildingKind;
        private bool wall, fieldworks, editorRooftop, adjustDeck;
        private Hex? bridgeStart;
        private RazgrizTerrainCatalog.Entry editorAsset;

        private void OpenMapEditor()
        {
            if (animation.Busy) return;
            if (editorHistory == null)
            {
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
            mapEditor ??= hud.CreateMapEditor(terrains.Select(item => (item.Key, item.Value.label,
                new Color(item.Value.color[0], item.Value.color[1], item.Value.color[2]))), ChooseMapEditorCommand,
                terrain => { editorTerrain = terrain; SelectEditorTool(MapEditorCommand.Terrain); },
                delta => { brushRadius = Mathf.Clamp(brushRadius + delta, 0, 5); SyncMapEditor(); });
            mapLibrary ??= new MapLibrary(Path.Combine(Application.persistentDataPath, "Maps"), terrains.Keys);
            mapEditorSuspended = false;
            hud.SetMapEditor(mapEditor, true);
            RebuildMapEditor(false);
        }

        private bool ConfirmMapQuit()
        {
            if (allowEditorQuit || editorHistory?.Dirty != true) return true;
            mapEditor.Visible(true);
            mapEditor.Confirm("Unsaved map", "Quit the game and discard edits to this map?", "Quit", () =>
            {
                allowEditorQuit = true;
                Application.Quit();
            }, () => { if (!editingPreview || mapEditorSuspended) mapEditor.Visible(false); });
            return false;
        }

        private void RebuildMapEditor(bool keepCamera = true)
        {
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
        }

        private void SyncMapEditor() => mapEditor.Refresh(editorHistory, editorTerrain, editorTool, brushRadius, assetFacing);

        private void SelectEditorTool(MapEditorCommand tool)
        {
            editorTool = tool;
            bridgeStart = null;
            SyncMapEditor();
        }

        private void ChooseMapEditorCommand(MapEditorCommand command)
        {
            if (editorHistory.Editing) FinishEditorStroke();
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
                    ReportMapError(() =>
                    {
                        string issue = ProceduralMapGenerator.ValidateEditedMap(
                            editorHistory.Document.Create(null, null, out var sites), null, sites);
                        mapEditor.Status(issue ?? CheckEditorAssets() ?? "Map and all four edge approaches are valid.");
                    });
                    return;
                case MapEditorCommand.Playtest:
                    mapEditorSuspended = true;
                    hud.SetMapEditor(mapEditor, false);
                    hud.OpenEditedMapArmyBuilder(editorHistory.Document.Copy(), ReturnFromMapArmyBuilder);
                    return;
                case MapEditorCommand.Return:
                    BeforeReplacing(() =>
                    {
                        editorHistory = null;
                        hud.SetMapEditor(mapEditor, false);
                        constructedBattle = editorReturnArmy;
                        missionFixture = editorReturnMission;
                        constructedRules = editorReturnRules;
                        ShowMap(editorReturnSize, 0, scenario: editorReturnFixture);
                    });
                    return;
                case MapEditorCommand.Undo:
                case MapEditorCommand.Redo:
                    if (command == MapEditorCommand.Undo ? editorHistory.Undo() : editorHistory.Redo()) RebuildMapEditor();
                    return;
                case MapEditorCommand.Raise:
                    ReadMapNumber("Elevation / water surface", editorHeight, -128, 128, value =>
                    { editorHeight = value; SelectEditorTool(command); mapEditor.Status($"Paint elevation {value}."); });
                    return;
                case MapEditorCommand.Depth:
                    ReadMapNumber("Water depth in inches", editorDepth, 0, 256, value =>
                    { editorDepth = value; SelectEditorTool(command); mapEditor.Status($"Paint depth {value}″ on water."); });
                    return;
                case MapEditorCommand.Bridge:
                    mapEditor.Choose("Bridge approaches", new[] { ("ground", "Dry ground"), ("roof", "Allow rooftop connection"), ("level", "Adjust a bridge deck and its ramp levels") }, key =>
                    {
                        editorRooftop = key == "roof";
                        adjustDeck = key == "level";
                        SelectEditorTool(command);
                        mapEditor.Status(adjustDeck ? "Click the bridge deck to edit its level." : "Pick a bank, then the opposite bank.");
                    });
                    return;
                case MapEditorCommand.Buildings:
                    mapEditor.Choose("Building profile", Enum.GetNames(typeof(BuildingKind)).Select(kind => (kind, kind)), key =>
                        ReadMapNumber("Building height in levels", buildingHeight, 1, 12, height =>
                        {
                            wall = false; buildingKind = Enum.Parse<BuildingKind>(key); buildingHeight = height;
                            SelectEditorTool(command);
                            mapEditor.Status("Click dry terrain to place the building.");
                        }));
                    return;
                case MapEditorCommand.Fortify:
                    mapEditor.Choose("Fortifications", new[] { ("field", "Infantry fieldworks"), ("wall", "Fortified wall segment") }, key =>
                    {
                        fieldworks = key == "field";
                        wall = !fieldworks;
                        buildingHeight = 1;
                        buildingKind = BuildingKind.Hardened;
                        SelectEditorTool(command);
                    });
                    return;
                case MapEditorCommand.Assets:
                    proceduralCatalog ??= Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
                    var models = proceduralCatalog?.assets?.Where(entry => entry.prefab != null &&
                        entry.role is "ground" or "trench").Select(entry => (entry.id, entry.name)).ToArray();
                    if (models == null || models.Length == 0) { mapEditor.Status("Install the private terrain catalog to place prefab assets."); return; }
                    mapEditor.Choose("Installed terrain asset", models.OrderBy(entry => entry.name), key =>
                    {
                        editorAsset = proceduralCatalog.Find(key);
                        SelectEditorTool(command);
                        mapEditor.Status(editorAsset.name + "  ·  R rotates");
                    });
                    return;
                case MapEditorCommand.Stack:
                    SelectEditorTool(command);
                    mapEditor.Status("Click a modular building to see compatible upper storeys.");
                    return;
                case MapEditorCommand.Rotate:
                    assetFacing = (assetFacing + 1) % 6;
                    SyncMapEditor();
                    return;
                case MapEditorCommand.Overlay:
                    editorLevels = !editorLevels;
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
        }

        private void OpenDocument(MapDocument document, bool clean)
        {
            editorHistory = new MapEditHistory(document, clean);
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

        private void ReadMapNumber(string label, int current, int min, int max, Action<int> changed) =>
            mapEditor.Ask(label, current.ToString(), text =>
            {
                if (!int.TryParse(text, out int value) || value < min || value > max)
                    throw new FormatException($"Enter a whole number from {min} to {max}.");
                changed(value);
            });

        private void ReturnFromMapArmyBuilder()
        {
            mapEditorSuspended = false;
            hud.SetMapEditor(mapEditor, true);
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Action openMapEditor;
        private MapEditorView mapEditorView;
        internal void ConfigureMapEditor(Action open) => openMapEditor = open;

        internal MapEditorView CreateMapEditor(System.Collections.Generic.IEnumerable<(string, string, Color)> terrains,
            Action<MapEditorCommand> command, Action<string> terrain, Action<int> radius)
        {
            mapEditorView = new MapEditorView(canvasRect, terrains, command, terrain, radius, ShowHint);
            mapEditorView.Layout(width, height, touch);
            return mapEditorView;
        }

        internal void SetMapEditor(MapEditorView editor, bool active)
        {
            SetDrawer(Drawer.None);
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
