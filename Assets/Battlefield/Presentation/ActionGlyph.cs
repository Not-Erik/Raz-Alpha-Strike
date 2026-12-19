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
                case BattleAction.Menu:
                    Line(mesh, -8, 5, 8, 5); Line(mesh, -8, 0, 8, 0); Line(mesh, -8, -5, 8, -5); break;
                case BattleAction.EndPhase:
                    Line(mesh, -8, -9, -8, 9); Line(mesh, -8, 8, 8, 8);
                    Line(mesh, 8, 8, 5, 3); Line(mesh, 5, 3, 8, -1); Line(mesh, 8, -1, -8, -1); break;
                case BattleAction.Jump:
                    Line(mesh, -11, -5, -6, 3); Line(mesh, -6, 3, 0, 7);
                    Line(mesh, 0, 7, 6, 3); Line(mesh, 6, 3, 11, -5);
                    Line(mesh, 11, -5, 5, -4); Line(mesh, 11, -5, 10, 1); break;
                case BattleAction.Hold:
                    Line(mesh, -4, -7, -4, 7); Line(mesh, 4, -7, 4, 7); break;
                case BattleAction.HullDown:
                    Line(mesh, -9, 0, 9, 0); Line(mesh, -7, -6, 7, -6);
                    Line(mesh, -6, 0, -3, 6); Line(mesh, -3, 6, 3, 6); Line(mesh, 3, 6, 6, 0); break;
                case BattleAction.HitTheDeck:
                    Line(mesh, 0, 9, 0, -4); Line(mesh, -4, 0, 0, -4); Line(mesh, 0, -4, 4, 0);
                    Line(mesh, -8, -8, 8, -8); break;
                case BattleAction.DigIn:
                    Line(mesh, -9, 5, -6, 5); Line(mesh, -6, 5, -4, -5); Line(mesh, -4, -5, 4, -5);
                    Line(mesh, 4, -5, 6, 5); Line(mesh, 6, 5, 9, 5); break;
                case BattleAction.Elevation:
                    Line(mesh, 0, -9, 0, 9);
                    Line(mesh, -5, 4, 0, 9); Line(mesh, 0, 9, 5, 4);
                    Line(mesh, -5, -4, 0, -9); Line(mesh, 0, -9, 5, -4); break;
                case BattleAction.Load:
                    Line(mesh, 10, -8, 10, 8); Line(mesh, -10, 0, 5, 0); Arrow(mesh, 5, 0); break;
                case BattleAction.Withdraw:
                case BattleAction.Unload:
                    Line(mesh, -10, -8, -10, 8); Line(mesh, -5, 0, 10, 0); Arrow(mesh, 10, 0); break;
                case BattleAction.Attack:
                    Ring(mesh, 7, 0); Line(mesh, -11, 0, -4, 0); Line(mesh, 4, 0, 11, 0);
                    Line(mesh, 0, -11, 0, -4); Line(mesh, 0, 4, 0, 11); break;
                case BattleAction.MissionScan:
                    Ring(mesh, 8, 0); Ring(mesh, 4, 0); Line(mesh, 0, 0, 8, 6); break;
                case BattleAction.MissionCapture:
                    Line(mesh, -8, -8, -8, 8); Line(mesh, 8, -8, 8, 8);
                    Line(mesh, -8, 8, 8, 8); Line(mesh, -8, -8, 8, -8);
                    Line(mesh, -2, -6, -2, 6); Line(mesh, 3, -6, 3, 6); break;
                case BattleAction.Next:
                    Arrow(mesh, 4, 0); Arrow(mesh, 11, 0); break;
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
