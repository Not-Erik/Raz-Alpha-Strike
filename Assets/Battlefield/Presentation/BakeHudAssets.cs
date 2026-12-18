#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public static class BakeHudAssets
    {
        private const string Root = "Assets/Battlefield/Presentation/Typography/";

        [MenuItem("Tools/AlphaStrike/Rebuild HUD typography assets")]
        public static void Bake()
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(Root + "Roboto-Regular.ttf");
            var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDF16, 2048, 2048,
                AtlasPopulationMode.Dynamic, true);
            font.name = "Roboto Regular SDF";
            AssetDatabase.CreateAsset(font, Root + "Resources/Roboto Regular SDF.asset");
            font.TryAddCharacters(
                " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                "\u00A0\u2009·×–—−…→←↑↓≥≤★°✓",
                out _);
            font.atlasTexture.name = "Roboto Regular SDF Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
            AssetDatabase.AddObjectToAsset(font.material, font);

            var sprites = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            sprites.name = "Battlefield Inline Icons";
            var spriteProperties = new SerializedObject(sprites);
            spriteProperties.FindProperty("m_Version").stringValue = "1.1.0";
            spriteProperties.FindProperty("m_FaceInfo").boxedValue = font.faceInfo;
            spriteProperties.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(sprites, Root + "Resources/Battlefield Inline Icons.asset");
            const int cell = 96;
            const int width = 768;
            const int height = 480;
            var atlas = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Battlefield Inline Icon Atlas",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[width * height];
            int regularCount = (int)HudIcon.Count;
            for (int index = 0; index <= regularCount; index++)
            {
                bool movement = index == regularCount;
                int left = index % 8 * cell;
                int bottom = index / 8 * cell;
                using var mesh = new VertexHelper();
                if (movement) MovementHex(mesh);
                else HudIcons.Draw(mesh, (HudIcon)index, Vector2.one * (cell / 2), 77, UIVertex.simpleVert, Color.white);
                var triangles = new List<UIVertex>();
                mesh.GetUIVertexStream(triangles);
                Rasterize(pixels, width, cell, left, bottom, triangles);
                var metrics = movement
                    ? new GlyphMetrics(77, 77, 0, 68, 79)
                    : new GlyphMetrics(91, 91, 0, 74, 92);
                var glyph = new TMP_SpriteGlyph((uint)index, metrics, new GlyphRect(left, bottom, cell, cell), 1, 0);
                uint unicode = movement ? 0x2B21u : (uint)(HudIcons.Start + index);
                sprites.spriteGlyphTable.Add(glyph);
                sprites.spriteCharacterTable.Add(new TMP_SpriteCharacter(unicode, sprites, glyph)
                {
                    name = movement ? "Movement hexagon" : ((HudIcon)index).ToString()
                });
            }
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            sprites.spriteSheet = atlas;
            sprites.material = new Material(Shader.Find("TextMeshPro/Sprite")) { name = "Battlefield Inline Icons Material" };
            sprites.material.mainTexture = atlas;
            sprites.UpdateLookupTables();
            AssetDatabase.AddObjectToAsset(atlas, sprites);
            AssetDatabase.AddObjectToAsset(sprites.material, sprites);

            var settings = new SerializedObject(TMP_Settings.instance);
            settings.FindProperty("m_defaultFontAsset").objectReferenceValue = font;
            settings.FindProperty("m_defaultSpriteAsset").objectReferenceValue = sprites;
            settings.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(font);
            EditorUtility.SetDirty(sprites);
            AssetDatabase.SaveAssets();
        }

        private static void MovementHex(VertexHelper mesh)
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3;
                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(Vector2.one * 48 + direction * 36, Color.white, Vector2.zero);
                mesh.AddVert(Vector2.one * 48 + direction * 28, Color.white, Vector2.zero);
                int next = (i + 1) % 6 * 2;
                mesh.AddTriangle(i * 2, next, i * 2 + 1);
                mesh.AddTriangle(next, next + 1, i * 2 + 1);
            }
        }

        private static void Rasterize(Color32[] pixels, int width, int size, int left, int bottom, List<UIVertex> vertices)
        {
            var masks = new ushort[size * size];
            for (int t = 0; t < vertices.Count; t += 3)
            {
                Vector2 a = vertices[t].position, b = vertices[t + 1].position, c = vertices[t + 2].position;
                if (Cross(b - a, c - a) < 0) (b, c) = (c, b);
                int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)));
                int maxX = Mathf.Min(size, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)));
                int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)));
                int maxY = Mathf.Min(size, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)));
                for (int y = minY; y < maxY; y++)
                for (int x = minX; x < maxX; x++)
                for (int sample = 0; sample < 16; sample++)
                {
                    Vector2 p = new(x + (sample % 4 + 0.5f) / 4, y + (sample / 4 + 0.5f) / 4);
                    if (Cross(b - a, p - a) >= 0 && Cross(c - b, p - b) >= 0 && Cross(a - c, p - c) >= 0)
                        masks[y * size + x] |= (ushort)(1 << sample);
                }
            }

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int count = 0;
                for (int mask = masks[y * size + x]; mask != 0; mask &= mask - 1) count++;
                pixels[(y + bottom) * width + x + left] = new Color32(255, 255, 255, (byte)(count * 255 / 16));
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
#endif
