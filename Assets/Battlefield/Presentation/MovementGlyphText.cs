using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MovementGlyphText : Text, IPointerMoveHandler, IPointerExitHandler
    {
        internal const string Symbol = "\u2B21";

        // LegacyRuntime can report U+2B21 as available with zero advance and a 2px atlas entry.
        // Reserve the enlarged outline and side bearings in the text generator without changing line height.
        private const string Slot = "\u00A0\u25A0\u00A0";
        private const string MarkedSlot = "\u00A0<color=#01FBB9>\u25A0</color>\u00A0";
        private const float GlyphScale = 1.4f;
        private const string InlineSlot = "\u2009■\u2009";
        private readonly List<(Rect Bounds, HudIcon Icon)> icons = new();
        internal Action<string> ShowHint { get; set; }
        internal string DefaultHint { get; set; }

        private static string LayoutIcons(string value, bool marked)
        {
            int start = value.IndexOfAny(Symbols);
            if (start < 0) return value;
            var output = new StringBuilder(value.Length + 40);
            output.Append(value, 0, start);
            for (int i = start; i < value.Length; i++)
            {
                int icon = value[i] - HudIcons.Start;
                if (icon < 0 || icon >= (int)HudIcon.Count) output.Append(value[i]);
                else if (!marked) output.Append(InlineSlot);
                else output.Append("\u2009<color=#01FB").Append((64 + icon).ToString("X2")).Append(">■</color>\u2009");
            }
            return output.ToString();
        }

        private static readonly char[] Symbols = IconCharacters();

        private static char[] IconCharacters()
        {
            var characters = new char[(int)HudIcon.Count];
            for (int i = 0; i < characters.Length; i++) characters[i] = (char)(HudIcons.Start + i);
            return characters;
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            if (ShowHint == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, eventData.enterEventCamera, out var local);
            foreach (var icon in icons)
                if (icon.Bounds.Contains(local)) { ShowHint(HudIcons.Name(icon.Icon)); return; }
            ShowHint(DefaultHint);
        }

        public void OnPointerExit(PointerEventData eventData) => ShowHint?.Invoke(null);

        private float InlineCenterY(VertexHelper mesh, int markerIndex, int vertexCount, float center)
        {
            // Use the nearby text's optical center and ignore spaces, punctuation and reserved icon glyphs.
            for (int distance = 4; distance <= 16; distance += 4)
            {
                for (int direction = 1; direction >= -1; direction -= 2)
                {
                    int next = markerIndex + distance * direction;
                    if (next < 0 || next + 2 >= vertexCount) continue;
                    UIVertex top = default, bottom = default;
                    mesh.PopulateUIVertex(ref top, next);
                    mesh.PopulateUIVertex(ref bottom, next + 2);
                    if (top.color.r == 1 && top.color.g == 251) continue;
                    float height = top.position.y - bottom.position.y;
                    float midpoint = (top.position.y + bottom.position.y) / 2;
                    if (height >= fontSize * 0.46f && Mathf.Abs(midpoint - center) < fontSize * 0.35f)
                        return midpoint;
                }
            }
            return center;
        }

        public override float preferredWidth => Measure(Vector2.zero, height: false);
        public override float preferredHeight => Measure(new Vector2(rectTransform.rect.width, 0), height: true);

        private float Measure(Vector2 extents, bool height)
        {
            string layoutText = LayoutIcons(m_Text.Replace(Symbol, Slot), marked: false);
            var settings = GetGenerationSettings(extents);
            return (height ? cachedTextGeneratorForLayout.GetPreferredHeight(layoutText, settings) :
                cachedTextGeneratorForLayout.GetPreferredWidth(layoutText, settings)) / pixelsPerUnit;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            string original = m_Text;
            icons.Clear();
            m_Text = LayoutIcons(original.Replace(Symbol, MarkedSlot), marked: true);
            try { base.OnPopulateMesh(mesh); }
            finally { m_Text = original; }

            int vertexCount = mesh.currentVertCount;
            for (int index = 0; index < vertexCount; index += 4)
            {
                UIVertex upperLeft = default, lowerRight = default;
                mesh.PopulateUIVertex(ref upperLeft, index);
                if (upperLeft.color.r != 1 || upperLeft.color.g != 251) continue;
                int icon = upperLeft.color.b - 64;
                bool isMovementSymbol = upperLeft.color.b == 185;
                if (!isMovementSymbol && (icon < 0 || icon >= (int)HudIcon.Count)) continue;
                mesh.PopulateUIVertex(ref lowerRight, index + 2);
                var center = (upperLeft.position + lowerRight.position) / 2;
                if (!isMovementSymbol)
                {
                    float iconSize = fontSize * 1.06f;
                    center.y = InlineCenterY(mesh, index, vertexCount, center.y);
                    var marker = upperLeft;
                    marker.uv0 = (upperLeft.uv0 + lowerRight.uv0) / 2;
                    marker.position = center;
                    for (int corner = 0; corner < 4; corner++) mesh.SetUIVertex(marker, index + corner);
                    HudIcons.Draw(mesh, (HudIcon)icon, center, iconSize, marker, Color.Lerp(color, Color.white, 0.25f));
                    icons.Add((new Rect((Vector2)center - Vector2.one * (iconSize * .55f), Vector2.one * (iconSize * 1.1f)), (HudIcon)icon));
                    continue;
                }
                float radiusX = (lowerRight.position.x - upperLeft.position.x) * 0.42f * GlyphScale;
                float radiusY = (upperLeft.position.y - lowerRight.position.y) * 0.57f * GlyphScale;
                if (radiusX <= 0 || radiusY <= 0) continue;

                // The preceding digit is separated from the marker by its nonbreaking side bearing.
                if (index >= 8)
                {
                    UIVertex digitTop = default, digitBottom = default;
                    mesh.PopulateUIVertex(ref digitTop, index - 8);
                    mesh.PopulateUIVertex(ref digitBottom, index - 6);
                    if (digitTop.position.y > digitBottom.position.y &&
                        Mathf.Abs(center.y - (digitTop.position.y + digitBottom.position.y) / 2) <= fontSize / 2f)
                        center.y = (digitTop.position.y + digitBottom.position.y) / 2;
                }

                var vertex = upperLeft;
                vertex.position = center;
                vertex.color = color;
                vertex.uv0 = (upperLeft.uv0 + lowerRight.uv0) / 2;
                for (int corner = 0; corner < 4; corner++) mesh.SetUIVertex(vertex, index + corner);

                int first = mesh.currentVertCount;
                float inset = Mathf.Clamp(1 - 1.55f / radiusX, 0.55f, 0.81f);
                for (int corner = 0; corner < 6; corner++)
                {
                    float angle = -corner * Mathf.PI / 3;
                    var offset = new Vector3(radiusX * Mathf.Cos(angle), radiusY * Mathf.Sin(angle));
                    vertex.position = center + offset;
                    mesh.AddVert(vertex);
                    vertex.position = center + offset * inset;
                    mesh.AddVert(vertex);
                    int outer = first + 2 * corner;
                    int next = first + 2 * ((corner + 1) % 6);
                    mesh.AddTriangle(outer, next, outer + 1);
                    mesh.AddTriangle(next, next + 1, outer + 1);
                }
            }
        }
    }
}
