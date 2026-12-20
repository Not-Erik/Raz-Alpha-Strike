using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MapLibrary
    {
        private const int FileLimit = 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private readonly string directory;
        private readonly HashSet<string> terrainIds;

        internal MapLibrary(string path, IEnumerable<string> terrainIds)
        {
            directory = Path.GetFullPath(path);
            this.terrainIds = new HashSet<string>(terrainIds, StringComparer.Ordinal);
        }

        internal string[] List() => Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.json").Select(Path.GetFileNameWithoutExtension)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
            : Array.Empty<string>();

        internal (MapDocument Document, string Revision) Read(string name)
        {
            string json = Original(name);
            if (json == null) throw new FileNotFoundException("This saved map no longer exists.");
            var document = JsonUtility.FromJson<MapDocument>(json);
            Check(document);
            document.id = StableIdentity(document.id, name);
            if (!string.Equals(document.name, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Map name and filename differ.");
            return (document, json);
        }

        internal string Original(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > FileLimit) throw new InvalidDataException("Map file exceeds 1 MiB.");
            return File.ReadAllText(path, Utf8);
        }

        internal MapDocument Save(MapDocument original, string name, string expected)
        {
            var document = original.Copy();
            document.name = ArmyFile.CheckedSaveName(name);
            document.id = expected == null ? Guid.NewGuid().ToString("N") :
                StableIdentity(JsonUtility.FromJson<MapDocument>(expected).id, document.name);
            Check(document);
            Directory.CreateDirectory(directory);
            using var gate = new FileStream(Path.Combine(directory, ".library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (!string.Equals(Original(document.name), expected, StringComparison.Ordinal))
                throw new IOException("The map changed. Review the destination and confirm again.");
            byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(document, true) + "\n");
            if (bytes.Length > FileLimit) throw new InvalidDataException("Map file exceeds 1 MiB.");
            ArmyLibrary.WriteAtomic(PathFor(document.name), bytes, expected != null);
            return document;
        }

        internal void Check(MapDocument document)
        {
            if (document?.cells == null || !string.IsNullOrEmpty(document.id) &&
                (!Guid.TryParseExact(document.id, "N", out var identity) || identity == Guid.Empty) || document.cells.Length > 816 || document.features == null || document.features.Length > 816 ||
                document.cells.Any(cell => !terrainIds.Contains(cell.terrain)))
                throw new InvalidDataException("Map data contains an unknown terrain or exceeds board limits.");
            document.Create(null, null, out _);
        }

        private static string StableIdentity(string id, string name) => string.IsNullOrEmpty(id)
            ? Hash128.Compute("AlphaStrike/MapLibrary/" + name.ToUpperInvariant()).ToString() : id;

        private string PathFor(string name) => Path.Combine(directory, ArmyFile.CheckedSaveName(name) + ".json");
    }
}
