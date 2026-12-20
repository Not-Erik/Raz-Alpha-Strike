using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AlphaStrike.Battlefield
{
    public static class MechGameplayGeometry
    {
        [Serializable]
        private sealed class Data
        {
            public Sample[] models;
        }

        [Serializable]
        private sealed class Sample
        {
            public string assetId, chassis, modelPath;
            public float bodyHeight, lod0Height, width, depth, ground, radius, supportRadius;
            public int[] triangles;
            public float[] widths, depths;
        }

        public static void Export()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-mechGeometryPath");
            if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Supply -mechGeometryPath.");
            const string catalogPath = "Assets/PrivateUnitAssets/Resources/MechPaintingPilot/PaintingChassis.json";
            var entries = JsonUtility.FromJson<MechPaintCatalog>(File.ReadAllText(catalogPath)).entries;
            var data = new Data { models = entries.Select(Measure).ToArray() };
            File.WriteAllText(args[index + 1], JsonUtility.ToJson(data, true));
            Debug.Log($"Measured {data.models.Length} prepared BattleMech assets.");
        }

        private static Sample Measure(MechPaintCatalog.Entry entry)
        {
            var prefab = Resources.Load<GameObject>(entry.modelPath);
            if (prefab == null || !prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount != 3)
                throw new InvalidDataException($"Missing native LODs for {entry.modelPath}.");
            var levels = group.GetLODs();
            var points = levels.Select(level => Vertices(prefab.transform, level.renderers.Single())).ToArray();
            Bounds lod0 = BoundsOf(points[0]);
            var bounds = lod0;
            foreach (var lod in points.Skip(1)) bounds.Encapsulate(BoundsOf(lod));
            if (bounds.size.y <= 0 || Abs(bounds.min.y) > .001f)
                throw new InvalidDataException($"Unexpected ground pivot for {entry.modelPath}.");
            float radius = 0, support = 0;
            var bands = new Bounds[8];
            var used = new bool[8];
            foreach (var vertex in points[0])
            {
                float horizontal = new Vector2(vertex.x, vertex.z).magnitude;
                radius = Max(radius, horizontal);
                float t = (vertex.y - lod0.min.y) / lod0.size.y;
                if (t < .12f) support = Max(support, horizontal);
                int band = Clamp((int)(t * bands.Length), 0, bands.Length - 1);
                if (used[band]) bands[band].Encapsulate(vertex);
                else bands[band] = new Bounds(vertex, Vector3.zero);
                used[band] = true;
            }
            return new Sample
            {
                assetId = entry.assetId, chassis = entry.chassis, modelPath = entry.modelPath,
                bodyHeight = bounds.size.y, lod0Height = lod0.size.y, ground = bounds.min.y,
                width = lod0.size.x, depth = lod0.size.z, radius = radius, supportRadius = support,
                triangles = levels.Select(level => (int)level.renderers.Single().GetComponent<MeshFilter>()
                    .sharedMesh.GetIndexCount(0) / 3).ToArray(),
                widths = bands.Select(band => band.size.x / lod0.size.y).ToArray(),
                depths = bands.Select(band => band.size.z / lod0.size.y).ToArray()
            };
        }

        private static Vector3[] Vertices(Transform root, Renderer renderer)
        {
            var points = renderer.GetComponent<MeshFilter>().sharedMesh.vertices;
            var toRoot = root.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < points.Length; i++) points[i] = toRoot.MultiplyPoint3x4(points[i]);
            return points;
        }

        private static Bounds BoundsOf(Vector3[] vertices)
        {
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var point in vertices) bounds.Encapsulate(point);
            return bounds;
        }
    }
}
