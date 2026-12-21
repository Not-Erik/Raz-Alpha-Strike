using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPaintSurface
    {
        internal const int Size = 512;
        internal int Resolution { get; }
        private const int Empty = -1;
        private const int GutterRadius = 2;
        private readonly Vector3[] vertices;
        private readonly Vector2[] pixels;
        private readonly int[] triangles;
        private readonly Vector3[] normals;
        private readonly int[] neighbors;
        private readonly int[] islands;
        private readonly int[] visits;
        private int visit;
        private readonly int[] texelStarts;
        private readonly int[] faceTexels;
        internal readonly int[] Owners;
        internal readonly int[] Padding;

        internal int TriangleCount => triangles.Length / 3;
        internal int AdjacentFace(int face, int edge) => neighbors[3 * face + edge];

        internal MechPaintSurface(Mesh mesh, int resolution = Size)
        {
            Resolution = resolution;
            Owners = new int[resolution * resolution];
            Padding = new int[Owners.Length];
            vertices = mesh.vertices;
            triangles = mesh.triangles;
            pixels = mesh.uv;
            if (pixels.Length != vertices.Length) throw new ArgumentException("The painting mesh needs UV0.");
            for (int i = 0; i < pixels.Length; i++) pixels[i] *= Resolution;
            normals = new Vector3[TriangleCount];
            neighbors = new int[triangles.Length];
            islands = new int[TriangleCount];
            visits = new int[TriangleCount];
            BuildTopology();
            (texelStarts, faceTexels) = BuildAtlas();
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

        internal ReadOnlySpan<int> TexelSpan(int face) =>
            faceTexels.AsSpan(texelStarts[face], texelStarts[face + 1] - texelStarts[face]);

        internal IEnumerable<int> Texels(int face)
        {
            for (int i = texelStarts[face]; i < texelStarts[face + 1]; i++) yield return faceTexels[i];
        }

        private (int[] Starts, int[] Texels) BuildAtlas()
        {
            Array.Fill(Owners, Empty);
            Array.Fill(Padding, Empty);
            var faces = new int[Owners.Length];
            Array.Fill(faces, Empty);
            var coverage = new float[Owners.Length];
            var strongestSamples = new int[TriangleCount];
            Array.Fill(strongestSamples, Empty);
            for (int face = 0; face < TriangleCount; face++)
            {
                int at = face * 3;
                Vector2 a = pixels[triangles[at]], b = pixels[triangles[at + 1]], c = pixels[triangles[at + 2]];
                if (normals[face].sqrMagnitude == 0 || Mathf.Abs(Cross(b - a, c - a)) < 1e-10f) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
                int x1 = Mathf.Min(Resolution - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))) - 1);
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
                int y1 = Mathf.Min(Resolution - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))) - 1);
                float strongestArea = 0;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var origin = new Vector2(x, y);
                        float area = Coverage(a - origin, b - origin, c - origin);
                        int pixel = y * Resolution + x;
                        if (area > strongestArea)
                        {
                            strongestArea = area;
                            strongestSamples[face] = pixel;
                        }
                        // Single-channel ID maps can store one owner. Use the face with
                        // greatest coverage and keep mesh index order to break exact ties.
                        if (area <= coverage[pixel]) continue;
                        coverage[pixel] = area;
                        faces[pixel] = face;
                        Owners[pixel] = islands[face];
                    }
            }

            var starts = new int[TriangleCount + 1];
            foreach (int face in faces)
                if (face >= 0) starts[face + 1]++;
            for (int face = 0; face < TriangleCount; face++)
            {
                // A sub-texel face may have to share a sample with a neighbor on its
                // own chart. Never assign it a sample that belongs to a separate seam.
                int sample = strongestSamples[face];
                if (starts[face + 1] > 0 || sample < 0 || Owners[sample] != islands[face])
                    strongestSamples[face] = Empty;
                else starts[face + 1]++;
            }
            for (int i = 1; i < starts.Length; i++) starts[i] += starts[i - 1];
            var cursors = (int[])starts.Clone();
            var texels = new int[starts[^1]];
            for (int pixel = 0; pixel < Owners.Length; pixel++)
            {
                int face = faces[pixel];
                if (face >= 0) texels[cursors[face]++] = pixel;
                else Padding[pixel] = NearestCoveredPixel(pixel, coverage);
            }
            for (int face = 0; face < TriangleCount; face++)
                if (strongestSamples[face] >= 0) texels[cursors[face]] = strongestSamples[face];
            return (starts, texels);
        }

        private int NearestCoveredPixel(int pixel, float[] coverage)
        {
            int closest = Empty;
            int bestDistance = GutterRadius * GutterRadius + 1;
            for (int dy = -GutterRadius; dy <= GutterRadius; dy++)
                for (int dx = -GutterRadius; dx <= GutterRadius; dx++)
                {
                    int distance = dx * dx + dy * dy;
                    if (distance > bestDistance || distance > GutterRadius * GutterRadius) continue;
                    int candidate = Offset(pixel, dx, dy);
                    if (candidate < 0 || Owners[candidate] < 0) continue;
                    if (distance == bestDistance && coverage[candidate] <= coverage[closest]) continue;
                    closest = candidate;
                    bestDistance = distance;
                }
            return closest;
        }

        private static float Coverage(Vector2 a, Vector2 b, Vector2 c)
        {
            Span<Vector2> input = stackalloc Vector2[8];
            Span<Vector2> output = stackalloc Vector2[8];
            input[0] = a;
            input[1] = b;
            input[2] = c;
            int count = 3;
            for (int edge = 0; edge < 4; edge++)
            {
                int nextCount = 0;
                Vector2 previous = input[count - 1];
                float previousDistance = Distance(previous, edge);
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = input[i];
                    float distance = Distance(point, edge);
                    if ((distance > 0 && previousDistance < 0) || (distance < 0 && previousDistance > 0))
                        output[nextCount++] = previous + (point - previous) * (previousDistance / (previousDistance - distance));
                    if (distance >= 0) output[nextCount++] = point;
                    previous = point;
                    previousDistance = distance;
                }
                if (nextCount < 3) return 0;
                var scratch = input;
                input = output;
                output = scratch;
                count = nextCount;
            }
            float area = 0;
            for (int i = 1; i < count - 1; i++)
                area += Cross(input[i] - input[0], input[i + 1] - input[0]);
            return Mathf.Abs(area) * .5f;

            static float Distance(Vector2 p, int edge) => edge switch
            {
                0 => p.x,
                1 => 1 - p.x,
                2 => p.y,
                _ => 1 - p.y
            };
        }

        internal int Offset(int pixel, int dx, int dy)
        {
            int x = pixel % Resolution + dx, y = pixel / Resolution + dy;
            return (uint)x < Resolution && (uint)y < Resolution ? y * Size + x : -1;
        }

        private static int Next(int slot) => slot % 3 == 2 ? slot - 2 : slot + 1;
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
