using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPaintSurface
    {
        internal const int Size = 512;
        internal const int PixelCount = Size * Size;
        private const int Empty = -1;
        private const int Ambiguous = -2;
        private readonly Vector3[] vertices;
        private readonly Vector2[] pixels;
        private readonly int[] triangles;
        private readonly Vector3[] normals;
        private readonly int[] neighbors;
        private readonly int[] islands;
        private readonly int[] visits;
        private int visit;
        internal readonly int[] Owners = new int[PixelCount];
        internal readonly int[] Padding = new int[PixelCount];

        internal int TriangleCount => triangles.Length / 3;

        internal MechPaintSurface(Mesh mesh)
        {
            vertices = mesh.vertices;
            triangles = mesh.triangles;
            pixels = mesh.uv;
            if (pixels.Length != vertices.Length) throw new ArgumentException("The painting mesh needs UV0.");
            for (int i = 0; i < pixels.Length; i++) pixels[i] *= Size;
            normals = new Vector3[TriangleCount];
            neighbors = new int[triangles.Length];
            islands = new int[TriangleCount];
            visits = new int[TriangleCount];
            BuildTopology();
            BuildAtlas();
        }

        private void BuildTopology()
        {
            Array.Fill(neighbors, Empty);
            var positions = new Dictionary<Vector3, int>();
            var weld = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!positions.TryGetValue(vertices[i], out int id))
                    positions.Add(vertices[i], id = positions.Count);
                weld[i] = id;
            }
            var first = new Dictionary<(int, int), int>();
            var seenTwice = new HashSet<(int, int)>();
            var matches = new int[triangles.Length];
            Array.Fill(matches, Empty);
            for (int face = 0; face < TriangleCount; face++)
            {
                islands[face] = face;
                int at = face * 3;
                Vector3 a = vertices[triangles[at]];
                Vector3 normal = Vector3.Cross(vertices[triangles[at + 1]] - a, vertices[triangles[at + 2]] - a);
                float length = normal.magnitude;
                if (length <= 1e-15f) continue;
                normals[face] = normal / length;
                for (int slot = at; slot < at + 3; slot++)
                {
                    int start = weld[triangles[slot]];
                    int end = weld[triangles[Next(slot)]];
                    var key = start < end ? (start, end) : (end, start);
                    if (!first.TryGetValue(key, out int previous))
                    {
                        first.Add(key, slot);
                    }
                    else if (seenTwice.Add(key))
                    {
                        // Two oppositely directed uses are required. Keep coincident, ambiguous
                        // and nonmanifold edges closed to the flood fill.
                        if (weld[triangles[previous]] == end)
                        {
                            matches[previous] = slot;
                            matches[slot] = previous;
                        }
                    }
                    else if (matches[previous] >= 0)
                    {
                        matches[matches[previous]] = Empty;
                        matches[previous] = Empty;
                    }
                }
            }
            for (int slot = 0; slot < matches.Length; slot++)
            {
                int other = matches[slot];
                if (other < 0) continue;
                neighbors[slot] = other / 3;
                if (slot < other &&
                    (pixels[triangles[slot]] - pixels[triangles[Next(other)]]).sqrMagnitude < 1e-7f &&
                    (pixels[triangles[Next(slot)]] - pixels[triangles[other]]).sqrMagnitude < 1e-7f)
                    islands[Root(other / 3)] = Root(slot / 3);
            }
            for (int face = 0; face < TriangleCount; face++) islands[face] = Root(face);

            int Root(int face)
            {
                while (islands[face] != face)
                {
                    islands[face] = islands[islands[face]];
                    face = islands[face];
                }
                return face;
            }
        }

        internal int Pick(Vector3 origin, Vector3 direction)
        {
            // A click traverses the exact render index buffer. No cooked collider can
            // reorder, clean or weld triangles, and no work is done while orbiting.
            int chosen = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 edge1 = vertices[triangles[i + 1]] - a;
                Vector3 edge2 = vertices[triangles[i + 2]] - a;
                Vector3 p = Vector3.Cross(direction, edge2);
                float det = Vector3.Dot(edge1, p);
                if (det <= 1e-15f) continue;
                Vector3 offset = origin - a;
                float u = Vector3.Dot(offset, p) / det;
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(offset, edge1);
                float v = Vector3.Dot(direction, q) / det;
                if (v < 0 || u + v > 1) continue;
                float distance = Vector3.Dot(edge2, q) / det;
                if (distance <= 0 || distance >= nearest) continue;
                nearest = distance;
                chosen = i / 3;
            }
            return chosen;
        }

        internal List<int> Connected(int seed, float tolerance)
        {
            var result = new List<int>();
            CollectConnected(seed, tolerance, result);
            return result;
        }

        internal MechSurfaceBrush CreateBrush() => new(vertices, triangles);

        internal HashSet<int> ConnectedUnion(List<int> seeds, float tolerance)
        {
            var result = new HashSet<int>();
            var sameNormal = new Dictionary<Vector3, HashSet<int>>();
            foreach (int seed in seeds)
            {
                Vector3 normal = normals[seed];
                if (!sameNormal.TryAdd(normal, null) && sameNormal[normal] == null)
                    sameNormal[normal] = new HashSet<int>();
            }
            var connected = new List<int>();
            foreach (int seed in seeds)
            {
                var found = sameNormal[normals[seed]];
                if (found?.Contains(seed) == true) continue;
                CollectConnected(seed, tolerance, connected);
                found?.UnionWith(connected);
                result.UnionWith(connected);
            }
            return result;
        }

        private void CollectConnected(int seed, float tolerance, List<int> result)
        {
            result.Clear();
            result.Add(seed);
            int mark = ++visit;
            visits[seed] = mark;
            float limit = Mathf.Cos(Mathf.Clamp(tolerance, 0, 90) * Mathf.Deg2Rad) - 1e-6f;
            for (int pending = 0; pending < result.Count; pending++)
            {
                int face = result[pending];
                for (int slot = face * 3; slot < face * 3 + 3; slot++)
                {
                    int other = neighbors[slot];
                    if (other < 0 || visits[other] == mark || Vector3.Dot(normals[face], normals[other]) < limit ||
                        Vector3.Dot(normals[seed], normals[other]) < limit) continue;
                    visits[other] = mark;
                    result.Add(other);
                }
            }
        }

        internal void OutlineVertices(int face, List<Vector3> destination)
        {
            for (int i = face * 3; i < face * 3 + 3; i++) destination.Add(vertices[triangles[i]]);
        }

        internal IEnumerable<int> Texels(int face)
        {
            bool covered = false;
            foreach (int pixel in Raster(face))
            {
                covered = true;
                if (Owners[pixel] == islands[face]) yield return pixel;
            }
            if (!covered)
            {
                int center = CenterPixel(face);
                if (Owners[center] == islands[face]) yield return center;
            }
        }

        private void BuildAtlas()
        {
            Array.Fill(Owners, Empty);
            Array.Fill(Padding, Empty);
            var tiny = new List<int>();
            for (int face = 0; face < TriangleCount; face++)
            {
                bool covered = false;
                foreach (int pixel in Raster(face))
                {
                    covered = true;
                    Owners[pixel] = Owners[pixel] == Empty || Owners[pixel] == islands[face] ? islands[face] : Ambiguous;
                }
                if (!covered && normals[face].sqrMagnitude > 0) tiny.Add(face);
            }
            // Represent sub-texel islands when no other island already owns the sample.
            foreach (int face in tiny)
            {
                int sample = CenterPixel(face);
                if (Owners[sample] == Empty) Owners[sample] = islands[face];
            }
            for (int pixel = 0; pixel < PixelCount; pixel++)
            {
                if (Owners[pixel] != Empty) continue;
                int best = Empty;
                int distance = 3;
                int island = Empty;
                bool contested = false;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int candidate = Offset(pixel, dx, dy);
                        int square = dx * dx + dy * dy;
                        if (candidate < 0 || Owners[candidate] == Empty) continue;
                        if (Owners[candidate] == Ambiguous || (island >= 0 && Owners[candidate] != island))
                        {
                            contested = true;
                            continue;
                        }
                        island = Owners[candidate];
                        if (square < distance)
                        {
                            best = candidate;
                            distance = square;
                        }
                    }
                if (!contested) Padding[pixel] = best;
            }
        }

        private IEnumerable<int> Raster(int face)
        {
            int at = face * 3;
            Vector2 a = pixels[triangles[at]], b = pixels[triangles[at + 1]], c = pixels[triangles[at + 2]];
            float area = Cross(b - a, c - a);
            if (Mathf.Abs(area) < 1e-9f) yield break;
            if (area < 0) (b, c) = (c, b);
            int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - .5f));
            int x1 = Mathf.Min(Size - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - .5f));
            int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - .5f));
            int y1 = Mathf.Min(Size - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - .5f));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var sample = new Vector2(x + .5f, y + .5f);
                    if (Cross(b - a, sample - a) >= 0 && Cross(c - b, sample - b) >= 0 &&
                        Cross(a - c, sample - c) >= 0) yield return y * Size + x;
                }
        }

        private int CenterPixel(int face)
        {
            int at = face * 3;
            Vector2 p = (pixels[triangles[at]] + pixels[triangles[at + 1]] + pixels[triangles[at + 2]]) / 3;
            return Mathf.Clamp((int)p.y, 0, Size - 1) * Size + Mathf.Clamp((int)p.x, 0, Size - 1);
        }

        internal static int Offset(int pixel, int dx, int dy)
        {
            int x = pixel % Size + dx, y = pixel / Size + dy;
            return (uint)x < Size && (uint)y < Size ? y * Size + x : -1;
        }

        private static int Next(int slot) => slot % 3 == 2 ? slot - 2 : slot + 1;
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
