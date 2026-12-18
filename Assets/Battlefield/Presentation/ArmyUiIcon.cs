using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum ArmyGlyph { Pencil, Shuffle, Warning }

    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ArmyUiIcon : MaskableGraphic
    {
        private ArmyGlyph glyph;

        internal static Button Button(Transform parent, string name, string sprite, Action click, Color? ink = null)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            var icon = HudWidgets.Lucide(button.transform, sprite);
            icon.color = ink ?? HudWidgets.Ink;
            icon.rectTransform.sizeDelta = Vector2.one * 16;
            return button;
        }

        internal static Button Button(Transform parent, string name, ArmyGlyph glyph, Action click, Color? ink = null)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            Add(button.transform, glyph, ink ?? HudWidgets.Ink);
            return button;
        }

        internal static ArmyUiIcon Add(Transform parent, ArmyGlyph glyph, Color color)
        {
            var rect = HudWidgets.Rect(parent, "Icon");
            HudWidgets.Anchor(rect, 0.5f, 0.5f);
            rect.sizeDelta = Vector2.one * 16;
            var image = rect.gameObject.AddComponent<ArmyUiIcon>();
            image.glyph = glyph;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (glyph == ArmyGlyph.Pencil)
            {
                Line(-6, -6, -5, -2);
                Line(-5, -2, 3, 6);
                Line(3, 6, 6, 3);
                Line(6, 3, -2, -5);
                Line(-2, -5, -6, -6);
                Line(1, 4, 4, 1);
            }
            else if (glyph == ArmyGlyph.Shuffle)
            {
                Line(-7, -4, -4, -4);
                Line(-4, -4, 4, 4);
                Line(4, 4, 6, 4);
                Line(4, 6, 6, 4);
                Line(6, 4, 4, 2);
                Line(-7, 4, -4, 4);
                Line(-4, 4, -1, 1);
                Line(1, -1, 4, -4);
                Line(4, -4, 6, -4);
                Line(4, -2, 6, -4);
                Line(6, -4, 4, -6);
            }
            else
            {
                Line(-7, -5, 0, 7);
                Line(0, 7, 7, -5);
                Line(7, -5, -7, -5);
                Line(0, 3, 0, 0);
                Line(0, -2, 0, -2.6f);
            }

            void Line(float x0, float y0, float x1, float y1)
            {
                var a = new Vector2(x0, y0);
                var b = new Vector2(x1, y1);
                var edge = b - a;
                var normal = new Vector2(-edge.y, edge.x).normalized * .68f;
                int first = mesh.currentVertCount;
                mesh.AddVert(a - normal, color, Vector2.zero);
                mesh.AddVert(a + normal, color, Vector2.zero);
                mesh.AddVert(b + normal, color, Vector2.zero);
                mesh.AddVert(b - normal, color, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }
    }
}
