using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class VehicleScenarioPropsImport
    {
        private const string Root = "Assets/PrivateUnitAssets/Resources/Razgriz";

        [Serializable] private sealed class WitnessFile
        {
            [Serializable] internal sealed class Level { public Vector3[] points; }
            [Serializable] internal sealed class Row { public string key; public Level[] levels; }
            public Row[] entries;
        }

        public static string VerifyForward(string path)
        {
            string root = MechCelPreview.ResourceRoot;
            var installed = JsonUtility.FromJson<MechPaintCatalog>(
                Resources.Load<TextAsset>($"{root}/{MechPaintCatalog.FileName}").text)
                .entries.ToDictionary(entry => entry.chassisId, StringComparer.Ordinal);
            var witness = JsonUtility.FromJson<WitnessFile>(File.ReadAllText(path));
            foreach (var row in witness.entries)
            {
                var entry = installed[row.key];
                var prefab = Resources.Load<GameObject>(entry.modelPath);
                var yaw = Matrix4x4.Rotate(Quaternion.Euler(0, entry.AutomaticYaw, 0));
                var lods = prefab.GetComponent<LODGroup>().GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var renderer = lods[i].renderers.Single();
                    var transform = yaw * prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    var vertices = renderer.GetComponent<MeshFilter>().sharedMesh.vertices;
                    for (int j = 0; j < vertices.Length; j++) vertices[j] = transform.MultiplyPoint3x4(vertices[j]);
                    foreach (var point in row.levels[i].points)
                        if (!vertices.Any(vertex => (vertex - point).sqrMagnitude < 1e-10f))
                            throw new InvalidDataException($"{row.key} LOD{i} failed axis, scale or pivot witness {point.ToString("F6")}.");
                }
            }
            return $"Verified source forward axis, scale and pivot on {witness.entries.Length} models × 3 LODs.";
        }

        internal static void Register(IEnumerable<MechPaintCatalog.Entry> models)
        {
            string catalogPath = $"{Root}/VehicleScenarioProps.asset";
            Directory.CreateDirectory(Root + "/VehicleProps");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var catalog = AssetDatabase.LoadAssetAtPath<RazgrizTerrainCatalog>(catalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<RazgrizTerrainCatalog>();
                AssetDatabase.CreateAsset(catalog, catalogPath);
            }
            catalog.formatVersion = 1;
            catalog.hexPitchUnits = StreetTiles.Apothem * 2;
            catalog.levelHeightUnits = 1;
            catalog.assets = models.Where(entry => entry.objectHexes > 0).Select(Create).ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        private static RazgrizTerrainCatalog.Entry Create(MechPaintCatalog.Entry entry)
        {
            string asset = $"{Root}/VehicleProps/{entry.chassisId}";
            var prefab = Resources.Load<GameObject>(entry.modelPath);
            if (prefab == null) throw new InvalidDataException($"Missing imported prefab: {entry.modelPath}");
            var material = AssetDatabase.LoadAssetAtPath<Material>(asset + ".mat");
            if (material == null)
            {
                material = new Material(Resources.Load<Shader>(MechCelPreview.ShaderResource)) { name = entry.chassis };
                AssetDatabase.CreateAsset(material, asset + ".mat");
            }
            material.SetColor("_BaseColor", new Color(.49f, .56f, .57f));
            material.SetTexture("_AOMap", Resources.Load<Texture2D>($"{entry.AssetFolder}/AO"));
            material.SetShaderPassEnabled("SRPDefaultUnlit", false);
            EditorUtility.SetDirty(material);
            var wrapper = new GameObject(entry.chassis);
            GameObject saved;
            try
            {
                var miniature = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wrapper.transform);
                var lod = miniature.GetComponent<LODGroup>();
                var levels = lod.GetLODs();
                var first = levels[0].renderers[0].bounds;
                foreach (var level in levels)
                    foreach (var renderer in level.renderers)
                    {
                        first.Encapsulate(renderer.bounds);
                        renderer.sharedMaterial = material;
                    }
                float scale = entry.FitVehicleScale(first.size);
                miniature.transform.localScale = Vector3.one * scale;
                miniature.transform.localPosition = -Vector3.up * (first.min.y * scale);
                miniature.transform.localRotation = Quaternion.Euler(0, entry.AutomaticYaw, 0);
                lod.RecalculateBounds();
                saved = PrefabUtility.SaveAsPrefabAsset(wrapper, asset + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(wrapper); }
            if (saved == null) throw new IOException($"Could not save {asset}.");

            var center = new Hex(0, 0);
            var cells = new List<Hex> { center };
            if (entry.objectHexes == 3)
            {
                cells.Add(center.Neighbor(HexDirection.North));
                cells.Add(center.Neighbor(HexDirection.South));
            }
            if (entry.objectHexes == 7)
                for (int direction = 0; direction < 6; direction++)
                    cells.Add(center.Neighbor((HexDirection)direction));
            var offsets = cells.Select(hex =>
            {
                var (x, z) = hex.ToPlane();
                return new RazgrizTerrainCatalog.Offset { x = (float)x, z = (float)z };
            }).ToArray();
            return new RazgrizTerrainCatalog.Entry
            {
                id = entry.chassisId, name = entry.chassis, category = "Vehicle and scenario props",
                role = "ground", nativeScale = true, hexCount = offsets.Length, cellOffsets = offsets,
                prefab = saved
            };
        }
    }
}
