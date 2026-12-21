using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class MechPaintingPanel
    {
        internal readonly EditorCommands Edits = new();
        internal bool ContainsConfirmation(Vector2 screen) => applyUnitButton.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)applyUnitButton.transform, screen);

        private RectTransform Heading(Transform parent, string caption)
        {
            var rect = HudWidgets.Rect(parent, caption);
            HudWidgets.Surface(rect, HudWidgets.Title).raycastTarget = false;
            var label = HudWidgets.Label(rect, caption, caption, 13);
            HudWidgets.Fill(label.rectTransform, 3);
            return rect;
        }

        private void LayoutMode()
        {
            const int inset = 10, wide = 302;
            void Put(Component control, float x, float y, float width, float height = 24) =>
                HudWidgets.Place((RectTransform)control.transform, x, y, width, height);
            void Find(RectTransform group, string name, int x, int y, int width, int height = 24) =>
                Put(group.Find(name), x, y, width, height);

            if (access == Access.Development)
            {
                for (int i = 0; i < modeButtons.Length; i++) Put(modeButtons[i], i * 101, 0, 100, 30);
            }
            else
            {
                Put(modeButtons[(int)(access == Access.Model ? Mode.Regions : Mode.Paint)], 0, 0, 149, 32);
                Put(modeButtons[(int)Mode.Recolor], 153, 0, 149, 32);
            }

            Put(ToolTitle, inset, 0, wide, 22);
            for (int i = 0; i < tools.Length; i++) Put(tools[i], inset + i * 102, 25, 98);
            Put(toleranceLabel, inset, 52, 107);
            Put(angle, 121, 55, 189, MechPaintPalette.SliderHeight);
            Put(brushLabel, inset, 75, 107);
            Put(brushSize, 121, 78, 189, MechPaintPalette.SliderHeight);

            bool regionMode = mode == Mode.Regions, recolor = mode == Mode.Recolor;
            int categoryY = regionMode ? 104 : 0;
            RegionTitle.gameObject.SetActive(mode != Mode.Paint);
            Put(RegionTitle, inset, categoryY, wide, 21);
            Put(categories, inset, categoryY + 24, wide, 64);
            for (int i = 0; i < RegionButtons.Length; i++)
            {
                int column = i % 4, row = i / 4;
                var button = categoryButtons[RegionButtons[i].id];
                Put(button, column * 76, row * 26, 73);
                // Leave the first pixels for the region-color chip.
                var caption = button.GetComponentInChildren<HudText>();
                caption.fontSize = 11;
                caption.rectTransform.offsetMin = new Vector2(11, 1);
            }
            Put(useBase, 228, 1, 73, 19);
            Find(regionControls, "Regions on", inset, 183, 149);
            Find(regionControls, "Unassigned off", 163, 183, 149);
            Put(TemplateTitle, inset, 216, wide, 22);
            Put(templateName, inset, 241, wide, 25);
            Find(regionControls, "Export template", inset, 270, 149);
            Find(regionControls, "Import template", 163, 270, 149);
            Find(regionControls, "Save default", inset, 298, 149);
            Find(regionControls, "Load default", 163, 298, 149);
            Find(regionControls, "Open template files", inset, 326, 149);
            Find(regionControls, "Remove region", 163, 326, 149);

            int colorY = recolor ? 78 : 100;
            ColorTitle.gameObject.SetActive(!regionMode);
            Put(ColorTitle, inset, colorY, wide, 20);
            Put(paletteControls, 0, colorY + 23, MechCelPreview.SidebarWidth, 356);
            Find(paletteControls, "Recent", inset, 330, 45, 20);
            for (int i = 0; i < chips.Length; i++) Put(chips[i], 59 + i * 39, 328, 32, 22);

            bool technical = access == Access.Model;
            int actionY = regionMode ? 384 : (technical && recolor ? 456 : colorY + 382);
            selected.gameObject.SetActive(regionMode);
            Put(selected, inset, 354, wide, 18);
            if (regionMode || recolor)
            {
                Put(apply, inset, actionY, 126);
                Put(undo, 140, actionY, 83);
                Put(redo, 227, actionY, 85);
            }
            else
            {
                Put(apply, inset, actionY, 73);
                Put(resetPaint, 86, actionY, 73);
                Put(undo, 162, actionY, 73);
                Put(redo, 238, actionY, 74);
            }
            applyLabel.text = regionMode ? "Assign region" : recolor ? "Apply color" : "Paint";
            resetPaint.GetComponentInChildren<HudText>().text = "Reset";
            SchemeTitle.gameObject.SetActive(!technical && !regionMode);
            Put(SchemeTitle, inset, actionY + 28, wide, 19);
            Put(scheme, inset, actionY + 50, 202, 24);
            Put(schemeControls[1].transform, 216, actionY + 50, 96);
            schemeControls[1].GetComponentInChildren<HudText>().text = "Browse";
            Put(schemeControls[2].transform, inset, actionY + 78, 98);
            Put(schemeControls[3].transform, 112, actionY + 78, 98);
            Put(schemeControls[4].transform, 214, actionY + 78, 98);
            Put(status, inset, technical ? actionY + 24 : actionY + (regionMode ? 26 : 105), wide, technical ? 18 : 24);
        }

        internal void PositionConfirmation(RectTransform viewport)
        {
            var rect = (RectTransform)applyUnitButton.transform;
            rect.SetParent(viewport, false);
            HudWidgets.Anchor(rect, .5f, 0);
            HudWidgets.Place(rect, 0, -14, 204, 38);
            applyUnitButton.targetGraphic.color = HudWidgets.Title;
            var label = applyUnitButton.GetComponentInChildren<HudText>();
            label.text = "Apply to Unit";
            label.color = HudWidgets.Amber;
            label.fontSize = 17;
            HudIcons.Hint(applyUnitButton.targetGraphic, "Apply this appearance to the selected unit.", HoverHint);
        }

        internal Action<string> HoverHint { get; set; }

        private static void FitInput(TMP_InputField input)
        {
            input.textViewport.offsetMin = new Vector2(8, 3);
            input.textViewport.offsetMax = new Vector2(-8, -3);
        }

        internal void AttachTooltips()
        {
            HudIcons.Hint(tools[0].targetGraphic, "Select one triangle.", text => HoverHint?.Invoke(text));
            HudIcons.Hint(tools[1].targetGraphic, "Paint connected faces. A drag is a single undo step.", text => HoverHint?.Invoke(text));
            HudIcons.Hint(tools[2].targetGraphic, "Select the whole model.", text => HoverHint?.Invoke(text));
            HudIcons.Hint(undo.targetGraphic, "Undo  ·  Ctrl+Z / Mouse 4", text => HoverHint?.Invoke(text));
            HudIcons.Hint(redo.targetGraphic, "Redo  ·  Ctrl+Y / Mouse 5", text => HoverHint?.Invoke(text));
        }
    }
}
