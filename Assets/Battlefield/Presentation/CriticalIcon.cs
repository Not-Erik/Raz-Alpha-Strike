using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CriticalIcon : MaskableGraphic
    {
        internal CriticalKind Kind { get; set; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            switch (Kind)
            {
                case CriticalKind.Engine:
                    Line(vh, -9, 7, 4, 7); Line(vh, 4, 7, 10, 3); Line(vh, 10, 3, 10, -6);
                    Line(vh, 10, -6, -9, -6); Line(vh, -9, -6, -9, 7);
                    for (int x = -5; x <= 5; x += 5) Line(vh, x, -3, x, 4);
                    Line(vh, -12, 3, -9, 3); Line(vh, -5, 7, -5, 11);
                    break;
                case CriticalKind.FireControl:
                    for (int i = 0; i < 16; i++)
                    {
                        float a = i * Mathf.PI / 8, b = (i + 1) * Mathf.PI / 8;
                        Line(vh, Mathf.Cos(a) * 8, Mathf.Sin(a) * 8, Mathf.Cos(b) * 8, Mathf.Sin(b) * 8);
                    }
                    Line(vh, -12, 0, -4, 0); Line(vh, 4, 0, 12, 0);
                    Line(vh, 0, -12, 0, -4); Line(vh, 0, 4, 0, 12);
                    break;
                case CriticalKind.Movement:
                    SegmentTrack.Quad(vh, -8, 1, -3, 9, color); SegmentTrack.Quad(vh, -7, -3, -3, -1, color);
                    SegmentTrack.Quad(vh, 2, -7, 7, 1, color); SegmentTrack.Quad(vh, 3, -11, 7, -9, color);
                    break;
                case CriticalKind.Weapon:
                    Line(vh, -8, -5, 4, 7); Line(vh, -4, -9, 8, 3);
                    Line(vh, 4, 7, 11, 10); Line(vh, 11, 10, 8, 3);
                    Line(vh, -8, -5, -4, -9); Line(vh, -8, -5, -10, 0); Line(vh, -4, -9, 1, -11);
                    break;
            }
        }

        private void Line(VertexHelper vh, float ax, float ay, float bx, float by)
        {
            var a = new Vector2(ax, ay);
            var b = new Vector2(bx, by);
            var direction = (b - a).normalized;
            var wing = new Vector2(-direction.y, direction.x) * 0.95f;
            SegmentTrack.Vertex(vh, a - wing, a + wing, b + wing, b - wing, color);
        }
    }
}
