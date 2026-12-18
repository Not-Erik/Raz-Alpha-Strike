using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield.Editor
{
    public static class ParallaxTerrainRegistration
    {
        [MenuItem("Tools/AlphaStrike/Register Minimal Parallax Terrain")]
        public static void Register()
        {
            const string root = "Assets/RazgrizParallaxTerrain/Materials";
            const string output = "Assets/Battlefield/Presentation/Resources/ParallaxTerrain";
            var materials = AssetDatabase.FindAssets("t:Material", new[] { root }).Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => new ParallaxTerrainLibrary.Entry
                {
                    id = Path.GetFileNameWithoutExtension(path),
                    material = AssetDatabase.LoadAssetAtPath<Material>(path)
                }).ToArray();
            if (materials.Length == 0) throw new InvalidOperationException("Create materials with the Razgriz setup menu first.");
            Directory.CreateDirectory(output);
            AssetDatabase.Refresh();
            const string path = output + "/Library.asset";
            var library = AssetDatabase.LoadAssetAtPath<ParallaxTerrainLibrary>(path);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<ParallaxTerrainLibrary>();
                AssetDatabase.CreateAsset(library, path);
            }
            library.materials = materials;
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
        }
    }
}
