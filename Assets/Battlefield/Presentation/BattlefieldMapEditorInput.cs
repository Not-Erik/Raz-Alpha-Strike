using System;
using System.Linq;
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
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                if (mapEditor.Modal) mapEditor.Dismiss();
                else if (editorHistory.Editing) { editorHistory.Cancel(); lastEditorHex = null; editorPointer = -1; RebuildMapEditor(); }
                else bridgeStart = null;
                return;
            }
            if (mapEditor.Modal)
            {
                mapEditor.Levels(editorHistory.Document, viewCamera, transform, ElevationStep, enabled: false);
                return;
            }
            if (keyboard != null && EventSystem.current?.currentSelectedGameObject == null)
            {
                if (keyboard.ctrlKey.isPressed)
                {
                    if (keyboard.zKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Undo);
                    if (keyboard.yKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Redo);
                    if (keyboard.sKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Save);
                }
                else
                {
                    if (keyboard.rKey.wasPressedThisFrame) ChooseMapEditorCommand(MapEditorCommand.Rotate);
                    if (keyboard.fKey.wasPressedThisFrame) FocusMap();
                }
            }
            var pointer = Pointer.current;
            Vector2 position = pointer?.position.ReadValue() ?? Vector2.zero;
            bool over = mapEditor.Contains(position);
            var mouse = Mouse.current;
            Vector2 pan = keyboard == null || keyboard.ctrlKey.isPressed ? Vector2.zero :
                new Vector2(Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed, keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed),
                Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed, keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed));
            Vector2 rotation = Vector2.zero;
            float scroll = 0;
            if (mouse != null)
            {
                var cursor = mouse.position.ReadValue();
                bool mouseOver = mapEditor.Contains(cursor);
                var delta = mouse.delta.ReadValue();
                ReadRightGesture(cursor, delta, mouse.rightButton.wasPressedThisFrame, mouse.rightButton.isPressed,
                    mouse.rightButton.wasReleasedThisFrame, mouseOver, false, Time.unscaledTime, out rotation);
                if (mouse.middleButton.wasPressedThisFrame) middleStartedOverUi = mouseOver;
                if (!mouseOver)
                {
                    scroll = ReadCameraWheel(cursor, mouse.scroll.y.ReadValue(), false);
                    if (mouse.middleButton.isPressed && !middleStartedOverUi)
                        pan -= delta * (2 * zoom / Mathf.Max(1, Screen.height)) / Mathf.Max(.001f, zoom * Time.unscaledDeltaTime);
                }
                if (mouse.rightButton.wasReleasedThisFrame && !rightDragged) bridgeStart = null;
            }
            MoveCamera(pan, rotation.x * .25f, -rotation.y * .2f, scroll);
            var hovered = !over && pointer != null ? PickEditorHex(position) : null;
            if (hovered.HasValue)
            {
                var hex = hovered.Value;
                var tile = editorHistory.Document.cells[editorHistory.Document.Index(hex)].Tile;
                string value = tile.TerrainId == "water" ? $"{tile.WaterDepth}″ depth" : $"Level {tile.Elevation}";
                mapEditor.Hover($"{hex.ToOffset()}  {terrains[tile.TerrainId].label}  ·  {value}");
            }
            else mapEditor.Hover("");
            if (!rightCaptured && pointer?.press.wasPressedThisFrame == true && hovered.HasValue)
                PressEditorHex(hovered.Value, pointer.deviceId);
            if (editorHistory.Editing)
            {
                if (pointer == null || pointer.deviceId != editorPointer || !pointer.press.isPressed) FinishEditorStroke();
                else if (hovered.HasValue && !Nullable.Equals(lastEditorHex, hovered)) PaintEditorLine(hovered.Value);
                else if (!hovered.HasValue) lastEditorHex = null;
            }
            mapEditor.Levels(editorHistory.Document, viewCamera, transform, ElevationStep, editorLevels);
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
            if (!editingPreview || !editorHistory.Document.Contains(hex)) return;
            if (editorTool == MapEditorCommand.Sample)
            {
                var sample = editorHistory.Document.cells[editorHistory.Document.Index(hex)].Tile;
                editorTerrain = sample.TerrainId;
                editorHeight = sample.SurfaceElevation;
                if (sample.TerrainId == "water") editorDepth = sample.WaterDepth;
                SelectEditorTool(MapEditorCommand.Terrain);
                mapEditor.Status($"Sampled {terrains[editorTerrain].label}.");
                return;
            }
            if (editorTool == MapEditorCommand.Fill)
            {
                editorHistory.Fill(hex, editorTerrain, editorDepth);
                FinishEditorStroke();
                return;
            }
            if (editorTool == MapEditorCommand.Bridge)
            {
                if (adjustDeck)
                {
                    int initial = map.LiveBridgeAt(hex)?.DeckLevel ?? 0;
                    ReadMapNumber("Bridge deck elevation", initial, -128, 128, level =>
                        FinishPlacement(editorHistory.SetBridgeDeck(hex, level, out var failure), failure));
                    return;
                }
                if (!bridgeStart.HasValue) { bridgeStart = hex; mapEditor.Status("Pick the opposite bank."); return; }
                var first = bridgeStart.Value;
                bridgeStart = null;
                FinishPlacement(editorHistory.PlaceBridge(first, hex, editorRooftop, out var error), error);
                return;
            }
            if (editorTool == MapEditorCommand.Stack) { PickUpper(hex); return; }
            if (editorTool == MapEditorCommand.Assets) { PlaceEditorAsset(hex); return; }
            if (editorTool == MapEditorCommand.Buildings || editorTool == MapEditorCommand.Fortify && !fieldworks)
            {
                var feature = new MapFeature { label = wall ? "Fortified wall" : $"{buildingKind} building", kind = (int)buildingKind,
                    height = buildingHeight, cf = BuildingProfile.For(buildingKind).DefaultCf, wall = wall,
                    cells = new[] { editorHistory.Document.Index(hex) } };
                FinishPlacement(editorHistory.Place(feature, out var error), error);
                return;
            }
            editorPointer = pointer;
            editorHistory.Begin();
            lastEditorHex = null;
            PaintEditorLine(hex);
        }

        private void PaintEditorLine(Hex hex)
        {
            var brush = editorTool switch
            {
                MapEditorCommand.Raise => MapBrush.Elevation,
                MapEditorCommand.Depth => MapBrush.WaterDepth,
                MapEditorCommand.Roads => MapBrush.Road,
                MapEditorCommand.Fortify => MapBrush.Fieldwork,
                MapEditorCommand.Erase => MapBrush.Erase,
                _ => MapBrush.Terrain
            };
            var origin = lastEditorHex ?? hex;
            editorHistory.Line(origin, hex, brushRadius, brush, editorTerrain, brush == MapBrush.Elevation ? editorHeight : editorDepth);
            if (brush is MapBrush.Terrain or MapBrush.Road or MapBrush.Erase)
                foreach (var center in editorHistory.BrushCells(hex, brushRadius))
                    if (evolvingTerrain.TryGetValue(center, out var renderer))
                        SetTerrainMaterials(renderer, center, editorHistory.Document.cells[editorHistory.Document.Index(center)].Tile);
            lastEditorHex = hex;
        }

        internal void FinishEditorStroke()
        {
            editorPointer = -1;
            lastEditorHex = null;
            bool saved = editorHistory.Finish(out var error);
            if (saved || error != null) RebuildMapEditor();
            if (error != null) mapEditor.Status(error);
        }

        private void FinishPlacement(bool placed, string error)
        {
            if (placed) RebuildMapEditor();
            mapEditor.Status(placed ? null : error);
        }

        private void PlaceEditorAsset(Hex anchor)
        {
            if (!proceduralCatalog.TryPlace(editorAsset, anchor, assetFacing, out _, out var cells) ||
                cells.Any(cell => !editorHistory.Document.Contains(cell)))
            { mapEditor.Status("The rotated footprint does not fit the map."); return; }
            bool wallAsset = editorAsset.category?.Contains("Walls") == true;
            bool scenery = editorAsset.role == "trench" || editorAsset.damaged || editorAsset.category == "Nature" ||
                editorAsset.RequiresCutout || editorAsset.nominalLevel == 0;
            var kind = wallAsset ? BuildingKind.Hardened : editorAsset.nominalLevel >= 3 ? BuildingKind.Heavy : BuildingKind.Medium;
            var feature = new MapFeature { label = editorAsset.name, asset = editorAsset.id, rotation = assetFacing,
                cells = cells.Select(editorHistory.Document.Index).ToArray(), height = scenery ? 0 : Math.Max(1, editorAsset.nominalLevel),
                kind = (int)kind, cf = BuildingProfile.For(kind).DefaultCf, wall = wallAsset };
            FinishPlacement(editorHistory.Place(feature, out var error, fieldwork: editorAsset.role == "trench"), error);
        }

        private void PickUpper(Hex hex)
        {
            var doc = editorHistory.Document;
            var lower = doc.features.FirstOrDefault(feature => feature.cells.Contains(doc.Index(hex)) &&
                !string.IsNullOrEmpty(feature.asset) && string.IsNullOrEmpty(feature.upper));
            if (lower == null || proceduralCatalog == null)
            { mapEditor.Status("Choose an unstacked modular base."); return; }
            var entry = proceduralCatalog.Find(lower.asset);
            var choices = proceduralCatalog.assets.Where(upper => upper.role == "upper" && upper.prefab &&
                RazgrizTerrainCatalog.CanStack(entry, upper)).ToArray();
            if (choices.Length == 0) { mapEditor.Status("This base has no compatible upper storey."); return; }
            mapEditor.Choose("Compatible storeys", choices.Select(upper => (upper.id, upper.name)), key =>
            {
                var upper = proceduralCatalog.Find(key);
                FinishPlacement(editorHistory.Stack(hex, key, Math.Max(1, upper.nominalLevel), out var error), error);
            });
        }
    }
}
