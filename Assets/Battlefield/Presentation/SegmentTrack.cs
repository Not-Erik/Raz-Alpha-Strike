using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SegmentTrack : MaskableGraphic
    {
        private const float Slot = 11f, Row = 12f, Gap = 2f;
        private int capacity, current;
        private Color32 filled;

        internal int Capacity => capacity;
        internal int Current => current;
        internal int RowCount => Rows(capacity, rectTransform.rect.width);
        internal static int Columns(float width) => Mathf.Max(1, Mathf.FloorToInt(width / Slot));
        internal static int Rows(int count, float width) => Mathf.Max(1, Mathf.CeilToInt((float)count / Columns(width)));
        internal static float RequiredHeight(int count, float width) => Rows(count, width) * Row;

        internal void Bind(int total, int value, Color color)
        {
            capacity = total;
            current = value;
            filled = color;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int columns = Columns(rectTransform.rect.width);
            Rect bounds = rectTransform.rect;
            for (int i = 0; i < capacity; i++)
            {
                float x = bounds.xMin + (i % columns) * Slot;
                float y = bounds.yMax - (i / columns) * Row;
                Quad(vh, x, y - Row + Gap, x + Slot - Gap, y - Gap,
                    i < current ? filled : new Color32(0x55, 0x58, 0x5E, 255));
            }
        }

        internal static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 color)
        {
            Vertex(vh, new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0), color);
        }

        internal static void Vertex(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int index = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(index, index + 1, index + 2);
            vh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
