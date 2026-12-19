using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class MapEditorView
    {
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
                catch (Exception problem) when (problem is ArgumentException or FormatException or System.IO.InvalidDataException or System.IO.IOException or UnauthorizedAccessException)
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
                    var text = labels[used] ??= HudWidgets.Label(levels, "Map level overlay", "", 13);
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

        }

        private static RectTransform Box(Transform parent, string name, Color color)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Surface(rect, color);
            return rect;
        }
    }
}
