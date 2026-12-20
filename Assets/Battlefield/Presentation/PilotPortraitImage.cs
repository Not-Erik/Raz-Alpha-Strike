using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PilotPortraitImage : RawImage
    {
        private PortraitLayerChoice[] appearance;
        private string factionBorn;
        private PilotPortraitCache.Entry entry;

        internal void Bind(PortraitLayerChoice[] next, string birthplace)
        {
            appearance = next;
            factionBorn = birthplace;
            if (isActiveAndEnabled) Display();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Display();
        }

        protected override void OnDisable()
        {
            Release();
            base.OnDisable();
        }

        private void Display()
        {
            if (appearance == null) return;
            var next = PilotPortraitCache.Acquire(appearance, factionBorn);
            Release();
            entry = next;
            texture = entry.Texture;
            uvRect = entry.Headshot;
        }

        private void Release()
        {
            texture = null;
            if (entry != null) PilotPortraitCache.Release(entry);
            entry = null;
        }
    }

    internal static class PilotPortraitCache
    {
        internal sealed class Entry
        {
            internal RenderTexture Texture;
            internal Rect Headshot;
            internal int Users;
            internal long LastUse;
        }

        private const int IdleLimit = 48, SourceLimit = 24, Size = 256;
        private static readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
        private static readonly Dictionary<PortraitCollection.Asset, (Texture2D Art, Texture2D Mask, long Use)> sources = new();
        private static Material compositor;
        private static long clock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            foreach (var entry in entries.Values) Destroy(entry.Texture);
            entries.Clear();
            sources.Clear();
            Destroy(compositor);
            compositor = null;
            clock = 0;
        }

        internal static Entry Acquire(PortraitLayerChoice[] appearance, string factionBorn = null)
        {
            var catalog = PortraitCatalog.Shared;
            var visible = catalog.Collection.Composition(appearance, factionBorn);
            var colors = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in appearance)
                if (part.LayerId.StartsWith(PortraitCollection.ColorPrefix, StringComparison.Ordinal))
                    colors[part.LayerId.Substring(PortraitCollection.ColorPrefix.Length)] = part.ColorId;
            // Hidden equipment contributes neither art nor colors to the cache key.
            var key = new System.Text.StringBuilder();
            foreach (var asset in visible)
            {
                key.Append(asset.id).Append(':');
                foreach (var slot in asset.slots) key.Append(colors.GetValueOrDefault(slot)).Append(',');
                key.Append(';');
            }
            string signature = key.ToString();
            if (!entries.TryGetValue(signature, out var entry) || !entry.Texture.IsCreated())
            {
                var baked = Bake(catalog, visible, colors);
                if (entry == null) entries.Add(signature, entry = new Entry());
                else Destroy(entry.Texture);
                entry.Texture = baked;
                entry.Headshot = catalog.Collection.HeadshotFrame(visible);
            }
            entry.Users++;
            entry.LastUse = ++clock;
            return entry;
        }

        internal static void Release(Entry entry)
        {
            entry.Users--;
            if (entries.Count <= IdleLimit) return;
            string oldest = null;
            long age = long.MaxValue;
            foreach (var pair in entries)
                if (pair.Value.Users == 0 && pair.Value.LastUse < age)
                    (oldest, age) = (pair.Key, pair.Value.LastUse);
            if (oldest == null) return;
            Destroy(entries[oldest].Texture);
            entries.Remove(oldest);
        }

        private static RenderTexture Bake(PortraitCatalog catalog, PortraitCollection.Asset[] layers, Dictionary<string, string> colors)
        {
            var target = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                { name = "Cached pilot portrait", antiAliasing = 1, filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp, useMipMap = true, autoGenerateMips = false };
            var prior = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            try
            {
                RenderTexture.active = target;
                GL.sRGBWrite = linear;
                Color background = PortraitCollection.Background;
                GL.Clear(false, true, linear ? background.linear : background);
                if (compositor == null)
                {
                    compositor = new Material(Resources.Load<Shader>(PortraitCollection.ResourcePath + "Shaders/PortraitRecolor"));
                    compositor.SetInt("_ColorMask", (int)(UnityEngine.Rendering.ColorWriteMask.Red |
                        UnityEngine.Rendering.ColorWriteMask.Green | UnityEngine.Rendering.ColorWriteMask.Blue));
                }
                foreach (var asset in layers)
                {
                    var (art, mask, _) = Load(asset);
                    if (art == null || mask == null) continue;
                    compositor.SetTexture("_MaskTex", mask);
                    compositor.SetFloat("_Midtone", asset.midtone);
                    compositor.SetFloat("_HighlightStrength", asset.highlightStrength);
                    for (int i = 0; i < asset.slots.Length; i++)
                        compositor.SetColor(Tints[i], catalog.Tint(colors.GetValueOrDefault(asset.slots[i])));
                    Graphics.Blit(art, target, compositor, 0);
                }
                target.GenerateMips();
                return target;
            }
            finally
            {
                GL.sRGBWrite = srgb;
                RenderTexture.active = prior;
            }
        }

        private static readonly int[] Tints = { Shader.PropertyToID("_Tint1"), Shader.PropertyToID("_Tint2"), Shader.PropertyToID("_Tint3") };

        private static (Texture2D Art, Texture2D Mask, long Use) Load(PortraitCollection.Asset asset)
        {
            if (!sources.TryGetValue(asset, out var hit))
            {
                if (sources.Count >= SourceLimit)
                {
                    PortraitCollection.Asset oldest = null;
                    long age = long.MaxValue;
                    foreach (var pair in sources)
                        if (pair.Value.Use < age) (oldest, age) = (pair.Key, pair.Value.Use);
                    var old = sources[oldest];
                    if (old.Art != null) Resources.UnloadAsset(old.Art);
                    if (old.Mask != null) Resources.UnloadAsset(old.Mask);
                    sources.Remove(oldest);
                }
                hit.Art = Resources.Load<Texture2D>(asset.TextureKey(asset.sprite));
                hit.Mask = Resources.Load<Texture2D>(asset.TextureKey(asset.mask));
            }
            hit.Use = ++clock;
            return sources[asset] = hit;
        }

        private static void Destroy(UnityEngine.Object resource)
        {
            if (resource != null) UnityEngine.Object.Destroy(resource);
        }
    }
}
