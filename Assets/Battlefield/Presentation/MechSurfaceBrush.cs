using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    // The preview is orthographic, so triangle depth is affine in screen space.
    // Test the continuous footprint and subtract nearer geometry, including subpixel fragments.
    internal sealed class MechSurfaceBrush
    {
        private const int Tile = 24;
        private const float DepthEpsilon = 1e-7f;
        private readonly Vector3[] vertices;
        private readonly int[] indices;
        private readonly Vector3[] projected;
        private readonly Face[] faces;
        private readonly int[] queryMarks;
        private readonly Dictionary<(int, int), List<int>> tiles = new();
        private readonly List<int> candidates = new();
        private readonly List<int> occluders = new();
        private readonly Stack<List<Vector2>> pool = new();
        private readonly List<List<Vector2>> fragments = new();
        private readonly List<List<Vector2>> scratch = new();
        private readonly Plane[] cutters = new Plane[4];
        private Matrix4x4 lastProjection;
        private Matrix4x4 lastView;
        private Rect viewport;
        private float near;
        private float far;
        private int stamp;

        private readonly struct Plane
        {
            private readonly Vector2 normal;
            private readonly Vector2 origin;
            private readonly float offset;

            internal Plane(Vector2 normal, Vector2 origin, float offset = 0) =>
                (this.normal, this.origin, this.offset) = (normal, origin, offset);

            internal float At(Vector2 point) => Vector2.Dot(normal, point - origin) + offset;
            internal static Plane Edge(Vector2 a, Vector2 b) => new(new Vector2(a.y - b.y, b.x - a.x), a);
        }

        private readonly struct Face
        {
            internal readonly Vector2 A, B, C, Slope;
            internal readonly Rect Bounds;
            private readonly float depth;

            internal Face(Vector3 a, Vector3 b, Vector3 c, float signedArea)
            {
                A = a;
                B = c;
                C = b;
                depth = a.z;
                Vector2 ab = B - A, ac = C - A;
                Slope = new Vector2((c.z - a.z) * ac.y - (b.z - a.z) * ab.y,
                    ab.x * (b.z - a.z) - ac.x * (c.z - a.z)) / -signedArea;
                Bounds = Rect.MinMaxRect(Mathf.Min(A.x, Mathf.Min(B.x, C.x)), Mathf.Min(A.y, Mathf.Min(B.y, C.y)),
                    Mathf.Max(A.x, Mathf.Max(B.x, C.x)), Mathf.Max(A.y, Mathf.Max(B.y, C.y)));
            }

            internal float Depth(Vector2 p) => depth + Vector2.Dot(Slope, p - A);

            internal bool Contains(Vector2 p) => Cross(B - A, p - A) >= 0 &&
                Cross(C - B, p - B) >= 0 && Cross(A - C, p - C) >= 0;
        }

        internal MechSurfaceBrush(Vector3[] vertices, int[] indices)
        {
            this.vertices = vertices;
            this.indices = indices;
            projected = new Vector3[vertices.Length];
            faces = new Face[indices.Length / 3];
            queryMarks = new int[faces.Length];
        }

        internal bool Update(Camera camera, Matrix4x4 localToWorld)
        {
            Matrix4x4 view = camera.worldToCameraMatrix * localToWorld;
            Matrix4x4 projection = camera.projectionMatrix * view;
            Rect bounds = camera.pixelRect;
            if (projection.Equals(lastProjection) && view.Equals(lastView) && bounds.Equals(viewport) &&
                near == camera.nearClipPlane && far == camera.farClipPlane) return false;

            lastProjection = projection;
            lastView = view;
            near = camera.nearClipPlane;
            far = camera.farClipPlane;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 clip = projection.MultiplyPoint3x4(vertices[i]);
                projected[i] = new Vector3(bounds.center.x + clip.x * bounds.width * .5f,
                    bounds.center.y + clip.y * bounds.height * .5f, -view.MultiplyPoint3x4(vertices[i]).z);
            }
            Index(projected, bounds, near, far);
            return true;
        }

        internal void Index(Vector3[] screen, Rect bounds, float nearClip, float farClip)
        {
            viewport = bounds;
            tiles.Clear();
            for (int face = 0; face < faces.Length; face++)
            {
                int at = face * 3;
                Vector3 a = screen[indices[at]], b = screen[indices[at + 1]], c = screen[indices[at + 2]];
                float area = Cross(b - a, c - a);
                // The opaque preview renders clockwise faces only. In this scene the
                // camera orbits at a fixed distance and all models fit between its clip planes.
                if (area >= -1e-10f || a.z < nearClip || b.z < nearClip || c.z < nearClip ||
                    a.z > farClip || b.z > farClip || c.z > farClip) continue;
                var triangle = new Face(a, b, c, area);
                if (!triangle.Bounds.Overlaps(viewport)) continue;
                faces[face] = triangle;
                Rect clipped = Intersection(triangle.Bounds, viewport);
                for (int y = Cell(clipped.yMin); y <= Cell(clipped.yMax); y++)
                    for (int x = Cell(clipped.xMin); x <= Cell(clipped.xMax); x++)
                    {
                        if (!tiles.TryGetValue((x, y), out var items)) tiles.Add((x, y), items = new List<int>());
                        items.Add(face);
                    }
            }
        }

        internal void Intersect(Vector2 start, Vector2 end, float radius, List<int> result)
        {
            result.Clear();
            Rect brush = Intersection(Rect.MinMaxRect(Mathf.Min(start.x, end.x) - radius,
                Mathf.Min(start.y, end.y) - radius, Mathf.Max(start.x, end.x) + radius,
                Mathf.Max(start.y, end.y) + radius), viewport);
            if (brush.width < 0 || brush.height < 0) return;
            Collect(brush, candidates);
            float squared = radius * radius;
            foreach (int index in candidates)
            {
                var face = faces[index];
                var poly = Rent();
                poly.Add(face.A);
                poly.Add(face.B);
                poly.Add(face.C);
                if (Touches(poly, start, end, squared) && Visible(index, poly, brush, start, end, squared))
                    result.Add(index);
                Return(poly);
            }
        }

        private bool Visible(int index, List<Vector2> triangle, Rect brush, Vector2 start, Vector2 end, float squared)
        {
            Face target = faces[index];
            var clipped = Rent();
            clipped.AddRange(triangle);
            if (!viewport.Contains(target.Bounds.min) || !viewport.Contains(target.Bounds.max)) CutViewport(ref clipped);
            if (!HasArea(clipped) || !Touches(clipped, start, end, squared))
            {
                Return(clipped);
                return false;
            }
            Collect(Intersection(target.Bounds, brush), occluders);
            // A proven visible point is sufficient. An occluded point proves nothing
            // about the rest of the footprint, so still subtract the occluders below.
            Vector2 center = default;
            foreach (var vertex in clipped) center += vertex;
            center /= clipped.Count;
            if (Distance(center, start, end) <= squared && PointVisible(index, center))
            {
                Return(clipped);
                return true;
            }
            fragments.Add(clipped);
            foreach (int otherIndex in occluders)
            {
                if (otherIndex == index) continue;
                Face other = faces[otherIndex];
                float offset = target.Depth(target.A) - other.Depth(target.A) +
                    (otherIndex < index ? DepthEpsilon : -DepthEpsilon);
                var nearer = new Plane(target.Slope - other.Slope, target.A, offset);
                if (nearer.At(target.A) <= 0 && nearer.At(target.B) <= 0 && nearer.At(target.C) <= 0) continue;

                cutters[0] = Plane.Edge(other.A, other.B);
                cutters[1] = Plane.Edge(other.B, other.C);
                cutters[2] = Plane.Edge(other.C, other.A);
                cutters[3] = nearer;
                foreach (var original in fragments)
                {
                    // Partition the fragment around the occluder's convex, nearer region.
                    int firstOutside = scratch.Count;
                    var inside = original;
                    foreach (var cutter in cutters)
                    {
                        var outside = Clip(inside, cutter, false);
                        var next = Clip(inside, cutter, true);
                        if (inside != original) Return(inside);
                        inside = next;
                        if (HasArea(outside) && Touches(outside, start, end, squared)) scratch.Add(outside);
                        else Return(outside);
                        if (!HasArea(inside)) break;
                    }
                    if (!HasArea(inside))
                    {
                        // There was no positive-area overlap. Retain the original fragment.
                        for (int i = scratch.Count - 1; i >= firstOutside; i--)
                        {
                            Return(scratch[i]);
                            scratch.RemoveAt(i);
                        }
                        scratch.Add(original);
                    }
                    else Return(original);
                    Return(inside);
                }
                fragments.Clear();
                if (scratch.Count == 0) return false;
                fragments.AddRange(scratch);
                scratch.Clear();
            }
            foreach (var fragment in fragments) Return(fragment);
            fragments.Clear();
            return true;
        }

        private bool PointVisible(int index, Vector2 point)
        {
            float depth = faces[index].Depth(point);
            foreach (int otherIndex in occluders)
            {
                if (otherIndex == index) continue;
                Face other = faces[otherIndex];
                float offset = otherIndex < index ? DepthEpsilon : -DepthEpsilon;
                if (depth - other.Depth(point) + offset > 0 && other.Contains(point)) return false;
            }
            return true;
        }

        private void CutViewport(ref List<Vector2> poly)
        {
            Cut(ref poly, new Plane(Vector2.right, viewport.min));
            Cut(ref poly, new Plane(Vector2.left, viewport.max));
            Cut(ref poly, new Plane(Vector2.up, viewport.min));
            Cut(ref poly, new Plane(Vector2.down, viewport.max));
        }

        private void Cut(ref List<Vector2> poly, Plane plane)
        {
            var clipped = Clip(poly, plane, true);
            Return(poly);
            poly = clipped;
        }

        private List<Vector2> Clip(List<Vector2> input, Plane plane, bool positive)
        {
            var result = Rent();
            if (input.Count == 0) return result;
            float sign = positive ? 1 : -1;
            Vector2 previous = input[^1];
            float before = plane.At(previous) * sign;
            foreach (var vertex in input)
            {
                float after = plane.At(vertex) * sign;
                if ((before >= 0) != (after >= 0))
                    result.Add(previous + (vertex - previous) * (before / (before - after)));
                if (after >= 0) result.Add(vertex);
                previous = vertex;
                before = after;
            }
            return result;
        }

        private void Collect(Rect bounds, List<int> result)
        {
            result.Clear();
            int mark = ++stamp;
            for (int y = Cell(bounds.yMin); y <= Cell(bounds.yMax); y++)
                for (int x = Cell(bounds.xMin); x <= Cell(bounds.xMax); x++)
                    if (tiles.TryGetValue((x, y), out var items))
                        foreach (int index in items)
                        {
                            if (queryMarks[index] == mark) continue;
                            queryMarks[index] = mark;
                            Rect face = faces[index].Bounds;
                            if (face.xMin <= bounds.xMax && face.xMax >= bounds.xMin &&
                                face.yMin <= bounds.yMax && face.yMax >= bounds.yMin) result.Add(index);
                        }
        }

        private static bool Touches(List<Vector2> poly, Vector2 start, Vector2 end, float squared)
        {
            bool inside = true;
            Vector2 from = poly[^1];
            foreach (var to in poly)
            {
                Vector2 edge = to - from;
                inside &= Cross(edge, start - from) >= 0;
                if (Distance(start, from, to) <= squared || Distance(end, from, to) <= squared ||
                    Distance(from, start, end) <= squared || Crosses(start, end, from, to)) return true;
                from = to;
            }
            return inside;
        }

        private static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
            Cross(b - a, c - a) * Cross(b - a, d - a) < 0 &&
            Cross(d - c, a - c) * Cross(d - c, b - c) < 0;

        private static float Distance(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 segment = b - a;
            float length = segment.sqrMagnitude;
            float along = length > 0 ? Mathf.Clamp01(Vector2.Dot(point - a, segment) / length) : 0;
            return (point - a - along * segment).sqrMagnitude;
        }

        private static bool HasArea(List<Vector2> poly)
        {
            for (int i = 2; i < poly.Count; i++)
                if (Cross(poly[i - 1] - poly[0], poly[i] - poly[0]) > 1e-10f) return true;
            return false;
        }

        private List<Vector2> Rent() => pool.Count > 0 ? pool.Pop() : new List<Vector2>(8);
        private void Return(List<Vector2> poly) { poly.Clear(); pool.Push(poly); }
        private static int Cell(float pixel) => Mathf.FloorToInt(pixel / Tile);
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        private static Rect Intersection(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Max(a.xMin, b.xMin),
            Mathf.Max(a.yMin, b.yMin), Mathf.Min(a.xMax, b.xMax), Mathf.Min(a.yMax, b.yMax));
    }
}
