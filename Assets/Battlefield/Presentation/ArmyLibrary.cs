using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyLibrary
    {
        private const int FileLimit = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private static readonly JsonSerializerSettings Settings = new()
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            Converters = { new StringEnumConverter { AllowIntegerValues = false } },
            MissingMemberHandling = MissingMemberHandling.Error,
            MaxDepth = 24
        };

        internal readonly struct Entry
        {
            internal readonly Guid Id;
            internal readonly string Name, Revision, Error;
            internal Entry(Guid id, string name, string revision, string error = null) =>
                (Id, Name, Revision, Error) = (id, name, revision, error);
        }

        internal string DirectoryPath { get; }

        internal ArmyLibrary(string path) => DirectoryPath = Path.GetFullPath(path);

        internal Entry[] List()
        {
            Directory.CreateDirectory(DirectoryPath);
            var items = new List<Entry>();
            foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json"))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id)) continue;
                try { items.Add(Read(id).Entry); }
                catch (Exception error) when (FileError(error))
                {
                    items.Add(new Entry(id, Path.GetFileNameWithoutExtension(path), null, error.Message));
                }
            }
            return items.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id).ToArray();
        }

        internal (Entry Entry, ArmyFile File) Read(Guid id)
        {
            var payload = ReadBytes(PathFor(id));
            var file = Decode(payload);
            if (file.ArmyId != id) throw new InvalidDataException("Army ID does not match the library filename.");
            return (new Entry(id, file.Name, Revision(payload)), file);
        }

        internal Entry Save(ArmyFile file, string expectedRevision = null)
        {
            using var locked = Lock();
            return SaveLocked(file, expectedRevision);
        }

        internal Entry? FindNamedSave(string name, Guid? preferred = null)
        {
            name = ArmyFile.CheckedSaveName(name);
            var matches = List().Where(entry => entry.Error == null &&
                string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var entry in matches)
                if (entry.Id == preferred) return entry;
            if (matches.Length > 1)
                throw new InvalidDataException("Multiple saved armies have this name. Load the intended copy first or choose a unique name.");
            return matches.Length == 1 ? matches[0] : null;
        }

        internal Entry SaveNamed(ArmyFile file, Entry? overwrite)
        {
            using var locked = Lock();
            var current = FindNamedSave(file.Name, overwrite?.Id);
            if (current?.Id != overwrite?.Id || overwrite is { } confirmed && file.ArmyId != confirmed.Id)
                throw new IOException("The save name changed in the library. Check the name again.");
            return SaveLocked(file, overwrite?.Revision);
        }

        internal Entry Rename(Entry entry, string name)
        {
            using var locked = Lock();
            var loaded = Read(entry.Id);
            RequireRevision(loaded.Entry.Revision, entry.Revision);
            loaded.File.Name = ArmyFile.CheckedName(name);
            return SaveLocked(loaded.File, entry.Revision);
        }

        internal Entry Duplicate(Entry entry, string name)
        {
            using var locked = Lock();
            var loaded = Read(entry.Id);
            RequireRevision(loaded.Entry.Revision, entry.Revision);
            loaded.File.Fork(name);
            return SaveLocked(loaded.File, null);
        }

        internal void Delete(Entry entry)
        {
            using var locked = Lock();
            RequireRevision(Read(entry.Id).Entry.Revision, entry.Revision);
            var trash = Path.Combine(DirectoryPath, "Trash");
            Directory.CreateDirectory(trash);
            File.Move(PathFor(entry.Id), Path.Combine(trash, $"{entry.Id:N}-{Guid.NewGuid():N}.json"));
        }

        internal Entry Import(string source)
        {
            var file = Decode(ReadBytes(ExchangePath(source)));
            using var locked = Lock();
            // An imported copy keeps its identifiers unless its army ID already names a local file.
            if (File.Exists(PathFor(file.ArmyId))) file.ArmyId = Guid.NewGuid();
            return SaveLocked(file, null);
        }

        internal void Export(Entry entry, string destination)
        {
            using var locked = Lock();
            var bytes = ReadBytes(PathFor(entry.Id));
            RequireRevision(Revision(bytes), entry.Revision);
            string path = ExchangePath(destination);
            var folder = Path.GetDirectoryName(path);
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("The export folder does not exist.");
            WriteAtomic(path, bytes, replacing: false);
        }

        private Entry SaveLocked(ArmyFile file, string expectedRevision)
        {
            file.Validate();
            string path = PathFor(file.ArmyId);
            if (expectedRevision != null) RequireRevision(Revision(ReadBytes(path)), expectedRevision);
            var bytes = Utf8.GetBytes(JsonConvert.SerializeObject(file, Formatting.Indented, Settings) + "\n");
            if (bytes.Length > FileLimit) throw new InvalidDataException("Army file exceeds the 4 MiB limit.");
            WriteAtomic(path, bytes, expectedRevision != null);
            return new Entry(file.ArmyId, file.Name, Revision(bytes));
        }

        private FileStream Lock()
        {
            Directory.CreateDirectory(DirectoryPath);
            return new FileStream(Path.Combine(DirectoryPath, ".library.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }

        private string PathFor(Guid id) => Path.Combine(DirectoryPath, id.ToString("N") + ".json");

        private static string ExchangePath(string path)
        {
            path = path?.Trim().Trim('"');
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
                !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Enter an absolute path to a .json file.");
            return Path.GetFullPath(path);
        }

        private static ArmyFile Decode(byte[] bytes)
        {
            using var text = new StringReader(Utf8.GetString(bytes).TrimStart('\uFEFF'));
            using var reader = new JsonTextReader(text) { MaxDepth = 24, DateParseHandling = DateParseHandling.None };
            var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidDataException("Unexpected content after the army document.");
            var version = data["version"];
            if (version?.Type != JTokenType.Integer || version.ToString() != ArmyFile.CurrentVersion.ToString())
                throw new InvalidDataException($"Unsupported army format version ({version?.ToString() ?? "missing"}). This build reads v{ArmyFile.CurrentVersion}.");
            var file = data.ToObject<ArmyFile>(JsonSerializer.Create(Settings));
            file.Validate();
            return file;
        }

        private static byte[] ReadBytes(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > FileLimit) throw new InvalidDataException("Army file exceeds the 4 MiB limit.");
            var bytes = new byte[(int)file.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = file.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException("Army file was truncated during read.");
                offset += count;
            }
            return bytes;
        }

        private static string Revision(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(bytes));
        }

        private static void RequireRevision(string current, string expected)
        {
            if (!string.Equals(current, expected, StringComparison.Ordinal))
                throw new IOException("Army changed on disk. Reopen the library and load the current copy.");
        }

        internal static void WriteAtomic(string path, byte[] bytes, bool replacing)
        {
            var temporary = Path.Combine(Path.GetDirectoryName(path), $".save-{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                    stream.Close();
                    if (replacing) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally
                {
                    stream.Close();
                    File.Delete(temporary);
                }
            }
        }

        internal static bool FileError(Exception error) =>
            error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException;
    }
}
