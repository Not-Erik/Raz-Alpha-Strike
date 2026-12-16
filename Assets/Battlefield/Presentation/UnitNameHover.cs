using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class UnitNameHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Text title;
        private RectTransform line;
        private Texture2D hand;
        private bool hovered;

        internal void Bind(Text label)
        {
            title = label;
            line = HudWidgets.Rect(label.transform, "Unit name underline");
            HudWidgets.Anchor(line, 0, 0.5f);
            HudWidgets.Surface(line, HudWidgets.Amber).raycastTarget = false;
            line.gameObject.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (eventData is not ExtendedPointerEventData { device: Mouse } || hovered) return;
            hovered = true;
            title.fontStyle = FontStyle.Bold;
            line.gameObject.SetActive(true);
            Refresh();
            if (hand == null) hand = CreateHand();
            Cursor.SetCursor(hand, new Vector2(7, 1), CursorMode.Auto);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (eventData is ExtendedPointerEventData { device: Mouse }) Clear();
        }

        internal void Refresh()
        {
            if (!hovered) return;
            line.anchoredPosition = new Vector2(0, -title.fontSize * 0.48f);
            line.sizeDelta = new Vector2(Mathf.Min(title.preferredWidth, title.rectTransform.rect.width), 1);
        }

        private void OnDisable() => Clear();
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Clear();
        }

        private void OnDestroy()
        {
            if (hand != null) Destroy(hand);
        }

        private void Clear()
        {
            if (!hovered) return;
            hovered = false;
            title.fontStyle = FontStyle.Normal;
            line.gameObject.SetActive(false);
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        private static Texture2D CreateHand()
        {
            string[] rows =
            {
                "......###", ".....#+++#", ".....#+++#", ".....#+++#", ".....#+++#",
                ".....#++####", ".....#++#++####", ".....#++#++#++##", ".###.#++#++#++#++#",
                "#+++#++++++#++#++#", "#++++#+++++++++++#", ".#+++++++++++++++#",
                "..#++++++++++++++#", "...#++++++++++++#", "....#+++++++++++#",
                ".....#+++++++++#", "......#++++++++#", "......#++++++++#",
                "......##########"
            };
            const int size = 24;
            var pixels = new Color32[size * size];
            var outline = new Color32(28, 29, 31, 255);
            var ink = new Color32(255, 255, 252, 255);
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char shape = rows[y][x];
                if (shape != '.') pixels[(size - 1 - y) * size + x] = shape == '#' ? outline : ink;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Unit details pointer",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
