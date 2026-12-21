using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechRegionDocument : IDisposable
    {
        [Serializable]
        internal sealed class Definition
        {
            public int id;
            public string name;
            public string color;
        }

        internal const int LegacyRegionCount = 7;
        internal const int TertiaryId = 7;

        internal static readonly Definition[] Definitions =
        {
            new() { id = 0, name = "Unassigned", color = "#808080" },
            new() { id = 1, name = "Primary armor", color = "#FF0000" },
            new() { id = 2, name = "Secondary armor", color = "#00FF00" },
            new() { id = 3, name = "Cockpit", color = "#0000FF" },
            new() { id = 4, name = "Weapons", color = "#FFFF00" },
            new() { id = 5, name = "Mechanical components", color = "#8000FF" },
            new() { id = 6, name = "Exhausts/vents", color = "#FF8000" },
            new() { id = TertiaryId, name = "Tertiary Color", color = "#00FFFF" }
        };

        internal static bool IsSupportedPaletteSize(int length) =>
            length == LegacyRegionCount || length == Definitions.Length;

        private readonly List<(Color32[] Colors, MechPattern[] Patterns)> undo = new();
        private readonly Stack<(Color32[] Colors, MechPattern[] Patterns)> redo = new();
        private readonly MechPatternBinding patterns = new();
        private Material material;
        private Color32[] savedColors;
        private MechPattern[] savedPatterns;
        internal readonly MechPaintDocument Mask;
        internal Texture2D Palette { get; private set; }
        internal Color32[] Colors { get; private set; } = new Color32[Definitions.Length];
        internal MechPattern[] Patterns { get; private set; } = new MechPattern[MechPattern.Count];
        internal bool CanUndoColor => undo.Count > 0;
        internal bool CanRedoColor => redo.Count > 0;

        internal MechRegionDocument(MechPaintSurface surface, Material material)
        {
            Mask = new MechPaintDocument(surface, categorical: true);
            Attach(surface, material);
        }

        internal void Attach(MechPaintSurface surface, Material target)
        {
            if (Mask.Surface == null) Mask.Attach(surface);
            material = target;
            Palette = new Texture2D(Definitions.Length, 2, TextureFormat.RGBA32, false)
            {
                name = "Region colors and legend",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int i = 0; i < Definitions.Length; i++) Palette.SetPixel(i, 1, LegendColor(i));
            material.SetTexture("_RegionIdMap", Mask.Texture);
            material.SetTexture("_RegionPalette", Palette);
            material.SetFloat("_RegionsEnabled", 1);
            UploadColors();
        }

        internal static Color32 LegendColor(int id)
        {
            ColorUtility.TryParseHtmlString(Definitions[id].color, out var color);
            return color;
        }

        internal static Color32 Encode(int id) => id == 0 ? default : new Color32((byte)id, 0, 0, 255);

        internal void MarkColorsSaved() => (savedColors, savedPatterns) = (Colors, Patterns);

        internal bool HasUnsavedColors => savedColors == null
            ? Array.Exists(Colors, color => color.a != 0) || Array.Exists(Patterns, value => !value.Equals(default(MechPattern)))
            : !Colors.AsSpan().SequenceEqual(savedColors) || !Patterns.SequenceEqual(savedPatterns);

        internal void SetView(bool regions, bool unassigned) =>
            material.SetFloat("_RegionView", (regions ? 1 : 0) + (unassigned ? 2 : 0));

        internal bool SetColor(int id, Color32 color)
        {
            var colors = (Color32[])Colors.Clone();
            colors[id] = color;
            return SetColors(colors);
        }

        internal bool SetColors(Color32[] colors) => SetAppearance(colors, Patterns);

        internal bool SetPattern(int slot, MechPattern value)
        {
            var next = (MechPattern[])Patterns.Clone();
            value.linked = next[slot].linked;
            for (int i = 0; i < next.Length; i++)
                if (i == slot || value.linked && next[i].linked) next[i] = value;
            return SetAppearance(Colors, next);
        }

        internal bool TogglePatternLink(int source, int target)
        {
            if (source == target) return false;
            var next = (MechPattern[])Patterns.Clone();
            if (next[source].linked && next[target].linked)
            {
                next[target].linked = false;
                if (next.Count(pattern => pattern.linked) == 1) next[source].linked = false;
            }
            else
            {
                var selected = next[source];
                selected.linked = true;
                for (int i = 0; i < next.Length; i++)
                    if (i == source || i == target || next[i].linked) next[i] = selected;
            }
            return SetAppearance(Colors, next);
        }

        internal bool SetAppearance(Color32[] colors, MechPattern[] next)
        {
            colors ??= new Color32[Definitions.Length];
            if (colors.Length != Definitions.Length) throw new ArgumentException("Invalid region color count.");
            next = MechPattern.Read(next);
            if (Colors.SequenceEqual(colors) && Patterns.SequenceEqual(next)) return false;
            if (undo.Count == 24) undo.RemoveAt(0);
            undo.Add((Colors, Patterns));
            redo.Clear();
            Colors = (Color32[])colors.Clone();
            Patterns = next;
            UploadColors();
            return true;
        }

        internal bool UndoColor()
        {
            if (!CanUndoColor) return false;
            redo.Push((Colors, Patterns));
            (Colors, Patterns) = undo[^1];
            undo.RemoveAt(undo.Count - 1);
            UploadColors();
            return true;
        }

        internal bool RedoColor()
        {
            if (!CanRedoColor) return false;
            undo.Add((Colors, Patterns));
            (Colors, Patterns) = redo.Pop();
            UploadColors();
            return true;
        }

        private void UploadColors()
        {
            if (material == null) return;
            for (int i = 0; i < Definitions.Length; i++) Palette.SetPixel(i, 0, Colors[i]);
            Palette.Apply(false);
            patterns.Apply(material, Patterns);
        }

        internal void Detach()
        {
            Mask.Detach();
            patterns.Dispose();
            UnityEngine.Object.Destroy(Palette);
            Palette = null;
            material = null;
        }

        public void Dispose() => Detach();
    }

    internal sealed class MechRegionTemplates
    {
        internal const string DefaultName = "default";
        private const string Encoding = "RGBA8-red-byte-linear";
        private string UvVersion => $"lod0-uv0-{resolution}-v1";

        [Serializable]
        private sealed class Metadata
        {
            public int version;
            public string chassisId;
            public string assetId;
            public string uvVersion;
            public string encoding;
            public string pngSha256;
            public int width;
            public int height;
            public MechRegionDocument.Definition[] regions;
        }

        private readonly string chassisId;
        private readonly string assetId;
        private readonly int resolution;
        internal string Folder { get; }

        internal MechRegionTemplates(string paintFolder, string chassisId, string assetId, int resolution = MechPaintSurface.Size)
        {
            Folder = Path.Combine(paintFolder, "Regions");
            this.chassisId = chassisId;
            this.assetId = assetId;
            this.resolution = resolution;
        }

        internal bool HasDefault => Directory.Exists(TemplateFolder(DefaultName));

        internal void Save(string name, MechPaintDocument mask) => Save(name, mask.Texture);

        internal void Save(string name, Texture2D mask)
        {
            byte[] bytes = ImageConversion.EncodeToPNG(mask);
            var meta = new Metadata
            {
                version = 1, chassisId = chassisId, assetId = assetId, uvVersion = UvVersion, encoding = Encoding,
                pngSha256 = MechPaintSchemes.Hash(bytes), width = resolution, height = resolution,
                regions = MechRegionDocument.Definitions
            };
            MechPaintSchemes.WritePair(TemplateFolder(name), "regions.png", bytes, "regions.json", JsonUtility.ToJson(meta, true));
        }

        internal Color32[] Load(string name)
        {
            string directory = TemplateFolder(name);
            string json = Path.Combine(directory, "regions.json");
            string file = Path.Combine(directory, "regions.png");
            if (new FileInfo(json).Length > 8192 || new FileInfo(file).Length > 4L * resolution * resolution + 2 * 1024 * 1024)
                throw new InvalidDataException("Region template files exceed the supported size.");
            var meta = JsonUtility.FromJson<Metadata>(File.ReadAllText(json));
            if (meta == null || meta.version != 1 || meta.chassisId != chassisId || meta.assetId != assetId ||
                meta.uvVersion != UvVersion || meta.encoding != Encoding || meta.width != resolution ||
                meta.height != resolution || !MatchDefinitions(meta.regions))
                throw new InvalidDataException("This region template does not match this chassis, UV version or region definitions.");

            byte[] png = File.ReadAllBytes(file);
            if (MechPaintSchemes.Hash(png) != meta.pngSha256 || !ValidatePng(png))
                throw new InvalidDataException("Expected an RGBA8 region PNG with no color-space chunks.");
            var decoded = MechPaintDocument.NewTexture(resolution, categorical: true);
            try
            {
                if (!ImageConversion.LoadImage(decoded, png)) throw new InvalidDataException("Could not decode region PNG.");
                var pixels = decoded.GetPixels32();
                if (pixels.Any(pixel => pixel.r >= meta.regions.Length ||
                    !pixel.Equals(MechRegionDocument.Encode(pixel.r))))
                    throw new InvalidDataException("Region PNG contains invalid categorical IDs.");
                return pixels;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(decoded);
                else UnityEngine.Object.DestroyImmediate(decoded);
            }
        }

        private static bool MatchDefinitions(MechRegionDocument.Definition[] regions)
        {
            var expected = MechRegionDocument.Definitions;
            return regions != null && MechRegionDocument.IsSupportedPaletteSize(regions.Length) &&
                regions.Zip(expected, (a, b) => a != null && a.id == b.id && a.name == b.name).All(match => match);
        }

        private bool ValidatePng(byte[] png)
        {
            if (png.Length < 45 || Read(0) != 0x89504e47 || Read(4) != 0x0d0a1a0a || Read(8) != 13 ||
                Read(12) != 0x49484452 || Read(16) != resolution || Read(20) != resolution ||
                png[24] != 8 || png[25] != 6) return false;
            bool imageData = false;
            for (int offset = 33; offset <= png.Length - 12;)
            {
                uint length = Read(offset);
                if (length > png.Length - offset - 12) return false;
                uint tag = Read(offset + 4);
                offset += (int)length + 12;
                if (tag == 0x49454e44) return imageData && length == 0 && offset == png.Length;
                if (tag != 0x49444154) return false;
                imageData = true;
            }
            return false;

            uint Read(int at) => (uint)png[at] << 24 | (uint)png[at + 1] << 16 | (uint)png[at + 2] << 8 | png[at + 3];
        }

        private string TemplateFolder(string name) => Path.Combine(Folder, MechPaintSchemes.FolderName("template-", name));
    }
}
