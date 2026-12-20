using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private Hex? lastEditorHex;
        private int editorPointer = -1;

        private void TickMapEditor()
        {
            if (!AcceptsPlayerInput)
            {
                if (editorHistory.Editing) FinishEditorStroke();
                HideEditorPreview();
                return;
            }

            var keyboard = Keyboard.current;
            var focused = EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>();
            bool typing = focused != null && focused.isFocused;
            if (keyboard?.escapeKey.wasPressedThisFrame == true && !typing)
            { CancelEditorOperation(); return; }

            var pointer = Pointer.current;
            Vector2 position = pointer?.position.ReadValue() ?? Vector2.zero;
            bool over = mapEditor.Contains(position);
            var mouse = Mouse.current;
            Vector2 rotation = Vector2.zero;
            float scroll = 0;
            Vector2 pan = keyboard == null || typing || keyboard.ctrlKey.isPressed || mapEditor.Modal ? Vector2.zero :
                new Vector2(Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed, keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed),
                    Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed, keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed));
            if (mouse != null)
            {
                var cursor = mouse.position.ReadValue();
                bool mouseOver = mapEditor.Contains(cursor);
                var delta = mouse.delta.ReadValue() * (settings?.pointer ?? 1);
                bool captured = rightCaptured;
                ReadRightGesture(cursor, delta, mouse.rightButton.wasPressedThisFrame, mouse.rightButton.isPressed,
                    mouse.rightButton.wasReleasedThisFrame, mouseOver, false, Time.unscaledTime, out rotation);
                if (captured && mouse.rightButton.wasReleasedThisFrame && !rightDragged &&
                    Time.unscaledTime - rightPressedAt <= RightClickSeconds)
                { CancelEditorOperation(); return; }
                if (mouse.middleButton.wasPressedThisFrame) middleStartedOverUi = mouseOver;
                if (!mouseOver)
                {
                    scroll = ReadCameraWheel(cursor, mouse.scroll.y.ReadValue(), false);
                    if (mouse.middleButton.isPressed && !middleStartedOverUi)
                        pan -= delta * (2 * zoom / Mathf.Max(1, Screen.height)) / Mathf.Max(.001f, zoom * Time.unscaledDeltaTime);
                }
            }

            if (mapEditor.Modal)
            {
                HideEditorPreview();
                mapEditor.Levels(editorHistory.Document, viewCamera, transform, ElevationStep, enabled: false);
                return;
            }
            if (!typing && keyboard != null && !keyboard.altKey.isPressed)
                HandleEditorKeys(keyboard);
            MoveCamera(pan, rotation.x * .25f, -rotation.y * .2f, scroll);
            var hovered = !over && pointer != null && !rightCaptured ? PickEditorHex(position) : null;
            if (hovered.HasValue)
            {
                var hex = hovered.Value;
                var tile = editorHistory.Document.cells[editorHistory.Document.Index(hex)].Tile;
                string value = tile.TerrainId == "water" ? $"{tile.WaterDepth}″ depth" : $"Level {tile.Elevation}";
                if (scenarioMode) PreviewScenarioHex(hex);
                else UpdateEditorPreview(hex);
                mapEditor.Hover($"{hex.ToOffset()}  {terrains[tile.TerrainId].label}  ·  {value}" +
                    (editorPreviewLegal ? "" : "  ·  Blocked"));
            }
            else { mapEditor.Hover(""); HideEditorPreview(); }
            if (pointer?.press.wasPressedThisFrame == true && hovered.HasValue)
            {
                if (scenarioMode) PressScenarioHex(hovered.Value);
                else PressEditorHex(hovered.Value, pointer.deviceId);
            }
            if (editorHistory.Editing)
            {
                if (pointer == null || pointer.deviceId != editorPointer || !pointer.press.isPressed) FinishEditorStroke();
                else if (hovered.HasValue && !Nullable.Equals(lastEditorHex, hovered)) PaintEditorLine(hovered.Value);
                else if (!hovered.HasValue) lastEditorHex = null;
            }
            mapEditor.Levels(editorHistory.Document, viewCamera, transform, ElevationStep, editorLevels);
        }

        private void HandleEditorKeys(Keyboard keyboard)
        {
            if (keyboard.ctrlKey.isPressed)
            {
                if (EditorHistoryInput.TryRead(out bool redo))
                    ChooseMapEditorCommand(redo ? MapEditorCommand.Redo : MapEditorCommand.Undo);
                if (keyboard.sKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Save);
                return;
            }
            if (keyboard.bKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Draw);
            else if (keyboard.eKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Erase);
            else if (keyboard.fKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Fill);
            else if (keyboard.iKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Sample);
            else if (keyboard.hKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Elevation);
            else if (keyboard.rKey.wasPressedThisFrame)
            {
                if (!scenarioMode && editorTool == MapEditorCommand.Draw) { assetFacing = (assetFacing + 1) % 6; SyncMapEditor(); }
                else ChooseMapEditorCommand(MapEditorCommand.Rotate);
            }
            else if (keyboard.vKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Select);
            else if (keyboard.homeKey.wasPressedThisFrame) FocusMap();
        }

        private void CancelEditorOperation()
        {
            if (mapEditor.Modal) { mapEditor.Dismiss(); return; }
            if (mapEditor.MenuOpen) { mapEditor.CloseMenu(); return; }
            if (scenarioMode) { scenarioMoving = null; SyncScenarioEditor(); return; }
            bridgeStart = null;
            movingFeature = -1;
            if (editorHistory.Editing)
            {
                editorHistory.Cancel();
                lastEditorHex = null;
                editorPointer = -1;
                RebuildMapEditor();
            }
            mapEditor.Status(null);
            SyncMapEditor();
        }

        private Hex? PickEditorHex(Vector2 screen)
        {
            if (!Physics.Raycast(viewCamera.ScreenPointToRay(screen), out var hit, viewCamera.farClipPlane, 1 << TerrainLayer)) return null;
            if (!hit.transform.IsChildOf(terrainRoot.transform)) return null;
            var center = transform.InverseTransformPoint(hit.point);
            var hex = Hex.FromPlane(center.x, center.z);
            return map.Contains(hex) ? hex : null;
        }

        internal void PressEditorHex(Hex hex, int pointer)
        {
            if (!editingPreview || mapEditor.Tab == EditorAssetTab.System || !editorHistory.Document.Contains(hex)) return;
            var document = editorHistory.Document;
            if (editorTool == MapEditorCommand.Sample)
            {
                int picked = FeatureIndex(document, hex);
                string id = picked < 0 ? null : document.features[picked].asset;
                var cell = document.cells[document.Index(hex)];
                var sample = cell.Tile;
                editorHeight = sample.SurfaceElevation;
                if (sample.TerrainId == "water") editorDepth = sample.WaterDepth;
                string ground = cell.roundedWoods ? MapEditorAssets.RoundedId(sample.TerrainId) : sample.TerrainId;
                mapEditor.SelectAsset(editorCatalog.Find(id ?? ground) != null ? id ?? ground : sample.TerrainId);
                mapEditor.Status("Sampled " + (id == null ? terrains[sample.TerrainId].label : document.features[picked].label));
                return;
            }
            if (editorTool == MapEditorCommand.Fill)
            {
                editorHistory.Fill(hex, editorTerrain, editorDepth, editorRoundedWoods);
                FinishEditorStroke();
                return;
            }
            if (editorTool == MapEditorCommand.Select && movingFeature < 0)
            {
                movingFeature = FeatureIndex(document, hex);
                if (movingFeature >= 0 && document.features[movingFeature].bridge) movingFeature = -1;
                mapEditor.Status(movingFeature >= 0 ? "Click a new anchor for this object." : "Pick a building or scenery object.");
                SyncMapEditor();
                return;
            }
            if (editorTool == MapEditorCommand.Draw && editorAsset?.Kind == EditorAssetKind.Bridge && bridgeMode != 2 && !bridgeStart.HasValue)
            {
                bridgeStart = hex;
                mapEditor.Status("Pick the opposite bank.");
                ResetEditorPreview();
                return;
            }
            if (TryEditorBrush(out _, out _, out _))
            {
                editorPointer = pointer;
                editorHistory.Begin();
                lastEditorHex = null;
                PaintEditorLine(hex);
                return;
            }

            bool applied = PlaceEditorOperation(editorHistory, hex, out _, out string error);
            if (applied)
            {
                bridgeStart = null;
                movingFeature = -1;
                RebuildMapEditor();
            }
            mapEditor.Status(applied ? null : error);
        }

        private bool TryEditorBrush(out MapBrush brush, out string terrain, out int value)
        {
            brush = default;
            terrain = editorTerrain;
            value = 0;
            switch (editorTool)
            {
                case MapEditorCommand.Elevation:
                    brush = editDepth ? MapBrush.WaterDepth : MapBrush.Elevation;
                    value = editDepth ? editorDepth : editorHeight;
                    return true;
                case MapEditorCommand.Erase:
                    brush = MapBrush.Erase;
                    return true;
                case MapEditorCommand.Draw:
                    switch (editorAsset?.Kind)
                    {
                        case EditorAssetKind.Ground: brush = MapBrush.Terrain; terrain = editorAsset.SourceId; value = editorDepth; return true;
                        case EditorAssetKind.Road: brush = MapBrush.Road; value = StreetTiles.Rotate(editorAsset.RoadMask, assetFacing); return true;
                        case EditorAssetKind.Fieldwork: brush = MapBrush.Fieldwork; return true;
                    }
                    break;
            }
            return false;
        }

        private void PaintEditorLine(Hex hex)
        {
            if (!TryEditorBrush(out var brush, out string terrain, out int value)) return;
            var origin = lastEditorHex ?? hex;
            editorHistory.Line(origin, hex, brushRadius, brush, terrain, value, eraseLayer, editorRoundedWoods);
            if (brush is MapBrush.Terrain or MapBrush.Road or MapBrush.Erase)
                foreach (var center in editorHistory.BrushCells(hex, brushRadius))
                    if (evolvingTerrain.TryGetValue(center, out var renderer))
                    {
                        var cell = editorHistory.Document.cells[editorHistory.Document.Index(center)];
                        SetTerrainMaterials(renderer, center, cell.Tile);
                        RefreshVegetation(center, cell.Tile, cell.roundedWoods);
                    }
            lastEditorHex = hex;
            ResetEditorPreview();
        }

        internal void FinishEditorStroke()
        {
            editorPointer = -1;
            lastEditorHex = null;
            bool saved = editorHistory.Finish(out var error);
            if (saved || error != null) RebuildMapEditor();
            if (error != null) mapEditor.Status(error);
        }

        private static int FeatureIndex(MapDocument document, Hex point)
        {
            int index = document.Index(point);
            return Array.FindLastIndex(document.features, feature => feature.cells.Contains(index));
        }

        private bool PlaceEditorOperation(MapEditHistory history, Hex hex, out MapFeature planned, out string error)
        {
            planned = null;
            error = null;
            var document = history.Document;
            var featureAt = FeatureIndex(document, hex);
            if (editorTool == MapEditorCommand.Select || editorTool == MapEditorCommand.Rotate && featureAt >= 0)
            {
                int index = editorTool == MapEditorCommand.Rotate ? featureAt : movingFeature;
                if ((uint)index >= (uint)document.features.Length || document.features[index].bridge)
                { error = "Select a building or scenery object."; return false; }
                var original = document.features[index];
                int rotation = editorTool == MapEditorCommand.Rotate ? (original.rotation + 1) % 6 : original.rotation;
                var anchor = editorTool == MapEditorCommand.Rotate ? document.HexAt(original.cells[0]) : hex;
                if (!TransformEditorFeature(document, original, anchor, rotation, out planned))
                { error = "The rotated footprint extends past the map."; return false; }
                return history.TransformFeature(index, planned, out error);
            }
            if (editorTool != MapEditorCommand.Draw)
            { error = "Pick a placed object to rotate."; return false; }
            if (editorAsset?.Kind == EditorAssetKind.Bridge)
            {
                if (bridgeMode == 2) return history.SetBridgeDeck(hex, editorHeight, out error);
                if (!bridgeStart.HasValue) return false;
                return history.PlaceBridge(bridgeStart.Value, hex, bridgeMode == 1, out error);
            }
            if (editorAsset?.Kind is EditorAssetKind.Building or EditorAssetKind.Wall)
            {
                bool wall = editorAsset.Kind == EditorAssetKind.Wall;
                var kind = editorAsset.Profile;
                planned = new MapFeature { label = editorAsset.Name, kind = (int)kind, height = wall ? 1 : buildingHeight,
                    cf = BuildingProfile.For(kind).DefaultCf, wall = wall, cells = new[] { document.Index(hex) } };
                return history.Place(planned, out error);
            }
            var entry = editorAsset?.Prefab;
            if (entry == null || proceduralCatalog == null) return false;
            if (editorAsset.Upper)
            {
                if (featureAt < 0) { error = "Choose a compatible modular base."; return false; }
                var lower = document.features[featureAt];
                if (!RazgrizTerrainCatalog.CanStack(proceduralCatalog.Find(lower.asset), entry))
                { error = "This storey or accessory does not fit the selected base."; return false; }
                planned = lower.Copy();
                planned.upper = entry.id;
                return history.Stack(hex, entry.id, entry.role == "roof_accessory" ? 0 : Math.Max(1, entry.nominalLevel), out error);
            }
            if (!proceduralCatalog.TryPlace(entry, hex, assetFacing, out _, out var cells) || cells.Any(cell => !document.Contains(cell)))
            { error = "The rotated footprint extends past the map."; return false; }
            bool wallAsset = entry.category?.Contains("Walls") == true;
            bool scenery = entry.role == "trench" || entry.damaged || entry.category == "Nature" || entry.RequiresCutout || entry.nominalLevel == 0;
            var profile = wallAsset ? BuildingKind.Hardened : entry.nominalLevel >= 3 ? BuildingKind.Heavy : BuildingKind.Medium;
            planned = new MapFeature { label = entry.name, asset = entry.id, rotation = assetFacing,
                cells = cells.Select(document.Index).ToArray(), height = scenery ? 0 : Math.Max(1, entry.nominalLevel),
                kind = (int)profile, cf = BuildingProfile.For(profile).DefaultCf, wall = wallAsset };
            return history.Place(planned, out error, fieldwork: entry.role == "trench");
        }

        private bool TransformEditorFeature(MapDocument document, MapFeature source, Hex anchor, int rotation, out MapFeature result)
        {
            result = source.Copy();
            var entry = proceduralCatalog?.Find(source.asset);
            Hex[] cells;
            if (entry != null)
            {
                if (!proceduralCatalog.TryPlace(entry, anchor, rotation, out _, out cells)) return false;
            }
            else
            {
                var previous = document.HexAt(source.cells[0]);
                cells = new Hex[source.cells.Length];
                for (int i = 0; i < cells.Length; i++)
                {
                    var at = document.HexAt(source.cells[i]);
                    int q = at.Q - previous.Q, r = at.R - previous.R;
                    for (int turn = 0; turn < (rotation - source.rotation + 6) % 6; turn++)
                        (q, r) = (q + r, -q);
                    cells[i] = new Hex(anchor.Q + q, anchor.R + r);
                }
            }
            if (cells.Any(point => !document.Contains(point))) return false;
            result.cells = cells.Select(document.Index).ToArray();
            result.rotation = rotation;
            return true;
        }
    }
}
