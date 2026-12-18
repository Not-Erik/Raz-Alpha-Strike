using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class StreetTiles
    {
        public const float Apothem = 0.8660254f;
        public const float CurbHalfWidth = 0.4984f;
        public const float AsphaltHalfWidth = 0.41235f;
        public const float DeckThickness = 0.14f;

        // File order of the Razgriz collection. Bit 0 is north, advancing clockwise.
        private static readonly int[] ports = { 13, 9, 27, 10, 24, 1, 7, 21, 11, 15, 23, 31, 63 };
        public static IReadOnlyList<int> Variants { get; } = Array.AsReadOnly(ports);
        public static readonly Color32 Asphalt = new(91, 106, 120, 255);
        public static readonly Color32 Curb = new(154, 145, 133, 255);
        public static readonly Color32 Marking = new(188, 180, 148, 255);

        public static int Rotate(int mask, int steps) => ((mask << steps) | (mask >> (6 - steps))) & 63;

        public static (int Variant, int Rotation) Resolve(int mask)
        {
            for (int i = 0; i < ports.Length; i++)
                for (int rotation = 0; rotation < 6; rotation++)
                    if (Rotate(ports[i], rotation) == mask) return (i, rotation);
            throw new ArgumentOutOfRangeException(nameof(mask));
        }

        public static Vector3 Direction(int side)
        {
            float angle = side * Mathf.PI / 3;
            return new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
        }

        public static bool OnEdge(Vector3 a, Vector3 b, int side)
        {
            var normal = Direction(side);
            return Mathf.Abs(Vector3.Dot(a, normal) - Apothem) < 0.0002f &&
                Mathf.Abs(Vector3.Dot(b, normal) - Apothem) < 0.0002f;
        }

        // A native connector stays available on a clean checkout without the private source.
        // The middle rests inside the hex. Only active portals extend to a hex edge.
        internal static void Fallback(int mask, StreetMeshBuilder builder)
        {
            const float inner = 0.48f;
            for (int side = 0; side < 6; side++)
            {
                var normal = Direction(side);
                var tangent = new Vector3(normal.z, 0, -normal.x);
                var left = normal * inner - tangent * (inner / Mathf.Sqrt(3));
                var right = normal * inner + tangent * (inner / Mathf.Sqrt(3));
                if ((mask & (1 << side)) == 0)
                {
                    builder.Top(Vector3.zero, left, right, Asphalt);
                    continue;
                }
                var lip = normal * Apothem;
                var wideLeft = lip - tangent * CurbHalfWidth;
                var wideRight = lip + tangent * CurbHalfWidth;
                var innerLeft = lip - tangent * AsphaltHalfWidth;
                var innerRight = lip + tangent * AsphaltHalfWidth;
                var joinLeft = Vector3.Lerp(left, right, 0.12f);
                var joinRight = Vector3.Lerp(left, right, 0.88f);
                builder.Top(Vector3.zero, left, joinLeft, Asphalt);
                builder.Top(Vector3.zero, joinLeft, joinRight, Asphalt);
                builder.Top(Vector3.zero, joinRight, right, Asphalt);
                builder.Quad(joinLeft, innerLeft, innerRight, joinRight, Asphalt);
                builder.Quad(left, wideLeft, innerLeft, joinLeft, Curb);
                builder.Quad(joinRight, innerRight, wideRight, right, Curb);
            }
        }
    }

    public sealed class StreetMeshBuilder
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Color32> colors = new();
        private readonly List<int> indices = new();
        private readonly Dictionary<(Vector2Int, Vector2Int), (Vector3 A, Vector3 B, int Count)> perimeter = new();

        private static Vector2Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 100000), Mathf.RoundToInt(p.z * 100000));

        private void Edge(Vector3 a, Vector3 b)
        {
            var ka = Key(a);
            var kb = Key(b);
            if (ka == kb) return;
            var key = ka.x < kb.x || ka.x == kb.x && ka.y < kb.y ? (ka, kb) : (kb, ka);
            if (perimeter.TryGetValue(key, out var prior)) perimeter[key] = (prior.A, prior.B, prior.Count + 1);
            else perimeter.Add(key, (a, b, 1));
        }

        public void Top(Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            float up = Vector3.Cross(b - a, c - a).y;
            if (Mathf.Abs(up) < 0.00000001f) return;
            if (up < 0) (b, c) = (c, b);
            Triangle(a, b, c, color);
            Edge(a, b);
            Edge(b, c);
            Edge(c, a);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            Top(a, b, c, color);
            Top(a, c, d, color);
        }

        private readonly Dictionary<(Vector3, Color32, int), int> welded = new();
        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 color, int face = 0)
        {
            indices.Add(Add(a));
            indices.Add(Add(b));
            indices.Add(Add(c));

            int Add(Vector3 p)
            {
                var key = (p, color, face);
                if (welded.TryGetValue(key, out int index)) return index;
                index = vertices.Count;
                welded.Add(key, index);
                vertices.Add(p);
                colors.Add(color);
                return index;
            }
        }

        public StreetTileLibrary.TileMesh Build(int mask, string name)
        {
            var surface = Mesh(name + " surface");
            int top = indices.Count;
            Vector3 down = Vector3.down * StreetTiles.DeckThickness;
            var concrete = new Color32(110, 108, 106, 255);
            for (int i = 0; i < top; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                Triangle(a + down, c + down, b + down, concrete, -1);
            }
            int sideFace = 1;
            foreach (var edge in perimeter.Values)
            {
                if (edge.Count != 1) continue;
                bool portal = false;
                for (int side = 0; side < 6; side++)
                    if ((mask & (1 << side)) != 0 && StreetTiles.OnEdge(edge.A, edge.B, side)) portal = true;
                if (portal) continue;
                Triangle(edge.B, edge.A, edge.A + down, concrete, sideFace);
                Triangle(edge.B, edge.A + down, edge.B + down, concrete, sideFace++);
            }
            return new StreetTileLibrary.TileMesh { Ports = mask, Surface = surface, Deck = Mesh(name + " deck") };
        }

        private Mesh Mesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            var uv = new List<Vector2>(vertices.Count);
            foreach (var p in vertices) uv.Add(new Vector2(p.x, p.z) * 0.5f + Vector2.one * 0.5f);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
