using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal static class MiniatureRegionGeometry
    {
        internal const int Primary = 1, Cockpit = 3, Weapons = 4, Machinery = 5;
        internal static readonly Vector3[] Views = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        private const int RasterSize = 320;

        [Serializable]
        internal sealed class Selection
        {
            public int view, region;
            public float x, y, width, height;
            public string source, component;
            public bool allDepths;
        }

        internal static Quaternion ViewRotation(int view) =>
            Quaternion.LookRotation(-(Views[view] + Vector3.up * .18f));

        internal static float FrameSize(Bounds bounds) =>
            Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) * 1.24f;

        internal static Bounds ModelBounds(LOD[] lods, Matrix4x4 orientation)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var lod in lods)
                foreach (var renderer in lod.renderers)
                {
                    Bounds local = renderer.localBounds;
                    Matrix4x4 matrix = orientation * renderer.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 point = matrix.MultiplyPoint3x4(new Vector3(
                            (i & 1) == 0 ? local.min.x : local.max.x,
                            (i & 2) == 0 ? local.min.y : local.max.y,
                            (i & 4) == 0 ? local.min.z : local.max.z));
                        if (first) bounds = new Bounds(point, Vector3.zero);
                        else bounds.Encapsulate(point);
                        first = false;
                    }
                }
            return bounds;
        }

        internal static byte[] Classify(Mesh mesh, MechPaintSurface surface, Matrix4x4 transform, Bounds bounds,
            Selection[] selections, List<string> notes)
        {
            var triangles = mesh.triangles;
            var labels = new byte[triangles.Length / 3];
            Array.Fill(labels, (byte)Primary);
            if (selections == null || selections.Length == 0) return labels;

            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = transform.MultiplyPoint3x4(vertices[i]) - bounds.center;
            var conflicted = new bool[labels.Length];
            var selectedPixels = new int[labels.Length];
            var frames = new Dictionary<int, (int[] Owners, int[] Visibility, Vector3[] Vertices)>();
            foreach (var selection in selections)
            {
                if (!Valid(selection))
                    throw new ArgumentException($"Invalid reference selection for {selection?.component ?? "unnamed component"}.");
                if (!frames.TryGetValue(selection.view, out var frame))
                {
                    frame = Rasterize(vertices, triangles, selection.view, FrameSize(bounds));
                    frames.Add(selection.view, frame);
                }

                var inside = new int[labels.Length];
                int minX = Mathf.CeilToInt(selection.x * RasterSize - .5f);
                int maxX = Mathf.FloorToInt((selection.x + selection.width) * RasterSize - .5f);
                int minY = Mathf.CeilToInt(selection.y * RasterSize - .5f);
                int maxY = Mathf.FloorToInt((selection.y + selection.height) * RasterSize - .5f);
                for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        int face = frame.Owners[y * RasterSize + x];
                        if (face >= 0) inside[face]++;
                    }
                int assigned = 0;
                for (int face = 0; face < labels.Length; face++)
                {
                    if (conflicted[face] || (!selection.allDepths &&
                        (inside[face] < 2 || inside[face] * 5 < frame.Visibility[face] * 4))) continue;
                    int offset = face * 3;
                    if (!InSelection(frame.Vertices[triangles[offset]]) ||
                        !InSelection(frame.Vertices[triangles[offset + 1]]) ||
                        !InSelection(frame.Vertices[triangles[offset + 2]])) continue;
                    if (labels[face] != Primary && labels[face] != selection.region)
                    {
                        labels[face] = Primary;
                        conflicted[face] = true;
                        continue;
                    }
                    labels[face] = (byte)selection.region;
                    selectedPixels[face] = Math.Max(selectedPixels[face], selection.allDepths ? 12 : inside[face]);
                    assigned++;
                }
                if (assigned == 0) notes.Add($"No visible surface resolved for {selection.component}");

                bool InSelection(Vector3 point) =>
                    point.x >= minX - 2 && point.x <= maxX + 2 &&
                    point.y >= minY - 2 && point.y <= maxY + 2;
            }
            var isolated = new List<int>();
            for (int face = 0; face < labels.Length; face++)
            {
                if (labels[face] == Primary || selectedPixels[face] >= 12) continue;
                bool adjacent = false;
                for (int edge = 0; edge < 3; edge++)
                {
                    int neighbor = surface.AdjacentFace(face, edge);
                    adjacent |= neighbor >= 0 && labels[neighbor] == labels[face];
                }
                if (!adjacent) isolated.Add(face);
            }
            foreach (int face in isolated) labels[face] = Primary;
            if (Array.Exists(conflicted, value => value)) notes.Add("Conflicting views left Primary");
            return labels;
        }

        private static bool Valid(Selection selection) =>
            selection != null && selection.view >= 0 && selection.view < Views.Length &&
            (selection.region is Cockpit or Weapons or Machinery) &&
            (!selection.allDepths || selection.region == Machinery) &&
            Uri.TryCreate(selection.source, UriKind.Absolute, out var url) &&
            (url.Scheme == "https" || url.Scheme == "file") &&
            !string.IsNullOrWhiteSpace(selection.component) && selection.x >= 0 && selection.y >= 0 &&
            selection.width > 0 && selection.height > 0 &&
            selection.x + selection.width <= 1 && selection.y + selection.height <= 1;

        private static (int[], int[], Vector3[]) Rasterize(Vector3[] vertices, int[] triangles, int view, float size)
        {
            var projected = new Vector3[vertices.Length];
            var rotation = Quaternion.Inverse(ViewRotation(view));
            float pixelsPerUnit = RasterSize / (size * 2);
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = rotation * vertices[i];
                projected[i] = new Vector3(RasterSize * .5f + v.x * pixelsPerUnit,
                    RasterSize * .5f - v.y * pixelsPerUnit, v.z);
            }
            var owners = new int[RasterSize * RasterSize];
            Array.Fill(owners, -1);
            var depth = new float[owners.Length];
            Array.Fill(depth, float.PositiveInfinity);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = projected[triangles[i]];
                var b = projected[triangles[i + 1]];
                var c = projected[triangles[i + 2]];
                float area = Edge(a, b, c.x, c.y);
                if (area <= .00001f) continue;
                int left = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)), 0, RasterSize - 1);
                int right = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)), 0, RasterSize - 1);
                int top = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)), 0, RasterSize - 1);
                int bottom = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)), 0, RasterSize - 1);
                for (int y = top; y <= bottom; y++)
                    for (int x = left; x <= right; x++)
                    {
                        float wa = Edge(b, c, x + .5f, y + .5f) / area;
                        float wb = Edge(c, a, x + .5f, y + .5f) / area;
                        float wc = 1 - wa - wb;
                        if (wa < 0 || wb < 0 || wc < 0) continue;
                        float z = a.z * wa + b.z * wb + c.z * wc;
                        int index = y * RasterSize + x;
                        if (z >= depth[index]) continue;
                        depth[index] = z;
                        owners[index] = i / 3;
                    }
            }
            var visibility = new int[triangles.Length / 3];
            foreach (int face in owners) if (face >= 0) visibility[face]++;
            return (owners, visibility, projected);
        }

        private static float Edge(Vector3 a, Vector3 b, float x, float y) =>
            (b.x - a.x) * (y - a.y) - (b.y - a.y) * (x - a.x);
    }
}
