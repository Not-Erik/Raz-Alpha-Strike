using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield.Editor
{
    public sealed class StaticTerrainImport : AssetPostprocessor
    {
        private const string Source = "Library/StaticTerrainSource/Assets";
        private const string Output = "Assets/Battlefield/Presentation/Resources/StaticTerrain";

        [MenuItem("Tools/AlphaStrike/Import Static Terrain Pack")]
        public static void Import()
        {
            foreach (string folder in new[] { "RazgrizGrass", "RazgrizTerrain" })
            {
                string origin = Path.Combine(Source, folder);
                if (!Directory.Exists(origin)) throw new DirectoryNotFoundException("Extract the static terrain archive into Library/StaticTerrainSource.");
                foreach (string file in Directory.GetFiles(origin, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine("Assets", Path.GetRelativePath(Source, file));
                    if (File.Exists(target))
                    {
                        if (!File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(file)))
                            throw new IOException("The source and existing asset differ: " + target);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target);
                }
            }
            AssetDatabase.Refresh();
        }

        [MenuItem("Tools/AlphaStrike/Register Static Terrain Pack")]
        public static void Register()
        {
            var renderer = TypeCache.GetTypesDerivedFrom<MonoBehaviour>().SingleOrDefault(type => type.FullName == "Razgriz.Grass.StaticMeadowRenderer");
            var shader = Shader.Find("Razgriz/Static Meadow Grass");
            if (renderer == null || shader == null) throw new InvalidOperationException("Import the static terrain pack and allow Unity to compile it first.");
            Directory.CreateDirectory(Output);
            AssetDatabase.Refresh();
            string materialPath = Output + "/Static Meadow Grass.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader) { enableInstancing = true };
                AssetDatabase.CreateAsset(material, materialPath);
            }
            string prefabPath = Output + "/Static Meadow.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                var instance = new GameObject("Static Meadow");
                try
                {
                    var component = instance.AddComponent(renderer);
                    var settings = new SerializedObject(component);
                    settings.FindProperty("grassMaterial").objectReferenceValue = material;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    prefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            const string catalogPath = Output + "/RazgrizStaticTerrain.asset";
            var assets = AssetDatabase.LoadAssetAtPath<StaticTerrainAssets>(catalogPath);
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<StaticTerrainAssets>();
                AssetDatabase.CreateAsset(assets, catalogPath);
            }
            assets.Grass = Texture("Assets/RazgrizGrass/Textures/MeadowAlbedo.png");
            assets.Rough = Texture("Assets/RazgrizTerrain/Textures/Rough_Albedo.png");
            assets.Water = Texture("Assets/RazgrizTerrain/Textures/Water_Albedo.png");
            assets.Desert = Texture("Assets/RazgrizTerrain/Textures/Desert_Albedo.png");
            assets.MeadowPrefab = prefab;
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
        }

        private static Texture2D Texture(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path) ??
            throw new FileNotFoundException("Static terrain texture missing", path);

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/RazgrizGrass/Textures/", StringComparison.Ordinal) &&
                !assetPath.StartsWith("Assets/RazgrizTerrain/Textures/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
        }
    }
}
