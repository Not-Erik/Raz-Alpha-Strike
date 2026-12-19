using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum MapEditorCommand { New, Generate, Load, Save, Duplicate, Playtest, Validate, Return, Undo, Redo, Terrain,
        Raise, Depth, Roads, Bridge, Buildings, Fortify, Assets, Stack, Erase, Fill, Sample, Rotate, Overlay }

    internal sealed class MapEditorView
    {
        private readonly RectTransform parent, root, file, tools, palette;
        private readonly HudText title, status, settings, hover;
        private readonly Button[] files, buttons;
        private readonly Dictionary<string, Button> swatches = new();
        private readonly Dictionary<MapEditorCommand, Button> toolButtons = new();
        private readonly Button minus, plus;
        private RectTransform modal;
        private float width, height, touch;
        private readonly HudText[] labels = new HudText[816];
        private int visibleLabels;
        internal bool Modal => modal != null;

        internal MapEditorView(RectTransform canvas, IEnumerable<(string Id, string Label, Color Color)> terrains,
            Action<MapEditorCommand> command, Action<string> terrain, Action<int> radius, Action<string> hint)
        {
            parent = canvas;
            root = HudWidgets.Rect(parent, "Map Editor HUD");
            HudWidgets.Fill(root);
            file = Box(root, "Map Editor file controls", HudWidgets.Title);
            tools = Box(root, "Map Editor tools", HudWidgets.Graphite);
            palette = Box(root, "Map Editor terrain palette", HudWidgets.Graphite);
            title = HudWidgets.Label(file, "Map editor title", "Map Editor", 20);
            settings = HudWidgets.Label(tools, "Map brush settings", "", 15);
            hover = HudWidgets.Label(palette, "Map editor hex info", "", 15);
            status = HudWidgets.Label(tools, "Map editor status", "", 15);
            status.textWrappingMode = TextWrappingModes.Normal;
            files = new[] { Make(file, "New", "Blank maps and examples", MapEditorCommand.New),
                Make(file, "Generate", "Open a generated map; choose size, biome and seed", MapEditorCommand.Generate),
                Make(file, "Load", "Open a saved map", MapEditorCommand.Load),
                Make(file, "Save", "Save a named map", MapEditorCommand.Save),
                Make(file, "Duplicate", "Save this map under a new name", MapEditorCommand.Duplicate),
                Make(file, "Validate", "Check structure legality and ground connectivity", MapEditorCommand.Validate),
                Make(file, "Playtest", "Open Army Builder using this map", MapEditorCommand.Playtest),
                Make(file, "Return", "Leave the map editor", MapEditorCommand.Return) };
            buttons = new[] { Make(tools, "Terrain", "Paint the selected terrain", MapEditorCommand.Terrain, HudIcon.Woods),
                Make(tools, "Elevation", "Set a land elevation or connected water surface", MapEditorCommand.Raise, HudIcon.Altitude),
                Make(tools, "Depth", "Set water depth without moving its surface", MapEditorCommand.Depth, HudIcon.Water),
                Make(tools, "Road", "Paint roads and connect level neighbors", MapEditorCommand.Roads, HudIcon.Range),
                Make(tools, "Bridge", "Select two straight bridge approaches", MapEditorCommand.Bridge, HudIcon.Movement),
                Make(tools, "Building", "Choose the existing building profile and height", MapEditorCommand.Buildings, HudIcon.Structure),
                Make(tools, "Fortify", "Place fieldworks or a wall segment", MapEditorCommand.Fortify, HudIcon.Armor),
                Make(tools, "Assets", "Choose an installed terrain prefab", MapEditorCommand.Assets, HudIcon.Size),
                Make(tools, "Stack", "Select a compatible modular upper storey", MapEditorCommand.Stack, HudIcon.Split),
                Make(tools, "Erase", "Remove an asset, bridge, road or fieldwork", MapEditorCommand.Erase, HudIcon.Miss),
                Make(tools, "Fill", "Fill a contiguous region of the selected hex terrain", MapEditorCommand.Fill, HudIcon.Split),
                Make(tools, "Sample", "Pick terrain, elevation and depth from a hex", MapEditorCommand.Sample, HudIcon.Target),
                Make(tools, "Rotate", "Rotate the current asset sixty degrees (R)", MapEditorCommand.Rotate, HudIcon.Tmm),
                Make(tools, "Overlay", "Toggle elevation and water-depth labels", MapEditorCommand.Overlay, HudIcon.Probe),
                Make(tools, "Undo", "Undo last brush stroke or placement (Ctrl+Z)", MapEditorCommand.Undo),
                Make(tools, "Redo", "Redo undone work (Ctrl+Y)", MapEditorCommand.Redo) };
            minus = HudWidgets.Button(tools, "Smaller brush", "−", () => radius(-1));
            plus = HudWidgets.Button(tools, "Larger brush", "+", () => radius(1));
            foreach (var (id, label, color) in terrains)
            {
                var button = HudWidgets.Button(palette, "Terrain " + id, "", () => terrain(id), label: false);
                var swatch = HudWidgets.Rect(button.transform, "Terrain swatch");
                HudWidgets.Fill(swatch, 4);
                var tint = HudWidgets.Surface(swatch, color);
                tint.raycastTarget = false;
                var icon = id == "water" || id.Contains("ice") ? HudIcon.Water :
                    id.Contains("woods") || id.Contains("jungle") || id == "planted-fields" ? HudIcon.Woods :
                    id.Contains("magma") ? HudIcon.Heat : id is "paved" or "rails" ? HudIcon.Range :
                    id is "clear" or "sand" or "tundra" ? HudIcon.Hold : HudIcon.Cover;
                HudIconGraphic.Create(button.transform, icon, 20).color = Color.white;
                Tip(button, label);
                swatches.Add(id, button);
            }
            root.gameObject.SetActive(false);

            Button Make(RectTransform group, string caption, string tip, MapEditorCommand id, HudIcon? icon = null)
            {
                var button = HudWidgets.Button(group, "Map editor " + caption, caption, () => command(id), label: !icon.HasValue);
                if (icon.HasValue) HudIconGraphic.Create(button.transform, icon.Value, 21);
                toolButtons.Add(id, button);
                Tip(button, tip);
                return button;
            }

            void Tip(Button button, string tip)
            {
                var tooltip = button.gameObject.AddComponent<HudHint>();
                tooltip.Explanation = tip;
                tooltip.Show = hint;
            }
        }

        internal void Visible(bool value)
        {
            root.gameObject.SetActive(value);
            if (value) root.SetAsLastSibling(); else Dismiss();
        }

        internal void Layout(float w, float h, float t)
        {
            width = w; height = h; touch = Mathf.Clamp(t, 32, 42);
            float col = Mathf.Clamp(w * .20f, 232, 315);
            HudWidgets.Place(file, 8, 8, w - 16, 44);
            float actionWidth = Mathf.Clamp((w - 160) / files.Length, 47, 100);
            HudWidgets.Place(title.rectTransform, 8, 0, w - 24 - files.Length * actionWidth, 44);
            for (int i = 0; i < files.Length; i++)
                HudWidgets.Place((RectTransform)files[i].transform, w - 20 - actionWidth * (files.Length - i), 5, actionWidth - 4, 34);
            float block = (col - 14) / 7;
            float paletteHeight = Mathf.Ceil(swatches.Count / 7f) * block + 36;
            HudWidgets.Place(palette, 8, 58, col, paletteHeight);
            int item = 0;
            foreach (var button in swatches.Values)
            {
                HudWidgets.Place((RectTransform)button.transform, 7 + item % 7 * block, 7 + item / 7 * block, block - 2, block - 2);
                item++;
            }
            HudWidgets.Place(hover.rectTransform, 8, paletteHeight - 28, col - 16, 25);
            HudWidgets.Place(tools, 8, 64 + paletteHeight, col, 228);
            for (int i = 0; i < buttons.Length; i++)
                HudWidgets.Place((RectTransform)buttons[i].transform, 8 + i % 6 * ((col - 14) / 6), 8 + i / 6 * 36, (col - 14) / 6 - 3, 33);
            HudWidgets.Place((RectTransform)minus.transform, 8, 118, 35, 34);
            HudWidgets.Place((RectTransform)plus.transform, col - 43, 118, 35, 34);
            HudWidgets.Place(settings.rectTransform, 51, 118, col - 102, 34);
            HudWidgets.Place(status.rectTransform, 8, 155, col - 16, 66);
        }

        internal bool Contains(Vector2 position) => Modal ||
            RectTransformUtility.RectangleContainsScreenPoint(file, position) ||
            RectTransformUtility.RectangleContainsScreenPoint(tools, position) ||
            RectTransformUtility.RectangleContainsScreenPoint(palette, position);

        internal void Refresh(MapEditHistory history, string terrain, MapEditorCommand tool, int radius, int rotation)
        {
            title.text = "Map Editor  ·  " + history.Document.name + (history.Dirty ? " *" : "");
            settings.text = tool is MapEditorCommand.Assets or MapEditorCommand.Stack ? $"Facing {rotation * 60}°" : $"Radius {radius}";
            toolButtons[MapEditorCommand.Undo].interactable = history.CanUndo;
            toolButtons[MapEditorCommand.Redo].interactable = history.CanRedo;
            foreach (var pair in swatches) pair.Value.targetGraphic.color = pair.Key == terrain ? HudWidgets.Amber : HudWidgets.Background;
            foreach (var pair in toolButtons) pair.Value.targetGraphic.color = pair.Key == tool ? HudWidgets.Title : HudWidgets.Background;
        }

        internal void Status(string value) => status.text = value;
        internal void Hover(string value) => hover.text = value;
        internal void Dismiss()
        {
            if (modal == null) return;
            modal.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(modal.gameObject);
            modal = null;
        }

        internal void Choose(string heading, IEnumerable<(string Key, string Label)> items, Action<string> pick)
        {
            Dismiss();
            modal = HudChoicePopup.Open(root, width, height, touch, heading, items, null, (key, _) =>
            { Dismiss(); pick(key); }, Dismiss);
        }

        internal void Ask(string heading, string initial, Action<string> accept)
        {
            var panel = Dialog(heading);
            var input = HudWidgets.Input(panel, "Map editor value", heading);
            input.SetTextWithoutNotify(initial);
            HudWidgets.Place((RectTransform)input.transform, 10, 38, panel.sizeDelta.x - 20, 40);
            var message = HudWidgets.Label(panel, "Map editor input error", "", 14, HudWidgets.Damage);
            HudWidgets.Place(message.rectTransform, 10, 80, panel.sizeDelta.x - 20, 26);
            Controls(panel, "Apply", () =>
            {
                var prior = modal;
                try { accept(input.text); if (modal == prior) Dismiss(); }
                catch (Exception problem) when (problem is ArgumentException or FormatException or System.IO.IOException or UnauthorizedAccessException)
                { message.text = problem.Message; }
            }, Dismiss);
        }

        internal void Confirm(string heading, string detail, string action, Action accept, Action cancel = null)
        {
            var panel = Dialog(heading);
            var message = HudWidgets.Label(panel, "Map editor confirmation", detail, 16);
            message.textWrappingMode = TextWrappingModes.Normal;
            HudWidgets.Place(message.rectTransform, 10, 42, panel.sizeDelta.x - 20, 62);
            Controls(panel, action, () => { Dismiss(); accept(); }, () => { Dismiss(); cancel?.Invoke(); });
        }

        private RectTransform Dialog(string heading)
        {
            Dismiss();
            modal = Box(root, "Map Editor modal", new Color(0, 0, 0, .62f));
            HudWidgets.Fill(modal);
            var panel = Box(modal, heading, HudWidgets.Graphite);
            float w = Mathf.Min(420, width - 30);
            HudWidgets.Place(panel, (width - w) / 2, (height - 153) / 2, w, 153);
            var title = HudWidgets.Label(panel, "Map editor dialog title", heading, 20);
            HudWidgets.Place(title.rectTransform, 10, 0, w - 20, 37);
            return panel;
        }

        private static void Controls(RectTransform panel, string label, Action accept, Action cancel)
        {
            var ok = HudWidgets.Button(panel, "Map editor " + label, label, accept, HudWidgets.Amber);
            var no = HudWidgets.Button(panel, "Map editor Cancel", "Cancel", cancel);
            HudWidgets.Place((RectTransform)ok.transform, panel.sizeDelta.x - 110, 113, 100, 32);
            HudWidgets.Place((RectTransform)no.transform, panel.sizeDelta.x - 220, 113, 100, 32);
        }

        internal void Levels(MapDocument map, Camera camera, Transform board, float elevationStep, bool enabled)
        {
            int used = 0;
            if (enabled)
                for (int i = 0; i < map.cells.Length; i++)
                {
                    var cell = map.cells[i];
                    var (x, z) = map.HexAt(i).ToPlane();
                    var tile = cell.Tile;
                    var screen = camera.WorldToScreenPoint(board.TransformPoint(new Vector3((float)x, tile.SurfaceElevation * elevationStep + .06f, (float)z)));
                    if (screen.z < 0 || screen.x < 12 || screen.y < 12 || screen.x > Screen.width - 12 || screen.y > Screen.height - 12) continue;
                    var text = labels[used] ??= HudWidgets.Label(root, "Map level overlay", "", 13);
                    text.alignment = TextAlignmentOptions.Center;
                    var point = new Vector2(screen.x, screen.y);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, point, null, out var local);
                    HudWidgets.Place(text.rectTransform, local.x - parent.rect.xMin - 19, parent.rect.yMax - local.y - 10, 38, 20);
                    string value = tile.TerrainId == "water" ? $"{tile.WaterDepth}″" : tile.Elevation.ToString();
                    if (text.text != value) text.text = value;
                    text.color = tile.TerrainId == "water" ? new Color(.66f, .90f, 1) : HudWidgets.Ink;
                    text.gameObject.SetActive(!Contains(point));
                    used++;
                }
            for (int i = used; i < visibleLabels; i++) labels[i].gameObject.SetActive(false);
            visibleLabels = used;
            file.SetAsLastSibling();
            palette.SetAsLastSibling();
            tools.SetAsLastSibling();
            modal?.SetAsLastSibling();
        }

        private static RectTransform Box(Transform parent, string name, Color color)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Surface(rect, color);
            return rect;
        }
    }
}
