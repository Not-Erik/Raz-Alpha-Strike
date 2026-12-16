using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    public static class PrivateStlImporter
    {
        private const string Root = "Assets/PrivateUnitAssets/Resources/Units";

        [MenuItem("Tools/AlphaStrike/Restore private Atlas meshes")]
        private static void RestoreFromPicker()
        {
            string path = EditorUtility.OpenFilePanel("Select Atlas reductions archive", "", "zip");
            if (!string.IsNullOrEmpty(path)) RestoreAtlas(path);
        }

        public static void RestoreAtlas(string zipPath) =>
            ImportSet(zipPath, "atlas", new[] {
                "Atlas_reduction_50.stl", "Atlas_reduction_75.stl",
                "Atlas_reduction_90.stl", "Atlas_reduction_95.stl"
            }, true, 180f);

        // Source choice is explicit. Z-up STL is right-handed; swapping Y/Z converts
        // handedness. Reverse winding, then apply the asset's forward correction.
        public static void ImportSet(string zipPath, string unitId, string[] entries, bool zUp, float yawDegrees)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(unitId, @"\A[a-z0-9_-]+\z"))
                throw new ArgumentException("Invalid unit ID.");
            if (entries.Length != 4) throw new ArgumentException("Four ordered LOD entries are required.");

            var levels = new Vector3[4][];
            using (var stream = File.OpenRead(zipPath))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                for (int i = 0; i < levels.Length; i++)
                {
                    var entry = zip.GetEntry(entries[i]) ?? throw new InvalidDataException($"Missing {entries[i]}.");
                    using var source = entry.Open();
                    using var reader = new BinaryReader(source);
                    levels[i] = ReadTriangles(reader, entry.Length, zUp);
                }
            }

            Quaternion orientation = Quaternion.Euler(0f, yawDegrees, 0f);
            foreach (var level in levels)
                for (int i = 0; i < level.Length; i++) level[i] = orientation * level[i];

            Bounds bounds = new Bounds(levels[0][0], Vector3.zero);
            foreach (var vertex in levels[0]) bounds.Encapsulate(vertex);
            if (Mathf.Min(bounds.size.x, bounds.size.y, bounds.size.z) <= 0)
                throw new InvalidDataException("LOD0 must have nonzero bounds on all axes.");
            var pivot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            float footprint = 0;
            foreach (var vertex in levels[0])
                footprint = Mathf.Max(footprint, Vector2.Distance(new Vector2(vertex.x, vertex.z), new Vector2(pivot.x, pivot.z)));
            float scale = Mathf.Min(0.70f / footprint, 1.55f / bounds.size.y);

            string directory = $"{Root}/{unitId}";
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            for (int i = 0; i < levels.Length; i++)
            {
                var points = levels[i];
                var indices = new int[points.Length];
                for (int j = 0; j < points.Length; j++)
                {
                    points[j] = (points[j] - pivot) * scale;
                    indices[j] = j;
                }
                string path = $"{directory}/LOD{i}.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool updating = mesh != null;
                if (updating) mesh.Clear();
                else mesh = new Mesh();
                mesh.name = $"{unitId} LOD{i}";
                mesh.indexFormat = points.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.vertices = points;
                mesh.triangles = indices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                if (updating) EditorUtility.SetDirty(mesh);
                else AssetDatabase.CreateAsset(mesh, path);
                Debug.Log($"{mesh.name}: {indices.Length / 3} triangles; {mesh.bounds}");
            }
            AssetDatabase.SaveAssets();
        }

        private static Vector3[] ReadTriangles(BinaryReader reader, long length, bool zUp)
        {
            reader.ReadBytes(80);
            uint count = reader.ReadUInt32();
            if (count == 0 || length != 84L + 50L * count)
                throw new InvalidDataException("Expected a nonempty binary STL with a matching triangle count.");

            var vertices = new Vector3[checked((int)count * 3)];
            for (int i = 0; i < vertices.Length; i += 3)
            {
                reader.ReadBytes(12);
                vertices[i] = ReadVertex(reader, zUp);
                vertices[i + 2] = ReadVertex(reader, zUp);
                vertices[i + 1] = ReadVertex(reader, zUp);
                reader.ReadUInt16();
            }
            return vertices;
        }

        private static Vector3 ReadVertex(BinaryReader reader, bool zUp)
        {
            float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                throw new InvalidDataException("STL vertex coordinates must be finite.");
            return zUp ? new Vector3(x, z, y) : new Vector3(-x, y, z);
        }
    }
}
