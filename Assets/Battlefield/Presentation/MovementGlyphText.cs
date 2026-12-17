using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MovementGlyphText : Text
    {
        internal const string Symbol = "\u2B21";

        // LegacyRuntime can report U+2B21 as available with zero advance and a 2px atlas entry.
        // Reserve the enlarged outline and side bearings in the text generator without changing line height.
        private const string Slot = "\u00A0\u25A0\u00A0";
        private const string MarkedSlot = "\u00A0<color=#01FBB9>\u25A0</color>\u00A0";
        private const float GlyphScale = 1.4f;

        public override float preferredWidth => Measure(Vector2.zero, height: false);
        public override float preferredHeight => Measure(new Vector2(rectTransform.rect.width, 0), height: true);

        private float Measure(Vector2 extents, bool height)
        {
            string layoutText = m_Text.Replace(Symbol, Slot);
            var settings = GetGenerationSettings(extents);
            return (height ? cachedTextGeneratorForLayout.GetPreferredHeight(layoutText, settings) :
                cachedTextGeneratorForLayout.GetPreferredWidth(layoutText, settings)) / pixelsPerUnit;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            string original = m_Text;
            m_Text = original.Replace(Symbol, MarkedSlot);
            try { base.OnPopulateMesh(mesh); }
            finally { m_Text = original; }

            int vertexCount = mesh.currentVertCount;
            for (int index = 0; index < vertexCount; index += 4)
            {
                UIVertex upperLeft = default, lowerRight = default;
                mesh.PopulateUIVertex(ref upperLeft, index);
                if (upperLeft.color.r != 1 || upperLeft.color.g != 251 || upperLeft.color.b != 185) continue;
                mesh.PopulateUIVertex(ref lowerRight, index + 2);
                var center = (upperLeft.position + lowerRight.position) / 2;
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
