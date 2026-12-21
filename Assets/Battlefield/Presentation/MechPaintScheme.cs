using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPaintDocument : IDisposable
    {
        private const int HistoryLimit = 24;
        private readonly struct PixelChange
        {
            internal readonly int Index;
            internal readonly Color32 Before;
            internal readonly Color32 After;
            internal PixelChange(int index, Color32 before, Color32 after) =>
                (Index, Before, After) = (index, before, after);
        }

        private readonly List<PixelChange[]> undo = new();
        private readonly Stack<PixelChange[]> redo = new();
        private readonly Color32[] paint;
        private Color32[] display;
        private Color32[] saved;
        private readonly List<PixelChange> stroke = new();
        private readonly HashSet<int> strokeFaces = new();
        private readonly bool categorical;
        private Color32 strokeColor;
        internal MechPaintSurface Surface { get; private set; }
        internal Texture2D Texture { get; private set; }
        internal bool CanUndo => undo.Count > 0;
        internal bool CanRedo => redo.Count > 0;

        internal MechPaintDocument(MechPaintSurface surface, bool categorical = false)
        {
            this.categorical = categorical;
            paint = new Color32[surface.Owners.Length];
            Attach(surface);
        }

        internal void Attach(MechPaintSurface surface)
        {
            Surface = surface;
            display = new Color32[paint.Length];
            Texture = NewTexture(surface.Resolution, categorical);
            Texture.name = categorical ? "Runtime region IDs" : "Runtime miniature paint";
            Upload();
        }

        internal void MarkSaved() => saved = (Color32[])paint.Clone();

        internal bool HasUnsavedChanges => saved == null
            ? Array.Exists(paint, pixel => pixel.a != 0)
            : !paint.AsSpan().SequenceEqual(saved);

        internal static Texture2D NewTexture(int resolution, bool categorical = false) =>
            new(resolution, resolution, TextureFormat.RGBA32, false, categorical)
            {
                filterMode = categorical ? FilterMode.Point : FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

        internal bool Apply(IReadOnlyList<int> faces, bool entire, Color32 color)
        {
            var changes = new List<PixelChange>();
            if (entire)
            {
                for (int i = 0; i < paint.Length; i++)
                    if (Surface.Owners[i] >= 0) Set(i, color, changes);
            }
            else
            {
                foreach (int face in faces) PaintFace(face, color, changes);
            }
            return Commit(changes);
        }

        internal void BeginStroke(Color32 color)
        {
            EndStroke();
            strokeColor = color;
        }

        internal void PaintStroke(IEnumerable<int> faces)
        {
            int before = stroke.Count;
            foreach (int face in faces)
                if (strokeFaces.Add(face)) PaintFace(face, strokeColor, stroke);
            if (before != stroke.Count) Upload();
        }

        internal bool EndStroke()
        {
            bool changed = Commit(stroke, false);
            stroke.Clear();
            strokeFaces.Clear();
            return changed;
        }

        private void PaintFace(int face, Color32 color, List<PixelChange> changes)
        {
            foreach (int pixel in Surface.TexelSpan(face)) Set(pixel, color, changes);
        }

        internal bool Replace(Color32[] colors)
        {
            if (colors != null && colors.Length != paint.Length) throw new ArgumentException("Invalid paint resolution.");
            var changes = new List<PixelChange>();
            for (int i = 0; i < paint.Length; i++)
                if (Surface.Owners[i] >= 0)
                {
                    Color32 color = colors == null ? default : colors[i];
                    Set(i, color.a == 0 ? default : color, changes);
                }
            return Commit(changes);
        }

        internal bool Undo()
        {
            if (!CanUndo) return false;
            var changes = undo[^1];
            undo.RemoveAt(undo.Count - 1);
            foreach (var change in changes) paint[change.Index] = change.Before;
            redo.Push(changes);
            Upload();
            return true;
        }

        internal bool Redo()
        {
            if (!CanRedo) return false;
            var changes = redo.Pop();
            foreach (var change in changes) paint[change.Index] = change.After;
            undo.Add(changes);
            Upload();
            return true;
        }

        private void Set(int i, Color32 color, List<PixelChange> changes)
        {
            if (paint[i].Equals(color)) return;
            changes.Add(new PixelChange(i, paint[i], color));
            paint[i] = color;
        }

        private bool Commit(List<PixelChange> changes, bool upload = true)
        {
            if (changes.Count == 0) return false;
            if (undo.Count == HistoryLimit) undo.RemoveAt(0);
            undo.Add(changes.ToArray());
            redo.Clear();
            if (upload) Upload();
            return true;
        }

        private void Upload()
        {
            Array.Copy(paint, display, paint.Length);
            if (!categorical) DilatePaint();
            for (int pixel = 0; pixel < paint.Length; pixel++)
            {
                int source = Surface.Padding[pixel];
                if (source >= 0) display[pixel] = display[source];
            }
            Texture.SetPixels32(display);
            Texture.Apply(false);
        }

        private void DilatePaint()
        {
            for (int pixel = 0; pixel < paint.Length; pixel++)
            {
                if (paint[pixel].a == 0) continue;
                // Dilate RGB underneath transparent texels within a chart for straight-alpha
                // bilinear sampling. Coverage itself stays unchanged inside the island.
                Color32 transparent = paint[pixel];
                transparent.a = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int other = Surface.Offset(pixel, dx, dy);
                        if (other >= 0 && paint[other].a == 0 && Surface.Owners[other] == Surface.Owners[pixel])
                            display[other] = transparent;
                    }
            }
        }

        internal void Detach()
        {
            UnityEngine.Object.Destroy(Texture);
            Texture = null;
            Surface = null;
            display = null;
        }

        public void Dispose() => Detach();
    }

    internal sealed class MechPaintSchemes
    {
        [Serializable]
        private sealed class Metadata
        {
            public int version;
            public string name;
            public string chassisId;
            public string assetId;
            public string pngSha256;
            public int width;
            public int height;
            public string colorSpace;
            public string[] regionColors;
            public MechPattern[] patterns;
        }

        private static readonly Regex NameRule = new(@"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,39}\z", RegexOptions.CultureInvariant);
        private readonly string chassisId;
        private readonly string assetId;
        private readonly int resolution;
        internal string Folder { get; }

        internal MechPaintSchemes(string root, string chassisId, string assetId, int resolution = MechPaintSurface.Size)
        {
            this.chassisId = chassisId;
            this.assetId = assetId;
            this.resolution = resolution;
            Folder = Path.Combine(root, chassisId);
        }

        internal string[] Names() => Directory.Exists(Folder)
            ? Directory.GetDirectories(Folder, "scheme-*").Select(Path.GetFileName)
                .Select(name => name.Substring("scheme-".Length)).OrderBy(name => name, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

        internal void Save(string input, MechPaintDocument document, Color32[] regionColors = null, MechPattern[] patterns = null)
        {
            if (patterns != null && !Array.Exists(patterns, pattern => !pattern.Equals(default(MechPattern)))) patterns = null;
            if (patterns != null)
            {
                patterns = MechPattern.Read(patterns);
                regionColors ??= new Color32[MechRegionDocument.Definitions.Length];
            }
            string name = input.Trim();
            string destination = SchemeFolder(name);
            byte[] png = ImageConversion.EncodeToPNG(document.Texture);
            var meta = new Metadata
            {
                version = patterns != null ? 3 : regionColors == null ? 1 : 2, name = name, chassisId = chassisId, assetId = assetId,
                pngSha256 = Hash(png), width = resolution, height = resolution, colorSpace = "sRGB",
                regionColors = regionColors == null ? null : Array.ConvertAll(regionColors, value => ColorUtility.ToHtmlStringRGBA(value)),
                patterns = patterns
            };
            WritePair(destination, "paint.png", png, "scheme.json", JsonUtility.ToJson(meta, true));
        }

        internal static void WritePair(string destination, string pngName, byte[] png, string jsonName, string json)
        {
            string scratch = Path.Combine(Path.GetDirectoryName(destination), ".write-" + Guid.NewGuid().ToString("N"));
            string backup = scratch + "-old";
            Directory.CreateDirectory(scratch);
            try
            {
                File.WriteAllBytes(Path.Combine(scratch, pngName), png);
                File.WriteAllText(Path.Combine(scratch, jsonName), json);
                if (Directory.Exists(destination)) Directory.Move(destination, backup);
                try
                {
                    Directory.Move(scratch, destination);
                }
                catch
                {
                    if (Directory.Exists(backup)) Directory.Move(backup, destination);
                    throw;
                }
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
            }
            finally
            {
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            }
        }

        internal Color32[] Load(string input) => Load(input, out _);

        internal Color32[] Load(string input, out Color32[] regionColors) => Load(input, out regionColors, out _);

        internal Color32[] Load(string input, out Color32[] regionColors, out MechPattern[] patterns)
        {
            regionColors = null;
            patterns = null;
            string directory = SchemeFolder(input.Trim());
            string json = Path.Combine(directory, "scheme.json");
            string file = Path.Combine(directory, "paint.png");
            if (new FileInfo(json).Length > 4096 || new FileInfo(file).Length > 4L * resolution * resolution + 2 * 1024 * 1024)
                throw new InvalidDataException("Scheme files exceed the supported size.");
            var meta = JsonUtility.FromJson<Metadata>(File.ReadAllText(json));
            if (meta == null || (meta.version < 1 || meta.version > 3) || meta.chassisId != chassisId || meta.assetId != assetId ||
                meta.width != resolution || meta.height != resolution || meta.colorSpace != "sRGB")
                throw new InvalidDataException("This scheme does not match this chassis and paint asset.");

            if (meta.version >= 2)
            {
                if (meta.regionColors == null || !MechRegionDocument.IsSupportedPaletteSize(meta.regionColors.Length))
                    throw new InvalidDataException("Invalid scheme region palette.");
                regionColors = new Color32[MechRegionDocument.Definitions.Length];
                for (int i = 0; i < meta.regionColors.Length; i++)
                {
                    string value = meta.regionColors[i];
                    if (value == null || value.Length != 8 || !ColorUtility.TryParseHtmlString("#" + value, out var color) ||
                        (color.a != 0 && color.a != 1)) throw new InvalidDataException("Invalid scheme region color.");
                    regionColors[i] = color;
                }
            }
            if (meta.version == 3)
            {
                if (meta.patterns == null || meta.patterns.Length != MechPattern.Count)
                    throw new InvalidDataException("Missing armor pattern settings.");
                patterns = MechPattern.Read(meta.patterns);
            }
            byte[] png = File.ReadAllBytes(file);
            if (png.Length < 33 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                BigEndian(16) != resolution || BigEndian(20) != resolution ||
                png[24] != 8 || png[25] != 6 || Hash(png) != meta.pngSha256)
                throw new InvalidDataException("The paint PNG does not match the scheme metadata.");
            var decoded = MechPaintDocument.NewTexture(resolution);
            try
            {
                if (!ImageConversion.LoadImage(decoded, png)) throw new InvalidDataException("Could not decode paint PNG.");
                return decoded.GetPixels32();
            }
            finally
            {
                UnityEngine.Object.Destroy(decoded);
            }

            int BigEndian(int at) => png[at] << 24 | png[at + 1] << 16 | png[at + 2] << 8 | png[at + 3];
        }

        private string SchemeFolder(string name) => Path.Combine(Folder, FolderName("scheme-", name));

        internal static string FolderName(string prefix, string input)
        {
            string name = input.Trim();
            if (!NameRule.IsMatch(name)) throw new ArgumentException("Use 1–40 letters, numbers, spaces, hyphens or underscores.");
            return prefix + name.ToLowerInvariant();
        }

        internal static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
