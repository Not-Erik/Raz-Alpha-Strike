using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class PrivateStreetImporter
    {
        private const string DirectoryPath = "Assets/PrivateStreetAssets/Resources/Streets";
        private const string LibraryPath = DirectoryPath + "/StreetTileLibrary.asset";

        [MenuItem("Tools/AlphaStrike/Import private Razgriz streets")]
        private static void Pick()
        {
            string path = EditorUtility.OpenFilePanel("Select complete Razgriz streets STL", "", "stl");
            if (!string.IsNullOrEmpty(path)) Import(path);
        }

        public static void Import(string path)
        {
            var source = Read(path);
            var components = Components(source, t => new[] { t.A, t.B, t.C }.Select(VertexKey))
                .Select(tris => (Triangles: tris, Bounds: BoundsOf(tris))).OrderByDescending(c => Mathf.Round(c.Bounds.center.y / 20))
                .ThenBy(c => c.Bounds.center.x).ToArray();
            if (components.Length != StreetTiles.Variants.Count)
                throw new InvalidDataException($"Expected 13 detached tile shells, found {components.Length}.");

            // Validate and build every tile before replacing any project assets.
            var tiles = new StreetTileLibrary.TileMesh[components.Length];
            for (int i = 0; i < components.Length; i++)
                tiles[i] = Extract(components[i].Triangles, components[i].Bounds, StreetTiles.Variants[i], i + 1);

            Directory.CreateDirectory(DirectoryPath);
            AssetDatabase.Refresh();
            var library = AssetDatabase.LoadAssetAtPath<StreetTileLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<StreetTileLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            var prior = library.Tiles;
            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                var saved = i < prior.Count ? prior[i] : null;
                tile.Surface = Store(tile.Surface, saved?.Surface);
                tile.Deck = Store(tile.Deck, saved?.Deck);
            }
            library.SetTiles(tiles);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"Imported {tiles.Length} Razgriz variants (surface/deck) from {Path.GetFileName(path)} into the private library.");
        }

        private static Mesh Store(Mesh next, Mesh prior)
        {
            if (prior == null)
            {
                AssetDatabase.AddObjectToAsset(next, LibraryPath);
                return next;
            }
            prior.Clear();
            prior.name = next.name;
            prior.vertices = next.vertices;
            prior.colors32 = next.colors32;
            prior.uv = next.uv;
            prior.triangles = next.triangles;
            prior.normals = next.normals;
            prior.bounds = next.bounds;
            UnityEngine.Object.DestroyImmediate(next);
            EditorUtility.SetDirty(prior);
            return prior;
        }

        private readonly struct Triangle
        {
            public readonly Vector3 A, B, C;
            public Triangle(Vector3 a, Vector3 b, Vector3 c) => (A, B, C) = (a, b, c);
            public float Area => Vector3.Cross(B - A, C - A).z * 0.5f;
            public bool FlatAt(float level) => Mathf.Abs(A.z - level) < 0.004f &&
                Mathf.Abs(B.z - level) < 0.004f && Mathf.Abs(C.z - level) < 0.004f;
        }

        private static Triangle[] Read(string path)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            reader.ReadBytes(80);
            uint count = reader.ReadUInt32();
            if (count == 0 || reader.BaseStream.Length != 84L + count * 50L)
                throw new InvalidDataException("Expected a complete-set binary STL.");
            var triangles = new Triangle[checked((int)count)];
            for (int i = 0; i < triangles.Length; i++)
            {
                reader.ReadBytes(12);
                triangles[i] = new Triangle(Point(), Point(), Point());
                reader.ReadUInt16();
            }
            if (BoundsOf(triangles).size.x < 1)
                for (int i = 0; i < triangles.Length; i++)
                {
                    var t = triangles[i];
                    triangles[i] = new Triangle(t.A * 1000, t.B * 1000, t.C * 1000);
                }
            return triangles;

            Vector3 Point()
            {
                var p = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z))
                    throw new InvalidDataException("Nonfinite STL coordinate.");
                return p;
            }
        }

        private static Bounds BoundsOf(IReadOnlyList<Triangle> triangles)
        {
            var bounds = new Bounds(triangles[0].A, Vector3.zero);
            foreach (var t in triangles)
            {
                bounds.Encapsulate(t.A);
                bounds.Encapsulate(t.B);
                bounds.Encapsulate(t.C);
            }
            return bounds;
        }

        private static Vector3Int VertexKey(Vector3 p) => Vector3Int.RoundToInt(p * 1000);
        private static (Vector3Int, Vector3Int) EdgeKey(Vector3 a, Vector3 b)
        {
            var p = VertexKey(a);
            var q = VertexKey(b);
            return p.x < q.x || p.x == q.x && (p.y < q.y || p.y == q.y && p.z < q.z) ? (p, q) : (q, p);
        }

        private static List<Triangle>[] Components<TKey>(IReadOnlyList<Triangle> triangles, Func<Triangle, IEnumerable<TKey>> getKeys)
        {
            var parents = Enumerable.Range(0, triangles.Count).ToArray();
            var seen = new Dictionary<TKey, int>();
            for (int i = 0; i < triangles.Count; i++)
                foreach (var key in getKeys(triangles[i]))
                    if (seen.TryGetValue(key, out int other)) parents[Root(i)] = Root(other);
                    else seen.Add(key, i);
            return Enumerable.Range(0, triangles.Count).GroupBy(Root).Select(g => g.Select(i => triangles[i]).ToList()).ToArray();

            int Root(int i)
            {
                while (parents[i] != i)
                {
                    parents[i] = parents[parents[i]];
                    i = parents[i];
                }
                return i;
            }
        }

        private static StreetTileLibrary.TileMesh Extract(List<Triangle> source, Bounds bounds, int mask, int number)
        {
            var ground = Groups(source.Where(t => t.Area > 0.0001f && t.FlatAt(3)).ToArray());
            var ports = Enumerable.Range(0, 6).Where(side => (mask & (1 << side)) != 0).Select(side =>
            {
                var direction = StreetTiles.Direction(side);
                float nearEdge = bounds.extents.x - 0.18f;
                return bounds.center + new Vector3(direction.z * nearEdge, direction.x * nearEdge, 0);
            }).ToArray();
            var asphalt = ground.SingleOrDefault(group => ports.All(port => group.Any(t => Contains(t, port))));
            var raised = Groups(source.Where(t => t.Area > 0.0001f && t.FlatAt(bounds.max.z)).ToArray());
            if (asphalt == null || raised.Length == 0 || bounds.size.x < 30 || bounds.size.x > 35)
                throw new InvalidDataException($"Tile {number} has unexpected relief or bounds.");

            var builder = new StreetMeshBuilder();
            foreach (var t in asphalt) Write(t, StreetTiles.Asphalt);
            int openings = 0;
            foreach (var group in raised)
            {
                bool curb = false;
                foreach (var triangle in group)
                    for (int side = 0; side < 6; side++)
                        if (StreetTiles.OnEdge(Convert(triangle.A), Convert(triangle.B), side) ||
                            StreetTiles.OnEdge(Convert(triangle.B), Convert(triangle.C), side) ||
                            StreetTiles.OnEdge(Convert(triangle.C), Convert(triangle.A), side))
                        {
                            openings |= 1 << side;
                            curb = true;
                        }
                foreach (var t in group) Write(t, curb ? StreetTiles.Curb : StreetTiles.Marking);
            }
            if (openings != mask)
                throw new InvalidDataException($"Tile {number} yielded port mask {openings}, expected {mask}.");
            return builder.Build(mask, $"Street {number:00}");

            void Write(Triangle t, Color32 color) => builder.Top(Convert(t.A), Convert(t.B), Convert(t.C), color);

            Vector3 Convert(Vector3 point)
            {
                float scale = 2 * StreetTiles.Apothem / bounds.size.x;
                var p = new Vector3((point.y - bounds.center.y) * scale, 0, (point.x - bounds.center.x) * scale);
                for (int side = 0; side < 6; side++)
                {
                    var direction = StreetTiles.Direction(side);
                    float distance = Vector3.Dot(p, direction) - StreetTiles.Apothem;
                    if (Mathf.Abs(distance) > 0.00015f) continue;
                    p -= direction * distance;
                    var tangent = new Vector3(direction.z, 0, -direction.x);
                    float across = Vector3.Dot(p, tangent);
                    float width = Mathf.Abs(across);
                    if (Mathf.Abs(width - StreetTiles.CurbHalfWidth) < 0.0003f)
                        p += tangent * (Mathf.Sign(across) * StreetTiles.CurbHalfWidth - across);
                    else if (Mathf.Abs(width - StreetTiles.AsphaltHalfWidth) < 0.0003f)
                        p += tangent * (Mathf.Sign(across) * StreetTiles.AsphaltHalfWidth - across);
                }
                return new Vector3(Mathf.Round(p.x * 100000) / 100000, 0, Mathf.Round(p.z * 100000) / 100000);
            }
        }

        private static bool Contains(Triangle t, Vector3 point) =>
            Vector3.Cross(t.B - t.A, point - t.A).z >= -0.001f &&
            Vector3.Cross(t.C - t.B, point - t.B).z >= -0.001f &&
            Vector3.Cross(t.A - t.C, point - t.C).z >= -0.001f;

        private static List<Triangle>[] Groups(Triangle[] triangles) =>
            Components(triangles, t => new[] { EdgeKey(t.A, t.B), EdgeKey(t.B, t.C), EdgeKey(t.C, t.A) });
    }
}
