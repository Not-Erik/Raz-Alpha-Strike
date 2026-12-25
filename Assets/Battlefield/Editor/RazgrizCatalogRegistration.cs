using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class RazgrizCatalogRegistration
    {
        private const string Root = "Assets/RazgrizTerrain";
        private const string Generated = Root + "/Resources/" + RazgrizTerrainCatalog.ResourcePath + ".asset";

        [MenuItem("Tools/AlphaStrike/Register Razgriz Terrain")]
        public static void Register()
        {
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/catalog.json");
            if (source == null) throw new FileNotFoundException("Restore the private Razgriz FBX package first.");
            var catalog = ScriptableObject.CreateInstance<RazgrizTerrainCatalog>();
            try
            {
                JsonUtility.FromJsonOverwrite(source.text, catalog);
                if (catalog.formatVersion != 2 || catalog.assets == null || catalog.hexPitchUnits <= 0 || catalog.levelHeightUnits <= 0)
                    throw new InvalidDataException("Expected the base-less Razgriz v2 catalog.");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in catalog.assets)
                {
                    if (string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id))
                        throw new InvalidDataException("Missing or duplicated Razgriz catalog ID.");
                    entry.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + entry.prefabPath);
                    var group = entry.prefab != null ? entry.prefab.GetComponent<LODGroup>() : null;
                    if (group == null || group.lodCount != 3)
                        throw new InvalidDataException($"Missing three-level prefab for {entry.id}. Run Build LOD Prefabs first.");
                }
                foreach (var entry in catalog.assets)
                    if (entry.damaged && !string.IsNullOrEmpty(entry.variantOf) && !ids.Contains(entry.variantOf))
                        throw new InvalidDataException($"Missing intact catalog link for {entry.id}.");

                Directory.CreateDirectory(Path.GetDirectoryName(Generated));
                AssetDatabase.Refresh();
                var existing = AssetDatabase.LoadAssetAtPath<RazgrizTerrainCatalog>(Generated);
                if (existing == null)
                {
                    AssetDatabase.CreateAsset(catalog, Generated);
                    catalog = null;
                }
                else
                {
                    EditorUtility.CopySerialized(catalog, existing);
                    EditorUtility.SetDirty(existing);
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"Razgriz registered {ids.Count} catalog prefabs.");
            }
            finally
            {
                if (catalog != null) UnityEngine.Object.DestroyImmediate(catalog);
            }
        }
    }
}
