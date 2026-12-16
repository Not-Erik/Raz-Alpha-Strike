using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PrototypeHud
    {
        internal static readonly Color Amber = new Color32(0xD4, 0xA3, 0x4F, 255);
        private static readonly Color Graphite = new Color32(0x30, 0x32, 0x37, 255);
        private static readonly Color Background = new Color32(0x20, 0x21, 0x24, 255);
        private static readonly Color Ink = new Color32(0xEB, 0xE9, 0xE4, 255);
        private RectTransform panel;
        private Text title, inspection, unitInfo;
        private RectTransform unitPanel;
        private string lastHover, lastSelection;

        internal static PrototypeHud Create(Transform parent, Action<MapSize> showMap)
        {
            var hud = new PrototypeHud();
            if (EventSystem.current == null)
            {
                var events = new GameObject("Battlefield input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(parent, false);
            }
            var canvasObject = new GameObject("Battlefield HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1100, 650);
            scaler.matchWidthOrHeight = 0.5f;

            hud.panel = Box(canvasObject.transform, "Terrain inspector", 12, 12, 348, 150);
            hud.panel.gameObject.AddComponent<Image>().color = Graphite;
            hud.title = Label(hud.panel, "Map size", 12, 6, 324, 28, Amber);
            MapSize[] sizes = { MapSize.Small, MapSize.Standard, MapSize.Large };
            for (int i = 0; i < sizes.Length; i++)
            {
                MapSize size = sizes[i];
                var rect = Box(hud.panel, size.ToString(), 12 + i * 109, 40, 105, 38);
                var image = rect.gameObject.AddComponent<Image>();
                image.color = Background;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => showMap(size));
                Label(rect, $"{(int)size} x 17", 8, 0, 91, 38, Ink);
            }
            hud.inspection = Label(hud.panel, "Terrain", 12, 84, 324, 58, Ink);
            hud.inspection.alignment = TextAnchor.UpperLeft;
            hud.unitPanel = Box(canvasObject.transform, "Selected unit", 12, 0, 348, 82);
            hud.unitPanel.anchorMin = hud.unitPanel.anchorMax = Vector2.zero;
            hud.unitPanel.anchoredPosition = new Vector2(12, 94);
            hud.unitPanel.gameObject.AddComponent<Image>().color = Graphite;
            hud.unitInfo = Label(hud.unitPanel, "Unit details", 12, 8, 324, 66, Amber);
            hud.unitInfo.alignment = TextAnchor.UpperLeft;
            hud.ShowUnit(null);
            return hud;
        }

        private static RectTransform Box(Transform parent, string name, int x, int y, int width, int height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Text Label(Transform parent, string name, int x, int y, int w, int h, Color color)
        {
            var label = Box(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 16;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = color;
            label.raycastTarget = false;
            label.text = name;
            return label;
        }

        internal bool Contains(Vector2 position) =>
            RectTransformUtility.RectangleContainsScreenPoint(panel, position) ||
            (unitPanel.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(unitPanel, position));

        internal void ShowUnit(string info)
        {
            unitPanel.gameObject.SetActive(info != null);
            unitInfo.text = info ?? string.Empty;
        }

        internal void ShowSize(MapSize size, int count)
        {
            title.text = $"{size} battlefield  /  {count} hexes";
            lastHover = lastSelection = string.Empty;
        }

        internal void Inspect(string hover, string selection)
        {
            if (lastHover == hover && lastSelection == selection) return;
            inspection.text = $"Hover     {hover ?? "-"}\nSelected  {selection ?? "-"}";
            lastHover = hover;
            lastSelection = selection;
        }
    }
}
