using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class RazgrizVegetationRegistration
    {
        private const string Root = "Assets/RazgrizTerrain/";
        private const string Generated = Root + "Resources/" + RazgrizTerrainCatalog.ResourcePath + ".asset";

        [MenuItem("Tools/AlphaStrike/Build Razgriz Vegetation")]
        public static void Build()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "catalog.json");
            if (source == null) throw new InvalidDataException("The private Razgriz terrain catalog is missing.");
            if (!EditorApplication.ExecuteMenuItem("Tools/Razgriz Terrain/Build LOD Prefabs"))
                throw new InvalidOperationException("Restore the Razgriz pack's Editor utility.");

            var catalog = ScriptableObject.CreateInstance<RazgrizTerrainCatalog>();
            try
            {
                JsonUtility.FromJsonOverwrite(source.text, catalog);
                if (catalog.formatVersion != 2 || catalog.assets == null)
                    throw new InvalidDataException("Expected a Razgriz v2 catalog.");
                var previous = AssetDatabase.LoadAssetAtPath<RazgrizTerrainCatalog>(Generated);
                var registered = new Dictionary<string, RazgrizTerrainCatalog.Entry>(StringComparer.Ordinal);
                if (previous?.assets != null)
                    foreach (var entry in previous.assets)
                        if (entry?.prefab != null) registered.TryAdd(entry.id, entry);
                var vegetationIds = new HashSet<string>(StringComparer.Ordinal);
                var sharedMaterials = new HashSet<Material>();
                foreach (var entry in catalog.assets)
                {
                    bool isVegetation = RazgrizTerrainCatalog.IsVegetationModel(entry.id);
                    if (!isVegetation && registered.ContainsKey(entry.id)) continue;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + entry.prefabPath);
                    if (prefab == null)
                    {
                        if (isVegetation)
                            throw new InvalidDataException("Missing vegetation prefab: " + entry.id);
                        continue;
                    }
                    if (isVegetation)
                    {
                        ValidateVegetation(entry, prefab, sharedMaterials);
                        vegetationIds.Add(entry.id);
                    }
                    entry.prefab = prefab;
                    registered[entry.id] = entry;
                }
                if (vegetationIds.Count != 9)
                    throw new InvalidDataException("Expected all nine vegetation catalog IDs.");
                foreach (var material in sharedMaterials)
                {
                    material.enableInstancing = true;
                    EditorUtility.SetDirty(material);
                }
                catalog.assets = new List<RazgrizTerrainCatalog.Entry>(registered.Values).ToArray();
                Directory.CreateDirectory(Path.GetDirectoryName(Generated));
                AssetDatabase.Refresh();
                if (previous == null)
                {
                    AssetDatabase.CreateAsset(catalog, Generated);
                    catalog = null;
                }
                else
                {
                    EditorUtility.CopySerialized(catalog, previous);
                    EditorUtility.SetDirty(previous);
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"Razgriz registered {vegetationIds.Count} vegetation prefabs with three LODs and {sharedMaterials.Count} shared materials.");
            }
            finally
            {
                if (catalog != null) UnityEngine.Object.DestroyImmediate(catalog);
            }
        }

        private static void ValidateVegetation(RazgrizTerrainCatalog.Entry entry, GameObject prefab, HashSet<Material> materials)
        {
            var group = prefab.GetComponent<LODGroup>();
            if (group == null || group.lodCount != 3 || prefab.GetComponentInChildren<Collider>(true) != null ||
                prefab.GetComponentInChildren<Rigidbody>(true) != null)
                throw new InvalidDataException("Expected a visual-only three-LOD prefab: " + entry.id);
            float[] thresholds = { .22f, .08f, 0 };
            var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                if (!Mathf.Approximately(levels[i].screenRelativeTransitionHeight, thresholds[i]) ||
                    levels[i].renderers.Length == 0)
                    throw new InvalidDataException($"Invalid LOD {i} for {entry.id}.");
                foreach (var renderer in levels[i].renderers)
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null || !AssetDatabase.GetAssetPath(material).StartsWith(Root + "Materials/", StringComparison.Ordinal))
                            throw new InvalidDataException("Missing shared vegetation material: " + entry.id);
                        materials.Add(material);
                    }
            }
        }
    }
}
