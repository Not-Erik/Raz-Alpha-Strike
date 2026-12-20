using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private MapEditorPreviewRender editorPreview;
        private Hex? lastEditorPreview;
        private bool editorPreviewLegal;
        private readonly HashSet<Hex> previewCells = new();

        private void ResetEditorPreview()
        {
            lastEditorPreview = null;
            editorPreview?.Hide();
        }

        private void HideEditorPreview()
        {
            if (lastEditorPreview.HasValue) ResetEditorPreview();
        }

        private void UpdateEditorPreview(Hex hex)
        {
            if (lastEditorPreview.HasValue && lastEditorPreview.Value.Equals(hex)) return;
            lastEditorPreview = hex;
            previewCells.Clear();
            previewCells.Add(hex);
            var document = editorHistory.Document;
            var trial = new MapEditHistory(document, clean: false);
            bool valid = true;
            MapFeature planned = null;
            if (mapEditor.Tab != EditorAssetTab.System)
            {
                if (TryEditorBrush(out var brush, out string terrain, out int value))
                {
                    var covered = trial.BrushCells(hex, brushRadius).ToArray();
                    if (brush is MapBrush.Terrain or MapBrush.Road or MapBrush.Fieldwork) previewCells.UnionWith(covered);
                    trial.Line(hex, hex, brushRadius, brush, terrain, value, eraseLayer, editorRoundedWoods);
                    Changes(document, trial.Document);
                    trial.Finish(out var issue);
                    valid = issue == null;
                }
                else if (editorTool == MapEditorCommand.Fill)
                {
                    trial.Fill(hex, editorTerrain, editorDepth, editorRoundedWoods);
                    Changes(document, trial.Document);
                    trial.Finish(out var issue);
                    valid = issue == null;
                }
                else if (editorTool == MapEditorCommand.Draw && editorAsset.Kind == EditorAssetKind.Bridge && bridgeMode != 2 && !bridgeStart.HasValue)
                {
                    int index = document.Index(hex);
                    valid = document.cells[index].terrain != "water" && (bridgeMode == 1 || map.BuildingAt(hex) == null);
                }
                else if (editorTool is MapEditorCommand.Draw or MapEditorCommand.Rotate ||
                    editorTool == MapEditorCommand.Select && movingFeature >= 0)
                {
                    valid = PlaceEditorOperation(trial, hex, out planned, out var issue) ||
                        issue == null && editorTool == MapEditorCommand.Rotate && FeatureIndex(document, hex) < 0;
                    Changes(document, trial.Document);
                    if (planned != null) AddFootprint(document, planned);
                    if (bridgeStart.HasValue && editorAsset.Kind == EditorAssetKind.Bridge)
                        previewCells.Add(bridgeStart.Value);
                }
                else if (editorTool == MapEditorCommand.Select && FeatureIndex(document, hex) is int selectionIndex && selectionIndex >= 0)
                    AddFootprint(document, document.features[selectionIndex]);
            }

            editorPreviewLegal = valid;
            var prefab = GhostPose(hex, document, planned, out var position, out var rotation, out var scale, out bool proxy);
            var extension = planned == null || editorTool is not (MapEditorCommand.Select or MapEditorCommand.Rotate)
                ? null : proceduralCatalog?.Find(planned.upper);
            var lower = extension == null ? null : proceduralCatalog.Find(planned.asset);
            float lift = lower == null ? 0 : extension.role == "roof_accessory" ? lower.actualHeightUnits : lower.stackStepUnits;
            editorPreview ??= gameObject.AddComponent<MapEditorPreviewRender>();
            editorPreview.Draw(terrainRoot.transform, map, previewCells, hex, valid, prefab, position, rotation, scale, proxy,
                extension?.prefab, lift, terrainShader);

            void Changes(MapDocument before, MapDocument after)
            {
                for (int i = 0; i < before.cells.Length; i++)
                    if (!before.cells[i].Equals(after.cells[i])) previewCells.Add(before.HexAt(i));
                if (editorTool == MapEditorCommand.Select || editorTool == MapEditorCommand.Rotate) return;
                foreach (var item in after.features)
                    if (!before.features.Any(old => Same(old, item))) AddFootprint(after, item);
                foreach (var item in before.features)
                    if (!after.features.Any(updated => Same(updated, item))) AddFootprint(before, item);
            }

            static bool Same(MapFeature a, MapFeature b) =>
                a.bridge == b.bridge && a.deck == b.deck && a.height == b.height &&
                a.asset == b.asset && a.upper == b.upper && a.rotation == b.rotation && a.cells.SequenceEqual(b.cells);
        }

        private void AddFootprint(MapDocument doc, MapFeature feature)
        {
            foreach (int index in feature.cells) previewCells.Add(doc.HexAt(index));
            if (feature.bridge)
                foreach (int index in feature.approaches) previewCells.Add(doc.HexAt(index));
        }

        private GameObject GhostPose(Hex hex, MapDocument doc, MapFeature plan, out Vector3 position,
            out Quaternion rotation, out Vector3 scale, out bool proxy)
        {
            position = Vector3.zero; rotation = Quaternion.identity; scale = Vector3.one; proxy = false;
            if (mapEditor.Tab == EditorAssetTab.System || editorTool is not (MapEditorCommand.Draw or MapEditorCommand.Rotate or MapEditorCommand.Select))
                return null;
            bool draw = editorTool == MapEditorCommand.Draw;
            var entry = proceduralCatalog?.Find(plan?.asset) ?? (draw && editorAsset.Kind == EditorAssetKind.Prefab ? editorAsset.Prefab : null);
            var anchor = plan == null ? hex : doc.HexAt(plan.cells[0]);
            int facing = plan?.rotation ?? assetFacing;
            if (draw && editorAsset.Upper)
            {
                int index = FeatureIndex(doc, hex);
                var lower = index < 0 ? null : doc.features[index];
                var lowerEntry = proceduralCatalog?.Find(lower?.asset);
                var top = editorAsset.Prefab;
                if (lowerEntry != null && proceduralCatalog.TryPlace(lowerEntry, doc.HexAt(lower.cells[0]), lower.rotation, out position, out _))
                {
                    var lowerHex = doc.HexAt(lower.cells[0]);
                    float lift = top.role == "roof_accessory" ? lowerEntry.actualHeightUnits : lowerEntry.stackStepUnits;
                    position.y = doc.cells[doc.Index(lowerHex)].elevation * ElevationStep + lift * proceduralCatalog.VerticalScale;
                    rotation = RazgrizTerrainCatalog.Rotation(lower.rotation);
                    scale = new Vector3(proceduralCatalog.HorizontalScale, proceduralCatalog.VerticalScale, proceduralCatalog.HorizontalScale);
                    AddFootprint(doc, lower);
                    return top.prefab;
                }
                entry = top;
            }
            if (entry != null && proceduralCatalog.TryPlace(entry, anchor, facing, out position, out var cells))
            {
                previewCells.UnionWith(cells);
                position.y = doc.cells[doc.Index(anchor)].Tile.SurfaceElevation * ElevationStep;
                rotation = RazgrizTerrainCatalog.Rotation(facing);
                scale = new Vector3(proceduralCatalog.HorizontalScale, proceduralCatalog.VerticalScale, proceduralCatalog.HorizontalScale);
                return entry.prefab;
            }
            if (draw && editorAsset.Kind is EditorAssetKind.Building or EditorAssetKind.Wall || plan?.height > 0)
            {
                int height = plan?.height ?? buildingHeight;
                proxy = true;
                var (x, z) = anchor.ToPlane();
                position = new Vector3((float)x, (doc.cells[doc.Index(anchor)].Tile.SurfaceElevation + height * .5f) * ElevationStep, (float)z);
                scale = new Vector3(1.48f, height * ElevationStep, plan?.wall == true ? .5f : 1.48f);
            }
            return null;
        }
    }
}
