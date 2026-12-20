using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private GameObject scenarioTokens;
        private Material scenarioMarkerMaterial;
        private readonly List<GameObject> scenarioTokenPool = new();
        private MaterialPropertyBlock scenarioTint;

        private void DrawScenarioMarkers()
        {
            if (!scenarioMode) return;
            var document = editorHistory.Document;
            var locations = new[] { new HashSet<Hex>(), new HashSet<Hex>() };
            var sites = new HashSet<Hex>();
            foreach (var zone in scenarioFile.Zones)
                foreach (var cell in zone.Cells.Where(Inside)) locations[(int)zone.Side].Add(document.HexAt(cell));
            if (scenarioFile.Sites != null)
                foreach (var site in scenarioFile.Sites.Where(site => Inside(site.Cell))) sites.Add(document.HexAt(site.Cell));
            Draw(ref scenarioAllied, locations[0], TeamColor(Team.Allied));
            Draw(ref scenarioEnemy, locations[1], TeamColor(Team.Enemy));
            Draw(ref scenarioSites, sites, HudWidgets.Amber);
            if (scenarioTokens == null || scenarioTokens.transform.parent != terrainRoot.transform)
            {
                scenarioTokens = new GameObject("Scenario unit markers");
                scenarioTokens.transform.SetParent(terrainRoot.transform, false);
                scenarioTokenPool.Clear();
            }
            scenarioTokens.SetActive(true);
            scenarioTint ??= new MaterialPropertyBlock();
            int used = 0;
            foreach (var start in scenarioFile.Units.Where(unit => unit.Cell is int cell && Inside(cell)))
            {
                Team team = scenarioFile.Forces[1]?.Units.Any(unit => unit.Id == start.Id) == true ? Team.Enemy : Team.Allied;
                var hex = document.HexAt(start.Cell.Value);
                if (used == scenarioTokenPool.Count)
                {
                    var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    marker.layer = 2;
                    marker.GetComponent<Collider>().enabled = false;
                    marker.transform.SetParent(scenarioTokens.transform, false);
                    scenarioMarkerMaterial ??= new Material(terrainShader);
                    marker.GetComponent<MeshRenderer>().sharedMaterial = scenarioMarkerMaterial;
                    scenarioTokenPool.Add(marker);
                }
                var token = scenarioTokenPool[used++];
                token.name = "Scenario unit marker " + start.Id;
                token.transform.SetLocalPositionAndRotation(MovementOverlay.Position(map, hex, ElevationStep) + Vector3.up * .47f,
                    Quaternion.Euler(0, (int)(start.Facing ?? HexDirection.North) * 60, 0));
                token.transform.localScale = new Vector3(.55f, .92f, .82f);
                scenarioTint.SetColor("_BaseColor", TeamColor(team));
                token.GetComponent<MeshRenderer>().SetPropertyBlock(scenarioTint);
                token.SetActive(true);
            }
            for (int i = used; i < scenarioTokenPool.Count; i++) scenarioTokenPool[i].SetActive(false);

            bool Inside(int index) => (uint)index < document.cells.Length;
            void Draw(ref MapEditorPreviewRender layer, HashSet<Hex> cells, Color color)
            {
                if (cells.Count == 0) { layer?.Hide(); return; }
                layer ??= gameObject.AddComponent<MapEditorPreviewRender>();
                layer.Draw(terrainRoot.transform, map, cells, default, true, null, default, Quaternion.identity, Vector3.one,
                    false, null, 0, terrainShader, color);
            }
        }

        private void HideScenarioMarkers()
        {
            scenarioAllied?.Hide(); scenarioEnemy?.Hide(); scenarioSites?.Hide();
            if (scenarioTokens != null) scenarioTokens.SetActive(false);
        }

        private void PreviewScenarioHex(Hex hex)
        {
            if (lastEditorPreview is { } last && last.Equals(hex)) return;
            lastEditorPreview = hex;
            var selection = scenarioMoving ?? mapEditor.Current?.Id ?? "";
            bool zone = selection.StartsWith("newzone:", StringComparison.Ordinal) || FindScenarioZone(selection) != null;
            bool unit = FindScenarioUnit(selection) != null;
            bool building = selection is "newsite:Building" or "newsite:Protected asset" or "newsite:Hidden target" ||
                FindScenarioSite(selection)?.Height > 0;
            previewCells.Clear();
            previewCells.Add(hex);
            if (zone || editorTool == MapEditorCommand.Erase) previewCells.UnionWith(editorHistory.BrushCells(hex, scenarioRadius));
            editorPreviewLegal = (editorTool == MapEditorCommand.Erase || editorTool == MapEditorCommand.Sample ||
                editorTool == MapEditorCommand.Select && scenarioMoving == null ||
                previewCells.All(cell => LegalScenarioCell(selection, cell)));
            var position = MovementOverlay.Position(map, hex, ElevationStep);
            var facing = unit ? scenarioFile.Units.Find(item => item.Id == FindScenarioUnit(selection).Id)?.Facing : null;
            editorPreview ??= gameObject.AddComponent<MapEditorPreviewRender>();
            editorPreview.Draw(terrainRoot.transform, map, previewCells, hex, editorPreviewLegal, null,
                position + Vector3.up * .48f, Quaternion.Euler(0, (int)(facing ?? HexDirection.North) * 60, 0),
                building ? new Vector3(1.15f, .95f, 1.15f) : new Vector3(.55f, .92f, .82f),
                (unit || building) && editorTool is MapEditorCommand.Draw or MapEditorCommand.Select, null, 0, terrainShader);
        }

        private bool LegalScenarioCell(string selected, Hex hex)
        {
            if (!map.Contains(hex)) return false;
            if (selected.Contains("Extraction", StringComparison.Ordinal) ||
                FindScenarioZone(selected)?.Kind == ScenarioZoneKind.Extraction)
            {
                var (column, row) = hex.ToOffset();
                if (column != 0 && column != map.Width - 1 && row != 0 && row != map.Height - 1) return false;
            }
            if (FindScenarioUnit(selected) is { } unit)
            {
                var record = scenarioFile.Units.Find(item => item.Id == unit.Id);
                int turn = record?.Turn ?? -1;
                if (scenarioFile.Units.Any(item => item.Id != unit.Id && item.Cell == editorHistory.Document.Index(hex) &&
                    (item.Turn ?? -1) == turn)) return false;
                if (map.BuildingAt(hex) != null || map[hex].TerrainId is "magma-liquid" or "quicksand" ||
                    scenarioFile.Sites?.Any(site => site.Cell == editorHistory.Document.Index(hex) && site.Height > 0) == true) return false;
                if (hud.ScenarioCatalog?.TryCreateDefinition(unit.VariantId, unit.Pilot.Skill, out var definition, out _) == true)
                    return MissionBoard.CanDeploy(map, hex, definition.Profile);
                return map[hex].TerrainId != "water";
            }
            if (selected.StartsWith("newsite:", StringComparison.Ordinal) || FindScenarioSite(selected) != null)
            {
                int index = editorHistory.Document.Index(hex);
                bool building = selected is "newsite:Building" or "newsite:Protected asset" or "newsite:Hidden target" ||
                    FindScenarioSite(selected)?.Height > 0;
                return map[hex].TerrainId is not ("water" or "magma-liquid" or "quicksand") &&
                    map.LiveBridgeAt(hex) == null && map.BuildingAt(hex)?.IsWall != true &&
                    (!building || scenarioFile.Units.All(item => item.Cell != index)) &&
                    scenarioFile.Sites?.Any(item => item.Cell == index && item != FindScenarioSite(selected)) != true;
            }
            return true;
        }

        internal void PressScenarioHex(Hex hex)
        {
            if (!scenarioMode || !editorHistory.Document.Contains(hex)) return;
            var document = editorHistory.Document;
            int cell = document.Index(hex);
            string id = scenarioMoving ?? mapEditor.Current?.Id ?? "";
            var occupant = scenarioFile.Units.FirstOrDefault(item => item.Cell == cell);
            var siteAt = scenarioFile.Sites?.Find(item => item.Cell == cell);
            if (editorTool == MapEditorCommand.Erase)
            {
                var brush = editorHistory.BrushCells(hex, scenarioRadius).Select(document.Index).ToHashSet();
                EditScenario(() =>
                {
                    if (FindScenarioZone(id) is { } zone) zone.Cells.RemoveAll(brush.Contains);
                    else
                    {
                        foreach (var row in scenarioFile.Units.Where(item => item.Cell is int i && brush.Contains(i))) row.Cell = null;
                        scenarioFile.Sites?.RemoveAll(site => brush.Contains(site.Cell));
                        foreach (var item in scenarioFile.Zones) item.Cells.RemoveAll(brush.Contains);
                    }
                    scenarioFile.Zones.RemoveAll(item => item.Cells.Count == 0);
                });
                return;
            }
            if (editorTool == MapEditorCommand.Rotate)
            {
                if (occupant != null) EditScenario(() => occupant.Facing = (HexDirection)(((int)(occupant.Facing ?? HexDirection.North) + 1) % 6));
                return;
            }
            if (editorTool == MapEditorCommand.Sample || editorTool == MapEditorCommand.Select && scenarioMoving == null)
            {
                var key = occupant != null ? "unit:" + occupant.Id : siteAt != null ? "site:" + siteAt.Id : null;
                if (key == null) return;
                mapEditor.SelectAsset(key);
                if (editorTool == MapEditorCommand.Select) scenarioMoving = key;
                return;
            }
            if (editorTool != MapEditorCommand.Draw && editorTool != MapEditorCommand.Select) return;
            if (!LegalScenarioCell(id, hex)) { mapEditor.Status("This hex conflicts with the selected placement."); return; }
            if (FindScenarioUnit(id) is { } unit) EditScenario(() => UnitStart(unit.Id).Cell = cell);
            else if (FindScenarioSite(id) is { } site) EditScenario(() => site.Cell = cell);
            else if (id.StartsWith("newsite:", StringComparison.Ordinal))
            {
                var kind = id.Substring(8);
                var marker = new ScenarioSiteFile { Cell = cell, Name = kind, Cargo = kind == "Cargo" ? 1 : 0,
                    Height = kind is "Building" or "Protected asset" or "Hidden target" ? 2 : 0, Hidden = kind == "Hidden target" };
                EditScenario(() => (scenarioFile.Sites ??= new List<ScenarioSiteFile>()).Add(marker));
                mapEditor.SelectAsset("site:" + marker.Id);
            }
            else if (FindScenarioZone(id) != null || id.StartsWith("newzone:", StringComparison.Ordinal))
            {
                var brush = editorHistory.BrushCells(hex, scenarioRadius).ToArray();
                if (brush.Any(point => !LegalScenarioCell(id, point))) { mapEditor.Status("Keep extraction markers on the map edge."); return; }
                var zone = FindScenarioZone(id);
                bool added = zone == null;
                if (added)
                {
                    var fields = id.Split(':');
                    var kind = Enum.Parse<ScenarioZoneKind>(fields[2]);
                    zone = new ScenarioZoneFile { Side = (Team)int.Parse(fields[1]), Kind = kind,
                        First = kind == ScenarioZoneKind.Deployment ? 0 : kind == ScenarioZoneKind.Reinforcement ? 2 : 1,
                        Last = kind == ScenarioZoneKind.Deployment ? 0 : 50 };
                }
                EditScenario(() =>
                {
                    if (added) scenarioFile.Zones.Add(zone);
                    foreach (var point in brush.Select(document.Index))
                        if (!zone.Cells.Contains(point)) zone.Cells.Add(point);
                });
                if (added) mapEditor.SelectAsset("zone:" + scenarioFile.Zones.IndexOf(zone));
            }
            scenarioMoving = null;
        }
    }
}
