using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    internal struct MechPattern
    {
        internal const int Count = 3;
        public string id;
        public float scale, rotation, x, y;
        public bool linked;

        internal float Scale => scale == 0 ? 1 : scale;
        internal static int Slot(int region) => region switch
        {
            1 => 0, 2 => 1, MechRegionDocument.TertiaryId => 2, _ => -1
        };

        internal static MechPattern[] Read(MechPattern[] values)
        {
            if (values == null) return new MechPattern[Count];
            if (values.Length != Count) throw new InvalidDataException("Expected three armor pattern settings.");
            var copy = (MechPattern[])values.Clone();
            int matches = 0;
            MechPattern anchor = default;
            for (int i = 0; i < copy.Length; i++)
            {
                ref var v = ref copy[i];
                if (string.IsNullOrEmpty(v.id)) v.id = null;
                if (v.id != null && !MechPatternLibrary.ValidId(v.id) ||
                    !float.IsFinite(v.scale) || v.Scale < .1f || v.Scale > 20 ||
                    !float.IsFinite(v.rotation) || Mathf.Abs(v.rotation) > 180 ||
                    !float.IsFinite(v.x) || !float.IsFinite(v.y) || Mathf.Abs(v.x) > 1 || Mathf.Abs(v.y) > 1)
                    throw new InvalidDataException("Invalid armor pattern or transform.");
                if (v.scale == 1) v.scale = 0;
                if (!v.linked) continue;
                if (matches++ == 0) anchor = v;
                else if (!anchor.Equals(v)) throw new InvalidDataException("Linked armor patterns must share a transform.");
            }
            if (matches == 1) throw new InvalidDataException("A pattern group must contain at least two regions.");
            return copy;
        }
    }

    internal sealed class MechPatternLibrary
    {
        internal const string Collection = "MegaMek-0.51.00";
        private const long MaxTileBytes = 512L * 512 * 4 * 4 / 3 + 4;
        internal static string Root => Path.Combine(MechGameplayVisuals.PaintRoot, "Patterns");
        private static MechPatternLibrary local;
        internal static MechPatternLibrary Local
        {
            get
            {
                string root = Root;
                if (local?.root != root) local = new MechPatternLibrary(root);
                return local;
            }
        }
        private readonly string root;
        private readonly long detailBudget;
        private readonly Dictionary<(string Id, bool Preview), (Texture2D Texture, int Uses, long Detail)> active = new();
        private Dictionary<string, string> paths;
        internal long DetailBytes { get; private set; }

        internal MechPatternLibrary(string root, long detailBudget = 64 * 1024 * 1024) =>
            (this.root, this.detailBudget) = (root, detailBudget);

        internal static bool ValidId(string id) =>
            id.Length <= 240 && id.StartsWith(Collection + "/", StringComparison.Ordinal) &&
            !id.Contains('\\') && !id.Any(char.IsControl) &&
            id.Split('/').All(part => part.Length > 0 && part != "." && part != "..") &&
            Extension(id);

        private static bool Extension(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png";

        internal IReadOnlyCollection<string> Entries
        {
            get { Index(); return paths.Keys; }
        }

        internal void RefreshIndex() => paths = null;

        internal static string Name(string id) => string.IsNullOrEmpty(id) ? "Solid / None" :
            Path.GetFileNameWithoutExtension(id);

        private void Index()
        {
            if (paths != null) return;
            paths = new Dictionary<string, string>(StringComparer.Ordinal);
            string directory = Path.Combine(root, Collection);
            if (!Directory.Exists(directory)) return;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                    .Where(Extension).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (ValidId(id)) paths.TryAdd(id, file);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Debug.LogWarning("Could not list the local camouflage library: " + error.Message); }
        }

        internal Texture2D Acquire(string id, bool preview = false)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var key = (id, preview);
            if (active.TryGetValue(key, out var loaded))
            {
                active[key] = (loaded.Texture, loaded.Uses + 1, loaded.Detail);
                return loaded.Texture;
            }
            Index();
            if (!paths.TryGetValue(id, out string path)) return null;
            Texture2D texture = null;
            long detail = 0;
            if (preview || detailBudget - DetailBytes >= MaxTileBytes)
            {
                string derived = Path.Combine(root, "Derived", "SharpV1", preview ? "Preview" : "Model", id + ".png");
                if (File.Exists(derived))
                {
                    texture = Load(derived, id, preview);
                    if (texture != null && !preview)
                    {
                        detail = (long)texture.width * texture.height * 4 * 4 / 3 + 4;
                        if (detail <= detailBudget - DetailBytes) DetailBytes += detail;
                        else
                        {
                            Object.Destroy(texture);
                            texture = null;
                            detail = 0;
                        }
                    }
                }
            }
            texture ??= Load(path, id, preview);
            if (texture != null) active.Add(key, (texture, 1, detail));
            return texture;
        }

        private static Texture2D Load(string path, string id, bool preview)
        {
            Texture2D texture = null;
            try
            {
                if (new FileInfo(path).Length > 8 * 1024 * 1024) return null;
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, !preview)
                {
                    name = id, wrapMode = TextureWrapMode.Repeat,
                    filterMode = preview ? FilterMode.Bilinear : FilterMode.Trilinear, anisoLevel = 2
                };
                if (ImageConversion.LoadImage(texture, File.ReadAllBytes(path), markNonReadable: true))
                    return texture;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Debug.LogWarning("Could not load camouflage " + id + ": " + error.Message); }
            if (texture != null) Object.Destroy(texture);
            return null;
        }

        internal void Release(string id, bool preview = false)
        {
            var key = (id, preview);
            if (id == null || !active.TryGetValue(key, out var loaded)) return;
            if (loaded.Uses > 1) active[key] = (loaded.Texture, loaded.Uses - 1, loaded.Detail);
            else
            {
                active.Remove(key);
                DetailBytes -= loaded.Detail;
                Object.Destroy(loaded.Texture);
            }
        }
    }

    internal sealed class MechPatternBinding : IDisposable
    {
        private static readonly int[] maps = { Shader.PropertyToID("_RegionPattern0"), Shader.PropertyToID("_RegionPattern1"),
            Shader.PropertyToID("_RegionPattern2") };
        private static readonly int[] transforms = { Shader.PropertyToID("_PatternTransform0"), Shader.PropertyToID("_PatternTransform1"),
            Shader.PropertyToID("_PatternTransform2") };
        private static readonly int enabled = Shader.PropertyToID("_PatternEnabled");
        private static readonly int space = Shader.PropertyToID("_PatternSpace");
        private readonly MechPatternLibrary library;
        private readonly string[] ids = new string[MechPattern.Count];
        private readonly Texture2D[] textures = new Texture2D[MechPattern.Count];
        internal bool Active { get; private set; }

        internal MechPatternBinding(MechPatternLibrary library = null) =>
            this.library = library ?? MechPatternLibrary.Local;

        internal void Apply(Material material, MechPattern[] patterns)
        {
            var flags = Vector4.zero;
            for (int i = 0; i < MechPattern.Count; i++)
            {
                var pattern = patterns?[i] ?? default;
                if (ids[i] != pattern.id)
                {
                    library.Release(ids[i]);
                    textures[i] = library.Acquire(pattern.id);
                    ids[i] = textures[i] == null ? null : pattern.id;
                }
                material.SetTexture(maps[i], textures[i] == null ? Texture2D.whiteTexture : textures[i]);
                float angle = pattern.rotation * Mathf.Deg2Rad;
                float repeat = 1 / pattern.Scale;
                material.SetVector(transforms[i], new Vector4(Mathf.Cos(angle) * repeat,
                    Mathf.Sin(angle) * repeat, pattern.x, pattern.y));
                flags[i] = textures[i] == null ? 0 : 1;
            }
            material.SetVector(enabled, flags);
            Active = flags != Vector4.zero;
        }

        internal static void SetSpace(LODGroup group)
        {
            var levels = group.GetLODs();
            var first = levels[0].renderers[0];
            var root = group.transform;
            var bounds = MechGameplayVisuals.TransformBounds(first.transform, first.localBounds, root);
            foreach (var renderer in levels[0].renderers)
                bounds.Encapsulate(MechGameplayVisuals.TransformBounds(renderer.transform, renderer.localBounds, root));
            float span = Mathf.Max(.0001f, Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z));
            var normalized = Matrix4x4.Scale(Vector3.one / span) * Matrix4x4.Translate(-bounds.center) * root.worldToLocalMatrix;
            var block = new MaterialPropertyBlock();
            foreach (var level in levels)
                foreach (var renderer in level.renderers)
                {
                    renderer.GetPropertyBlock(block);
                    block.SetMatrix(space, normalized * renderer.localToWorldMatrix);
                    renderer.SetPropertyBlock(block);
                }
        }

        public void Dispose()
        {
            foreach (string id in ids) library.Release(id);
            Array.Clear(ids, 0, ids.Length);
            Array.Clear(textures, 0, textures.Length);
            Active = false;
        }
    }
}
