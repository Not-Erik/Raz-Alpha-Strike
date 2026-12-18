using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal static class HexGeometry
    {
        public static Mesh CreateMesh(bool surfaceOnly = false, bool separateWalls = false, int waterEdgeMask = 0)
        {
            var vertices = new List<Vector3> { Vector3.zero };
            var uv = new List<Vector2> { Vector2.one * 0.5f };
            var triangles = new List<int>();
            var walls = separateWalls ? new List<int>() : triangles;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3;
                var point = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices.Add(point);
                uv.Add(new Vector2(point.x, point.z) * 0.48f + Vector2.one * 0.5f);
            }
            for (int i = 1; i <= 6; i++)
            {
                int next = i % 6 + 1;
                triangles.AddRange(new[] { 0, next, i });
                // The corner order begins at +X. Edge 1 faces north-east.
                if (surfaceOnly && (waterEdgeMask & (1 << ((8 - i) % 6))) == 0) continue;
                int start = vertices.Count;
                Vector3 a = vertices[i], b = vertices[next];
                vertices.AddRange(new[] { a, b, b + Vector3.down, a + Vector3.down });
                for (int j = 0; j < 4; j++) uv.Add(Vector2.one * 0.5f);
                walls.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            var mesh = new Mesh { name = "Shared hex column" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = separateWalls ? 2 : 1;
            mesh.SetTriangles(triangles, 0);
            if (separateWalls) mesh.SetTriangles(walls, 1);
            mesh.RecalculateNormals();
            return mesh;
        }

        public static Texture2D BakeBorder()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Baked hex border", wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs(((x + 0.5f) / size - 0.5f) / 0.48f);
                float pz = Mathf.Abs(((y + 0.5f) / size - 0.5f) / 0.48f);
                float edge = Mathf.Max(pz, px * 0.8660254f + pz * 0.5f);
                byte tone = edge > 0.825f ? (byte)98 : (byte)255;
                pixels[y * size + x] = new Color32(tone, tone, tone, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
