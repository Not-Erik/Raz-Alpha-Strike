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
            RefreshFraming();
        }

        [MenuItem("AlphaStrike/Refresh Pilot Portrait Framing")]
        public static void RefreshFraming()
        {
            var catalog = JsonUtility.FromJson<BuildCatalog>(File.ReadAllText(Destination + "/Definitions/portrait_catalog.json"));
            var layers = new System.Collections.Generic.List<Framing>();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (var asset in catalog.assets)
                {
                    if (asset.category == "Clothing") continue;
                    if (!texture.LoadImage(File.ReadAllBytes(Destination + "/" + asset.sprite)))
                        throw new InvalidDataException("Cannot read portrait " + asset.sprite);
                    var pixels = texture.GetPixels32();
                    int width = texture.width, height = texture.height;
                    // The base art contains the torso. Keep the neck and upper clothing in the face frame.
                    int bottom = asset.category == "Bases" ? Mathf.FloorToInt(height * .28f) : 0;
                    int left = width, right = 0, top = 0;
                    int lowest = height;
                    for (int y = bottom; y < height; y++)
                        for (int x = 0; x < width; x++)
                        {
                            if (pixels[y * width + x].a < 8) continue;
                            left = Mathf.Min(left, x);
                            right = Mathf.Max(right, x + 1);
                            lowest = Mathf.Min(lowest, y);
                            top = Mathf.Max(top, y + 1);
                        }
                    if (right > left && top > lowest)
                        layers.Add(new Framing { id = asset.id, bounds = Rect.MinMaxRect(
                            (float)left / width, (float)lowest / height, (float)right / width, (float)top / height) });
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
            File.WriteAllText(Destination + "/Definitions/portrait_framing.json",
                JsonUtility.ToJson(new FramingCatalog { layers = layers.ToArray() }));
            AssetDatabase.Refresh();
        }

        [Serializable] private sealed class FramingCatalog
        {
            public Framing[] layers;
        }

        [Serializable] private sealed class Framing
        {
            public string id;
            public Rect bounds;
        }

        [Serializable] private sealed class BuildCatalog
        {
            public int spriteLayerCount;
            public BuildLayer[] assets;
        }

        [Serializable] private sealed class BuildLayer
        {
            public string id, category, sprite, mask;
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
