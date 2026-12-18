using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SegmentTrack : MaskableGraphic
    {
        private const float MinimumSlot = 6f, Row = 9f, Gap = 1.5f;
        private int capacity, current;
        private Color32 filled;
        private Color32[] gradient;

        internal int Capacity => capacity;
        internal int Current => current;
        internal bool SingleRow { get; set; }
        internal int RowCount => SingleRow ? 1 : Rows(capacity, rectTransform.rect.width);
        internal static int Columns(float width) => Mathf.Max(1, Mathf.FloorToInt(width / MinimumSlot));
        internal static int Rows(int count, float width) => Mathf.Max(1, Mathf.CeilToInt((float)count / Columns(width)));
        internal static float RequiredHeight(int count, float width) => Rows(count, width) * Row;

        internal void Bind(int total, int value, Color color, Color32[] segmentGradient = null)
        {
            capacity = total;
            current = value;
            filled = color;
            gradient = segmentGradient;
            SetVerticesDirty();
        }

        internal Color32 SegmentColor(int i)
        {
            var color = gradient != null && i < gradient.Length ? gradient[i] : filled;
            if (i < current) return color;
            var empty = new Color32(0x50, 0x53, 0x58, 255);
            return gradient == null ? empty : Color32.Lerp(empty, color, 0.20f);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (capacity <= 0) return;
            Rect bounds = rectTransform.rect;
            int columns = SingleRow ? capacity : Mathf.Min(capacity, Columns(bounds.width));
            float slot = bounds.width / columns;
            float gap = SingleRow ? Mathf.Min(Gap, slot * .25f) : Gap;
            for (int i = 0; i < capacity; i++)
            {
                float x = bounds.xMin + (i % columns) * slot;
                float y = bounds.yMax - (i / columns) * Row;
                Quad(vh, x, y - Row + Gap, x + slot - gap, y - Gap, SegmentColor(i));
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
