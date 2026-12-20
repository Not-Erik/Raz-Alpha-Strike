using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StrategicMapGeometry : MaskableGraphic
    {
        private static readonly Vector2[] Corners = BuildCorners();
        private List<Cell> cells;
        private StrategicSnapshot snapshot;
        private bool borders;
        private List<Segment> lines;
        private List<Marker> markers;
        internal readonly struct Cell
        {
            internal readonly (int Q, int R) Position;
            internal readonly Color32 Color, BorderColor;
            internal readonly string Group;
            internal Cell((int, int) position, Color32 paint, Color32 borderColor, string group) =>
                (Position, Color, BorderColor, Group) = (position, paint, borderColor, group);
        }
        internal readonly struct Segment
        {
            internal readonly Vector2 Start, End;
            internal readonly Color32 Color;
            internal readonly float Width;
            internal Segment(Vector2 start, Vector2 end, Color32 color, float width) =>
                (Start, End, Color, Width) = (start, end, color, width);
        }
        internal readonly struct Marker
        {
            internal readonly Vector2 Point;
            internal readonly Color32 Color;
            internal readonly float Size;
            internal readonly bool Outline, Star;
            internal Marker(Vector2 point, Color32 color, float size, bool outline = false, bool star = false) =>
                (Point, Color, Size, Outline, Star) = (point, color, size, outline, star);
        }

        internal void Configure(List<Cell> values, StrategicSnapshot state, bool showBorders)
        {
            raycastTarget = false;
            (cells, snapshot, borders) = (values, state, showBorders);
            SetVerticesDirty();
        }

        internal void Draw(List<Segment> segments, List<Marker> points)
        {
            raycastTarget = false;
            (lines, markers) = (segments, points);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var origin = rectTransform.anchoredPosition;
            if (cells != null)
                foreach (var cell in cells)
                {
                    var center = Center(cell.Position.Q, cell.Position.R) - origin;
                    if (cell.Color.a > 0) Hex(mesh, center, cell.Color);
                    if (borders)
                        for (var i = 0; i < 6; i++)
                        {
                            var direction = StrategicHex.Directions[i];
                            var next = (cell.Position.Q + direction.Q, cell.Position.R + direction.R);
                            if (!string.IsNullOrEmpty(cell.Group) && (!snapshot.Territory.TryGetValue(next, out var neighbor) ||
                                neighbor.Key != cell.Group))
                            {
                                var shade = (Color)cell.BorderColor;
                                var edge = Color.Lerp(shade, HudWidgets.Ink, .32f);
                                AddLine(mesh, center + Corners[i], center + Corners[(i + 1) % 6], edge, .12f);
                            }
                        }
                }
            if (lines != null)
                foreach (var line in lines) AddLine(mesh, line.Start, line.End, line.Color, line.Width);
            if (markers == null) return;
            foreach (var marker in markers)
            {
                var x = Vector2.right * marker.Size;
                var y = Vector2.up * marker.Size;
                if (marker.Star)
                {
                    AddLine(mesh, marker.Point - x, marker.Point + x, marker.Color, marker.Size * .38f);
                    AddLine(mesh, marker.Point - y, marker.Point + y, marker.Color, marker.Size * .38f);
                }
                else if (marker.Outline)
                {
                    for (var i = 0; i < 6; i++)
                        AddLine(mesh, marker.Point + Corners[i] * marker.Size, marker.Point + Corners[(i + 1) % 6] * marker.Size,
                            marker.Color, marker.Size * .1f);
                }
                else Quad(mesh, marker.Point - y, marker.Point + x, marker.Point + y, marker.Point - x, marker.Color);
            }
        }

        private static void Hex(VertexHelper mesh, Vector2 center, Color32 shade)
        {
            var offset = mesh.currentVertCount;
            mesh.AddVert(center, shade, Vector2.zero);
            foreach (var corner in Corners) mesh.AddVert(center + corner, shade, Vector2.zero);
            for (var i = 0; i < 6; i++) mesh.AddTriangle(offset, offset + 1 + i, offset + 1 + (i + 1) % 6);
        }

        private static void AddLine(VertexHelper mesh, Vector2 a, Vector2 b, Color32 shade, float width)
        {
            var direction = b - a;
            var normal = new Vector2(-direction.y, direction.x).normalized * (width * .5f);
            Quad(mesh, a - normal, b - normal, b + normal, a + normal, shade);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 shade)
        {
            var offset = mesh.currentVertCount;
            mesh.AddVert(a, shade, Vector2.zero);
            mesh.AddVert(b, shade, Vector2.zero);
            mesh.AddVert(c, shade, Vector2.zero);
            mesh.AddVert(d, shade, Vector2.zero);
            mesh.AddTriangle(offset, offset + 1, offset + 2);
            mesh.AddTriangle(offset, offset + 2, offset + 3);
        }

        internal static Vector2 Center(int q, int r)
        {
            var (x, y) = StrategicHex.Center(q, r);
            return new Vector2((float)x, (float)y);
        }

        private static Vector2[] BuildCorners()
        {
            var corners = new Vector2[6];
            for (var i = 0; i < corners.Length; i++)
            {
                var angle = i * Mathf.PI / 3;
                corners[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (float)(StrategicHex.Pitch / StrategicHex.RootThree);
            }
            return corners;
        }
    }
}
