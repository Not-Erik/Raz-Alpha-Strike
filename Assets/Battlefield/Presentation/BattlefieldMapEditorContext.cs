using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private EditorOption[] EditorContext()
        {
            var options = new List<EditorOption>(4);
            if (mapEditor.Tab == EditorAssetTab.System)
            {
                switch (mapEditor.Current?.Id)
                {
                    case "levels": Toggle("Elevation / depth", editorLevels ? "On" : "Off", () => editorLevels = !editorLevels); break;
                    case "frame": Toggle("Frame battlefield", "Frame", () => { FocusMap(); UpdateCamera(); }); break;
                    case "brush": Number("Brush radius", brushRadius, 0, 5, value => brushRadius = value); break;
                    case "validation": Toggle("Connectivity", "Validate", ValidateEditorMap); break;
                    default:
                        Read("Board size", $"{editorHistory.Document.width} × 17");
                        Read("Features", editorHistory.Document.features.Length.ToString());
                        break;
                }
                return options.ToArray();
            }
            if (editorTool is MapEditorCommand.Erase or MapEditorCommand.Elevation ||
                editorTool == MapEditorCommand.Draw && editorAsset?.Kind is (EditorAssetKind.Ground or EditorAssetKind.Road or EditorAssetKind.Fieldwork))
                Number("Brush radius", brushRadius, 0, 5, value => brushRadius = value);
            switch (editorTool)
            {
                case MapEditorCommand.Erase:
                    Cycle("Affected layers", eraseLayer.ToString(), delta => eraseLayer =
                        (MapEraseLayer)(((int)eraseLayer + delta + 3) % 3));
                    break;
                case MapEditorCommand.Elevation:
                    Toggle("Edit layer", editDepth ? "Water depth" : "Elevation", () => editDepth = !editDepth);
                    if (editDepth) Depth(); else Height("Level / surface");
                    break;
                case MapEditorCommand.Draw:
                    switch (editorAsset?.Kind)
                    {
                        case EditorAssetKind.Ground:
                            if (editorAsset.SourceId == "water") Depth();
                            break;
                        case EditorAssetKind.Bridge:
                            Cycle("Approach / deck", bridgeMode switch { 1 => "Rooftops", 2 => "Edit deck", _ => "Dry banks" },
                                delta => { bridgeMode = (bridgeMode + delta + 3) % 3; bridgeStart = null; });
                            if (bridgeMode == 2) Height("Deck level");
                            break;
                        case EditorAssetKind.Road:
                            if (editorAsset.RoadMask != 0) Rotation();
                            break;
                        case EditorAssetKind.Building:
                            Number("Height", buildingHeight, 1, 12, value => buildingHeight = value);
                            break;
                        case EditorAssetKind.Prefab:
                            if (editorAsset.Upper)
                                Read("Placement", editorAsset.Prefab.role == "upper" ? "Stack on base" : "Attach to roof");
                            else Rotation();
                            break;
                    }
                    break;
                case MapEditorCommand.Fill:
                    if (editorTerrain == "water") Depth();
                    Read("Affected layer", "Terrain");
                    break;
                case MapEditorCommand.Rotate:
                    Rotation();
                    break;
                case MapEditorCommand.Select:
                    Read("Operation", movingFeature < 0 ? "Select object" : "Click destination");
                    break;
            }
            return options.ToArray();

            void Depth() => Number("Water depth", editorDepth, 0, 256, value => editorDepth = value);
            void Height(string title) => Number(title, editorHeight, -128, 128, value => editorHeight = value);
            void Rotation() => Cycle("Rotation", $"{assetFacing * 60}°", delta => assetFacing = (assetFacing + delta + 6) % 6);
            void Read(string label, string value) => options.Add(new EditorOption(label, value, null, null));

            void Toggle(string label, string value, Action toggle) => Cycle(label, value, _ => toggle());
            void Cycle(string label, string value, Action<int> adjust) => options.Add(new EditorOption(label, value, null,
                step => { adjust(step); SyncMapEditor(); }));
            void Number(string label, int value, int min, int max, Action<int> set)
            {
                options.Add(new EditorOption(label, value.ToString(), text =>
                {
                    if (!int.TryParse(text, out int number) || number < min || number > max) return false;
                    set(number); SyncMapEditor(); return true;
                }, step => { set(Math.Clamp(value + step, min, max)); SyncMapEditor(); }));
            }
        }

        private void ValidateEditorMap()
        {
            string issue;
            try
            {
                var board = editorHistory.Document.Create(null, null, out var sites);
                issue = ProceduralMapGenerator.ValidateEditedMap(board, null, sites) ?? CheckEditorAssets();
            }
            catch (ArgumentException failure) { issue = failure.Message; }
            mapEditor.Validation(issue == null, issue);
            mapEditor.Status(issue ?? "Map validation passed.");
        }
    }
}
