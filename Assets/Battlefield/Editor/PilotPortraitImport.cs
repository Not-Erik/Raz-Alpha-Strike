using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AlphaStrike.Battlefield.Editor
{
    public sealed class PilotPortraitImport : AssetPostprocessor, IPreprocessBuildWithReport
    {
        private const string Destination = "Assets/Battlefield/Presentation/Resources/AlphaStrikePortraitCollection";
        private const string Source = "Library/PortraitCollectionSource/Assets/AlphaStrike/Portraits";

        [MenuItem("AlphaStrike/Import Pilot Portrait Collection")]
        public static void Import()
        {
            if (!File.Exists(Source + "/Definitions/portrait_catalog.json"))
                throw new FileNotFoundException("Extract the portrait archive into Library/PortraitCollectionSource.");
            foreach (string folder in new[] { "Art", "Definitions", "Shaders" })
                foreach (string file in Directory.GetFiles(Path.Combine(Source, folder), "*", SearchOption.AllDirectories))
                {
                    string destination = Path.Combine(Destination, Path.GetRelativePath(Source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(file, destination, overwrite: true);
                }
            AssetDatabase.Refresh();
        }

        [Serializable] private sealed class BuildCatalog
        {
            public int spriteLayerCount;
            public BuildLayer[] assets;
        }

        [Serializable] private sealed class BuildLayer
        {
            public string sprite, mask;
        }

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(Destination + "/Definitions/portrait_catalog.json");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Destination + "/Shaders/PortraitRecolor.shader");
            var catalog = json == null ? null : JsonUtility.FromJson<BuildCatalog>(json.text);
            if (shader == null || catalog?.assets == null || catalog.spriteLayerCount == 0 ||
                catalog.assets.Length != catalog.spriteLayerCount)
                throw new BuildFailedException("Pilot portraits missing or incomplete. Run AlphaStrike > Import Pilot Portrait Collection.");
            foreach (var asset in catalog.assets)
                if (AssetDatabase.LoadAssetAtPath<Sprite>(Destination + "/" + asset.sprite) == null ||
                    AssetDatabase.LoadAssetAtPath<Texture2D>(Destination + "/" + asset.mask) == null)
                    throw new BuildFailedException("Pilot portrait sprite or mask missing for " + asset.sprite + ". Reimport the portrait collection.");
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Destination + "/Art/", System.StringComparison.Ordinal)) return;
            bool mask = assetPath.EndsWith("_mask.png", System.StringComparison.OrdinalIgnoreCase);
            var settings = (TextureImporter)assetImporter;
            settings.textureType = mask ? TextureImporterType.Default : TextureImporterType.Sprite;
            settings.spriteImportMode = SpriteImportMode.Single;
            settings.sRGBTexture = !mask;
            settings.alphaSource = mask ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            settings.alphaIsTransparency = !mask;
            settings.isReadable = false;
            settings.mipmapEnabled = false;
            settings.npotScale = TextureImporterNPOTScale.None;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.filterMode = FilterMode.Bilinear;
            settings.maxTextureSize = 512;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            if (!mask)
            {
                var sprite = new TextureImporterSettings();
                settings.ReadTextureSettings(sprite);
                sprite.spriteMeshType = SpriteMeshType.FullRect;
                sprite.spriteAlignment = (int)SpriteAlignment.Center;
                sprite.spritePivot = new Vector2(.5f, .5f);
                settings.SetTextureSettings(sprite);
            }
        }
    }
}
