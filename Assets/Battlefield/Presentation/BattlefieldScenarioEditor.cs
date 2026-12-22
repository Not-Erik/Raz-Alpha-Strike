using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private ScenarioFile scenarioFile;
        private ScenarioLibrary scenarioLibrary;

        private ScenarioLibrary SavedScenarioLibrary()
        {
            mapLibrary ??= new MapLibrary(Path.Combine(Application.persistentDataPath, "Maps"), terrains.Keys);
            return scenarioLibrary ??= new ScenarioLibrary(Path.Combine(Application.persistentDataPath, "Scenarios"), mapLibrary);
        }

        private void ConfigureScenarioBrowser() => hud.ConfigureSavedScenarios(
            () => SavedScenarioLibrary().List(), name =>
            {
                var file = SavedScenarioLibrary().Load(name);
                var setup = PrepareScenario(file, hud.ScenarioCatalog, mapLibrary, out var warnings);
                return (setup, warnings);
            });
        private MapEditorView terrainEditorView, scenarioEditorView;
        private MapEditorAssets scenarioAssets;
        private readonly List<(ScenarioFile File, MapEditHistory Map)> scenarioUndo = new(), scenarioRedo = new();
        private bool scenarioMode, scenarioPlaytest;
        private string savedScenario, savedScenarioMapName, scenarioMoving;
        private MapDocument savedScenarioMap;
        private int scenarioRadius;
        private MapEditorPreviewRender scenarioAllied, scenarioEnemy, scenarioSites;
        private bool ScenarioDirty => scenarioFile != null &&
            (savedScenario != scenarioFile.Encode() || ScenarioMapChanged || editorHistory?.Editing == true);
        private bool ScenarioMapChanged => editorHistory != null &&
            (!ReferenceEquals(savedScenarioMap, editorHistory.Document) || savedScenarioMapName != editorHistory.Document.name);

        private void MarkScenarioSaved()
        {
            savedScenario = scenarioFile.Encode();
            savedScenarioMap = editorHistory.Document;
            savedScenarioMapName = savedScenarioMap.name;
        }

        internal void OpenScenarioEditor()
        {
            if (animation.Busy) return;
            if (editorHistory == null) OpenTerrainEditor();
            if (editorHistory == null) return;
            SavedScenarioLibrary();
            if (scenarioFile == null)
            {
                originalScenarioMap = editorHistory.Document.Copy();
                scenarioFile = new ScenarioFile();
                scenarioFile.SetMap(editorHistory.Document, editorHistory.Dirty && editorMapSource != "Generated" ? "Custom" : editorMapSource);
                MarkScenarioSaved();
            }
            if (scenarioEditorView == null)
            {
                scenarioAssets = new MapEditorAssets();
                scenarioEditorView = hud.CreateMapEditor(scenarioAssets, ChooseMapEditorCommand,
                    _ => { scenarioMoving = null; ResetEditorPreview(); }, name => ScenarioError(() =>
                    {
                        name = ArmyFile.CheckedSaveName(name);
                        if (name != scenarioFile.Name) EditScenario(() => scenarioFile.Name = name, refresh: false);
                    }), SyncScenarioEditor, scenario: true);
            }
            SwitchScenarioEditor(true);
        }

        private void SwitchScenarioEditor(bool scenario)
        {
            HideEditorPreview();
            HideScenarioMarkers();
            mapEditor?.Visible(false);
            scenarioMode = scenario;
            scenarioMoving = null;
            mapEditorSuspended = false;
            mapEditor = scenario ? scenarioEditorView : terrainEditorView;
            editorTool = MapEditorCommand.Draw;
            if (scenario) RefreshScenarioAssets();
            if (scenarioPlaytest && scenario) scenarioPlaytest = false;
            hud.SetMapEditor(mapEditor, true);
            RebuildMapEditor();
        }

        private void EditScenario(Action edit, bool refresh = true)
        {
            var prior = scenarioFile.Copy();
            edit();
            if (prior.Encode() == scenarioFile.Encode()) return;
            RememberScenarioEdit(prior, editorHistory);
            mapEditor.Validation(null);
            if (refresh) RefreshScenarioAssets();
            SyncScenarioEditor();
            DrawScenarioMarkers();
        }

        private void RememberScenarioEdit(ScenarioFile previousFile, MapEditHistory previousMap)
        {
            scenarioUndo.Add((previousFile, previousMap));
            if (scenarioUndo.Count > 32) scenarioUndo.RemoveAt(0);
            scenarioRedo.Clear();
        }

        private void RestoreScenarioStep(bool undo)
        {
            var source = undo ? scenarioUndo : scenarioRedo;
            var destination = undo ? scenarioRedo : scenarioUndo;
            if (source.Count == 0) return;
            destination.Add((scenarioFile, editorHistory));
            var (file, mapHistory) = source[^1];
            source.RemoveAt(source.Count - 1);
            bool mapChanged = !ReferenceEquals(editorHistory, mapHistory);
            scenarioFile = file;
            editorHistory = mapHistory;
            editorMapSource = file.MapSource;
            scenarioMoving = null;
            RefreshScenarioAssets();
            if (mapChanged) { RebuildMapEditor(false); return; }
            SyncScenarioEditor();
            mapEditor.Validation(null);
            DrawScenarioMarkers();
        }

        private void RefreshScenarioAssets()
        {
            string wanted = mapEditor.Current?.Id;
            scenarioAssets.Replace(ScenarioPalette());
            mapEditor.ReloadAssets();
            if (wanted != null) mapEditor.SelectAsset(wanted);
        }

        private IEnumerable<MapEditorAsset> ScenarioPalette()
        {
            for (int side = 0; side < 2; side++)
            {
                string team = ArmyBuilderView.SideName((Team)side);
                var force = scenarioFile.Forces[side];
                yield return Asset($"forces:{side}", force?.Name ?? $"Edit {team} force", team, "Details opens Army Builder",
                    EditorAssetTab.Terrain, TeamColor((Team)side));
                foreach (var unit in force?.Units ?? Array.Empty<ArmyFileUnit>())
                    yield return Asset("unit:" + unit.Id, unit.Label, team, unit.Pilot.Name, EditorAssetTab.Terrain, TeamColor((Team)side));
                foreach (ScenarioZoneKind kind in Enum.GetValues(typeof(ScenarioZoneKind)))
                    yield return Asset($"newzone:{side}:{kind}", $"{team} {kind}", "Zones", "Click hexes to extend this zone",
                        EditorAssetTab.Objects, TeamColor((Team)side));
            }
            for (int i = 0; i < scenarioFile.Zones.Count; i++)
            {
                var zone = scenarioFile.Zones[i];
                yield return Asset("zone:" + i, $"{ArmyBuilderView.SideName(zone.Side)} {zone.Kind} {i + 1}",
                    "Zones", $"{zone.Cells.Count} hexes", EditorAssetTab.Objects, TeamColor(zone.Side));
            }
            foreach (var item in SupplementalDatabase.SiteTypes)
                if (!SupplementalDatabase.Disabled(DatabaseOverrides.Kind.ObjectiveAssets, SupplementalDatabase.SiteId(item)))
                    yield return Asset("newsite:" + item, SupplementalDatabase.DisplayName(DatabaseOverrides.Kind.ObjectiveAssets,
                        SupplementalDatabase.SiteId(item), item), "Objective sites", "Click a legal hex", EditorAssetTab.Objects, HudWidgets.Amber);
            foreach (var record in DatabaseOverrides.Current?.EntriesFor(DatabaseOverrides.Kind.ObjectiveAssets) ??
                     Enumerable.Empty<DatabaseOverrides.Record>())
                if (!record.Disabled && record.Id.StartsWith("custom:", StringComparison.Ordinal))
                    yield return Asset("newsite:" + record.Id, (string)record.Properties["name"], "Objective sites", "Click a legal hex", EditorAssetTab.Objects, HudWidgets.Amber);
            foreach (var site in scenarioFile.Sites ?? Enumerable.Empty<ScenarioSiteFile>())
                yield return Asset("site:" + site.Id, site.Name, "Objective sites", At(site.Cell), EditorAssetTab.Objects, HudWidgets.Amber);
            foreach (var item in new[] { ("setup", "Mission and battle settings", "Battle"), ("rules", "Optional rules", "Battle"),
                ("auto", "Automatic placement", "Battle"), ("objective-list", "Edit objectives", "Objectives") })
                yield return Asset(item.Item1, item.Item2, item.Item3, "Use Details (F)", EditorAssetTab.System, HudWidgets.Title);
            foreach (var item in scenarioFile.Objectives ?? Enumerable.Empty<ScenarioObjectiveFile>())
                yield return Asset("objective:" + item.Id, item.Name, "Objectives", $"{item.Kind} · {item.Vp} VP",
                    EditorAssetTab.System, TeamColor(item.Side));

            static MapEditorAsset Asset(string id, string title, string family, string detail, EditorAssetTab tab, Color color) =>
                new(id, title, family, detail, tab, EditorAssetKind.System, color);
        }

        private static Color TeamColor(Team team) => team == Team.Allied ? new Color32(0x52, 0x89, 0xCB, 255) :
            new Color32(0xC9, 0x52, 0x52, 255);

        private string At(int? cell) => cell is int index && (uint)index < editorHistory.Document.cells.Length
            ? editorHistory.Document.HexAt(index).ToOffset().ToString() : "Automatic";

        private void SyncScenarioEditor()
        {
            ResetEditorPreview();
            if (!scenarioMode || scenarioFile == null) return;
            string selected = mapEditor.Current?.Id ?? "";
            var options = new List<EditorOption>();
            string text = "Place (B) · Details (F)";
            if (FindScenarioUnit(selected) is { } unit)
            {
                var start = scenarioFile.Units.Find(item => item.Id == unit.Id);
                text = $"{At(start?.Cell)} · {unit.Pilot.Name}\nDetails (F) · damage, heat and commander";
                options.Add(Number("Turn (-1 auto)", start?.Turn ?? -1, -1, 50, n => UnitStart(unit.Id).Turn = n < 0 ? null : n));
                options.Add(Number("Facing (-1 auto)", (int?)start?.Facing ?? -1, -1, 5,
                    n => UnitStart(unit.Id).Facing = n < 0 ? null : (HexDirection)n));
            }
            else if (FindScenarioZone(selected) is { } zone)
            {
                options.Add(Number("First turn", zone.First, zone.Kind == ScenarioZoneKind.Deployment ? 0 : 1,
                    zone.Kind == ScenarioZoneKind.Deployment ? 0 : zone.Last, n => zone.First = n));
                options.Add(Number("Last turn", zone.Last, zone.First, 50, n => zone.Last = n));
                options.Add(Number("Brush radius", scenarioRadius, 0, 4, n => scenarioRadius = n, persisted: false));
            }
            else if (selected.StartsWith("newzone:", StringComparison.Ordinal))
                options.Add(Number("Brush radius", scenarioRadius, 0, 4, n => scenarioRadius = n, persisted: false));
            else if (FindScenarioSite(selected) is { } site)
            {
                options.Add(Number("New building levels", site.Height, 0, 8, n => site.Height = n));
                options.Add(Number("Construction factor", site.Construction, 1, 100, n => site.Construction = n));
                options.Add(Number("Cargo components", site.Cargo, 0, 20, n => site.Cargo = n));
                text = $"{At(site.Cell)} · {(site.Hidden ? "Hidden until scanned" : "Public site")}\nDetails (F) · name and visibility";
            }
            mapEditor.Refresh(scenarioFile.Name, ScenarioDirty, scenarioUndo.Count > 0, scenarioRedo.Count > 0,
                editorTool, text, options.ToArray());

            EditorOption Number(string label, int value, int min, int max, Action<int> change, bool persisted = true) =>
                new(label, value.ToString(), input =>
                {
                    if (!int.TryParse(input, out int n) || n < min || n > max) return false;
                    ApplyNumber(change, n, persisted);
                    return true;
                }, delta => ApplyNumber(change, Math.Clamp(value + delta, min, max), persisted));

            void ApplyNoHistory(Action apply) { apply(); SyncScenarioEditor(); }
            void ApplyNumber(Action<int> change, int n, bool persisted)
            { if (persisted) EditScenario(() => change(n), refresh: false); else ApplyNoHistory(() => change(n)); }
        }

        private ArmyFileUnit FindScenarioUnit(string id) =>
            id != null && id.StartsWith("unit:", StringComparison.Ordinal) && Guid.TryParse(id.Substring(5), out var guid)
                ? scenarioFile.Forces.Where(force => force != null).SelectMany(force => force.Units).FirstOrDefault(unit => unit.Id == guid) : null;
        private ScenarioSiteFile FindScenarioSite(string id) => id != null && id.StartsWith("site:", StringComparison.Ordinal)
            ? scenarioFile.Sites?.Find(site => site.Id == id.Substring(5)) : null;
        private ScenarioZoneFile FindScenarioZone(string id) => id != null && id.StartsWith("zone:", StringComparison.Ordinal) &&
            int.TryParse(id.Substring(5), out int i) && (uint)i < scenarioFile.Zones.Count ? scenarioFile.Zones[i] : null;

        private ScenarioUnitFile UnitStart(Guid id)
        {
            var found = scenarioFile.Units.Find(unit => unit.Id == id);
            if (found != null) return found;
            found = new ScenarioUnitFile { Id = id };
            scenarioFile.Units.Add(found);
            return found;
        }

        private void ScenarioError(Action action)
        {
            try { action(); }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is InvalidOperationException or FormatException)
            { mapEditor.Status(error.Message); }
        }
    }
}
