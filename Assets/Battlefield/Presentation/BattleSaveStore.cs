using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class BattleSaveStore
    {
        private const int Version = 1;
        private const int Limit = 32 * 1024 * 1024;
        private readonly string folder;

        internal readonly struct Entry
        {
            internal readonly string Name, Revision;
            internal readonly DateTime Utc;
            internal Entry(string name, string revision, DateTime utc) => (Name, Revision, Utc) = (name, revision, utc);
        }

        internal BattleSaveStore(string folder) => this.folder = Path.GetFullPath(folder);

        internal Entry[] List() => Directory.Exists(folder)
            ? new DirectoryInfo(folder).EnumerateFiles("*.battle.json")
                .Select(file => new Entry(file.Name.Substring(0, file.Name.Length - ".battle.json".Length), null, file.LastWriteTimeUtc))
                .OrderByDescending(entry => entry.Utc).ToArray()
            : Array.Empty<Entry>();

        // Invalid slots still need revision protection for confirmed replacement and deletion.
        internal string Revision(string name)
        {
            var path = PathFor(name);
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        internal void Save(string name, JObject payload, string expected)
        {
            Directory.CreateDirectory(folder);
            using var gate = new FileStream(Path.Combine(folder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var path = PathFor(name);
            if (!string.Equals(Revision(name), expected, StringComparison.Ordinal)) throw new IOException("The slot changed. Confirm again.");
            var encoded = payload.ToString(Formatting.None);
            var file = new JObject { ["version"] = Version, ["digest"] = Digest(Encoding.UTF8.GetBytes(encoded)), ["battle"] = payload };
            byte[] bytes = Encoding.UTF8.GetBytes(file.ToString(Formatting.None));
            if (bytes.Length > Limit) throw new InvalidDataException("Battle save exceeds 32 MiB.");
            ArmyLibrary.WriteAtomic(path, bytes, expected != null);
        }

        internal JObject Load(string name)
        {
            var bytes = ReadBytes(PathFor(name));
            using var json = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(bytes)))
            { MaxDepth = 80, DateParseHandling = DateParseHandling.None };
            var envelope = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (json.Read() || envelope["version"]?.Type != JTokenType.Integer || (int)envelope["version"] != Version)
                throw new InvalidDataException("Unsupported battle save version.");
            if (envelope["battle"] is not JObject battle ||
                (string)envelope["digest"] != Digest(Encoding.UTF8.GetBytes(battle.ToString(Formatting.None))))
                throw new InvalidDataException("The battle save is damaged.");
            return battle;
        }

        internal void Delete(string name, string expected)
        {
            if (expected == null || !Directory.Exists(folder)) return;
            using var gate = new FileStream(Path.Combine(folder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (!string.Equals(Revision(name), expected, StringComparison.Ordinal)) throw new IOException("The slot changed. Confirm again.");
            File.Delete(PathFor(name));
        }

        private string PathFor(string name) => Path.Combine(folder, ArmyFile.CheckedSaveName(name) + ".battle.json");

        private static byte[] ReadBytes(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is < 1 or > Limit) throw new InvalidDataException("Invalid battle save length.");
            var bytes = new byte[(int)stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read == 0) throw new EndOfStreamException("Battle save ended unexpectedly.");
                offset += read;
            }
            return bytes;
        }

        private static string Digest(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(bytes));
        }
    }
}
