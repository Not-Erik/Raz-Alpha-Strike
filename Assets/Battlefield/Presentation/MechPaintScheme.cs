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
        private readonly Color32[] paint = new Color32[MechPaintSurface.PixelCount];
        private readonly Color32[] display = new Color32[MechPaintSurface.PixelCount];
        private readonly List<PixelChange> stroke = new();
        private readonly HashSet<int> strokeFaces = new();
        private Color32 strokeColor;
        internal MechPaintSurface Surface { get; }
        internal Texture2D Texture { get; } = NewTexture();
        internal bool CanUndo => undo.Count > 0;
        internal bool CanRedo => redo.Count > 0;

        internal MechPaintDocument(MechPaintSurface surface)
        {
            Surface = surface;
            Texture.name = "Runtime miniature paint";
            Upload();
        }

        internal static Texture2D NewTexture() =>
            new(MechPaintSurface.Size, MechPaintSurface.Size, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Bilinear,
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
            foreach (int pixel in Surface.Texels(face)) Set(pixel, color, changes);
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
                        int other = MechPaintSurface.Offset(pixel, dx, dy);
                        if (other >= 0 && paint[other].a == 0 && Surface.Owners[other] == Surface.Owners[pixel])
                            display[other] = transparent;
                    }
            }
            for (int pixel = 0; pixel < paint.Length; pixel++)
            {
                int source = Surface.Padding[pixel];
                if (source >= 0) display[pixel] = display[source];
            }
            Texture.SetPixels32(display);
            Texture.Apply(false);
        }

        public void Dispose() => UnityEngine.Object.Destroy(Texture);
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
        }

        private static readonly Regex NameRule = new(@"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,39}\z", RegexOptions.CultureInvariant);
        private readonly string chassisId;
        private readonly string assetId;
        internal string Folder { get; }

        internal MechPaintSchemes(string root, string chassisId, string assetId)
        {
            this.chassisId = chassisId;
            this.assetId = assetId;
            Folder = Path.Combine(root, chassisId);
        }

        internal string[] Names() => Directory.Exists(Folder)
            ? Directory.GetDirectories(Folder, "scheme-*").Select(Path.GetFileName)
                .Select(name => name.Substring("scheme-".Length)).OrderBy(name => name, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

        internal void Save(string input, MechPaintDocument document)
        {
            string name = input.Trim();
            string destination = SchemeFolder(name);
            string scratch = Path.Combine(Folder, ".write-" + Guid.NewGuid().ToString("N"));
            string backup = scratch + "-old";
            Directory.CreateDirectory(scratch);
            try
            {
                byte[] png = ImageConversion.EncodeToPNG(document.Texture);
                File.WriteAllBytes(Path.Combine(scratch, "paint.png"), png);
                File.WriteAllText(Path.Combine(scratch, "scheme.json"), JsonUtility.ToJson(new Metadata
                {
                    version = 1, name = name, chassisId = chassisId, assetId = assetId,
                    pngSha256 = Hash(png), width = MechPaintSurface.Size, height = MechPaintSurface.Size, colorSpace = "sRGB"
                }, true));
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

        internal Color32[] Load(string input)
        {
            string directory = SchemeFolder(input.Trim());
            string json = Path.Combine(directory, "scheme.json");
            string file = Path.Combine(directory, "paint.png");
            if (new FileInfo(json).Length > 4096 || new FileInfo(file).Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Scheme files exceed the supported size.");
            var meta = JsonUtility.FromJson<Metadata>(File.ReadAllText(json));
            if (meta == null || meta.version != 1 || meta.chassisId != chassisId || meta.assetId != assetId ||
                meta.width != MechPaintSurface.Size || meta.height != MechPaintSurface.Size || meta.colorSpace != "sRGB")
                throw new InvalidDataException("This scheme does not match this chassis and paint asset.");

            byte[] png = File.ReadAllBytes(file);
            if (png.Length < 33 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                BigEndian(16) != MechPaintSurface.Size || BigEndian(20) != MechPaintSurface.Size ||
                png[24] != 8 || png[25] != 6 || Hash(png) != meta.pngSha256)
                throw new InvalidDataException("The paint PNG does not match the scheme metadata.");
            var decoded = MechPaintDocument.NewTexture();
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

        private string SchemeFolder(string name)
        {
            if (!NameRule.IsMatch(name)) throw new ArgumentException("Use 1–40 letters, numbers, spaces, hyphens or underscores.");
            return Path.Combine(Folder, "scheme-" + name.ToLowerInvariant());
        }

        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
