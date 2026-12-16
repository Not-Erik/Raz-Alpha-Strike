using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ActionGlyph : MaskableGraphic
    {
        internal BattleAction Icon { get; set; }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            switch (Icon)
            {
                case BattleAction.Ground:
                    Line(mesh, -10, 0, 9, 0); Arrow(mesh, 9, 0); break;
                case BattleAction.Sprint:
                    Line(mesh, -10, 0, 2, 0); Arrow(mesh, 2, 0); Arrow(mesh, 11, 0); break;
                case BattleAction.Jump:
                    Line(mesh, -11, -5, -6, 3); Line(mesh, -6, 3, 0, 7);
                    Line(mesh, 0, 7, 6, 3); Line(mesh, 6, 3, 11, -5);
                    Line(mesh, 11, -5, 5, -4); Line(mesh, 11, -5, 10, 1); break;
                case BattleAction.Charge:
                    Line(mesh, -11, 0, 4, 0); Arrow(mesh, 4, 0); Line(mesh, 9, -7, 9, 7); break;
                case BattleAction.Dfa:
                    Line(mesh, -9, -3, -4, 6); Line(mesh, -4, 6, 5, 6); Line(mesh, 5, 6, 5, -7);
                    Line(mesh, 5, -7, 1, -3); Line(mesh, 5, -7, 9, -3); break;
                case BattleAction.Physical:
                    Line(mesh, -8, 7, 5, -6); Line(mesh, -2, -5, 5, 2); Line(mesh, 2, -6, 8, -12); break;
                case BattleAction.Hold:
                    Line(mesh, -4, -7, -4, 7); Line(mesh, 4, -7, 4, 7); break;
                case BattleAction.Attack:
                    Ring(mesh, 7, 0); Line(mesh, -11, 0, -4, 0); Line(mesh, 4, 0, 11, 0);
                    Line(mesh, 0, -11, 0, -4); Line(mesh, 0, 4, 0, 11); break;
                case BattleAction.Next:
                    Arrow(mesh, 4, 0); Arrow(mesh, 11, 0); break;
                case BattleAction.Skip:
                    Arrow(mesh, 4, 0); Line(mesh, 9, -6, 9, 6); break;
                case BattleAction.Pilot:
                    Ring(mesh, 4, 4);
                    Line(mesh, -8, -7, -6, -3); Line(mesh, -6, -3, 6, -3); Line(mesh, 6, -3, 8, -7);
                    Line(mesh, 8, -7, -8, -7); break;
            }
        }

        private void Arrow(VertexHelper mesh, float x, float y)
        {
            Line(mesh, x - 5, y - 5, x, y);
            Line(mesh, x, y, x - 5, y + 5);
        }

        private void Ring(VertexHelper mesh, float radius, float y)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6, b = (i + 1) * Mathf.PI / 6;
                Line(mesh, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius + y,
                    Mathf.Cos(b) * radius, Mathf.Sin(b) * radius + y);
            }
        }

        private void Line(VertexHelper mesh, float x0, float y0, float x1, float y1)
        {
            Vector2 center = rectTransform.rect.center;
            float scale = Icon == BattleAction.Pilot ?
                Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) / 18f : 1;
            var a = center + new Vector2(x0, y0) * scale;
            var b = center + new Vector2(x1, y1) * scale;
            var delta = (b - a).normalized;
            var side = new Vector2(-delta.y, delta.x) * 0.95f;
            SegmentTrack.Vertex(mesh, a - side, a + side, b + side, b - side, color);
        }
    }
}
