using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action showRiver, showOverpass, showStreets;
        private Action showStreetShowcase, showWaterShowcase, showUrbanShowcase;
        private RectTransform elevationArrows;
        private Button elevationUp, elevationDown;
        private RawImage elevationUpIcon, elevationDownIcon;

        internal void ConfigureStreets(Action open) => showStreets = open;
        internal void ConfigureShowcases(Action streets, Action water, Action urban) =>
            (showStreetShowcase, showWaterShowcase, showUrbanShowcase) = (streets, water, urban);
        internal void ConfigureBridges(Action river, Action overpass) => (showRiver, showOverpass) = (river, overpass);

        internal void CreateElevationArrows(Action<int> change)
        {
            elevationArrows = HudWidgets.Rect(canvasRect, "Destination elevation");
            blocking.Add(elevationArrows);
            elevationUp = Arrow("Higher elevation", 1, -90, out elevationUpIcon);
            elevationDown = Arrow("Lower elevation", -1, 90, out elevationDownIcon);
            elevationArrows.gameObject.SetActive(false);

            Button Arrow(string name, int direction, float angle, out RawImage icon)
            {
                var button = HudWidgets.Button(elevationArrows, name, "", () => change(direction));
                button.GetComponentInChildren<HudText>().gameObject.SetActive(false);
                var rect = HudWidgets.Rect(button.transform, "Chevron");
                HudWidgets.Anchor(rect, 0.5f, 0.5f);
                rect.sizeDelta = new Vector2(22, 22);
                rect.localRotation = Quaternion.Euler(0, 0, angle);
                icon = rect.gameObject.AddComponent<RawImage>();
                icon.texture = Resources.Load<Texture2D>("Lucide/chevron-right");
                icon.raycastTarget = false;
                return button;
            }
        }

        internal bool IsOverElevationArrows(Vector2 screen) => elevationArrows.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(elevationArrows, screen);

        internal void ShowElevationArrows(Vector3 screen, bool higher = false, bool lower = false)
        {
            bool visible = screen.z > 0 && (higher || lower) && open == Drawer.None;
            elevationArrows.gameObject.SetActive(visible);
            if (!visible) return;
            float size = touch;
            float gap = 2;
            float tower = size * 2 + gap;
            float x = screen.x / canvas.scaleFactor;
            float y = height - screen.y / canvas.scaleFactor;
            x = x + size * 1.25f + size <= width ? x + size * 1.25f : x - size * 2;
            HudWidgets.Place(elevationArrows, Mathf.Clamp(x, 0, width - size), Mathf.Clamp(y - tower / 2, 0, height - tower), size, tower);
            HudWidgets.Place((RectTransform)elevationUp.transform, 0, 0, size, size);
            HudWidgets.Place((RectTransform)elevationDown.transform, 0, size + gap, size, size);
            elevationUp.interactable = higher;
            elevationDown.interactable = lower;
            elevationUpIcon.color = higher ? Color.white : new Color(1, 1, 1, 0.35f);
            elevationDownIcon.color = lower ? Color.white : new Color(1, 1, 1, 0.35f);
        }
    }
}
