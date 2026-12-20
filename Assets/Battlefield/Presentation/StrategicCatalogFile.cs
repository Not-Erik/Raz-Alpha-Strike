using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace AlphaStrike.Battlefield
{
    public static class StrategicCatalogFile
    {
        public static string Folder => Environment.GetEnvironmentVariable("ALPHASTRIKE_STRATEGIC_DATA") is { Length: > 0 } path
            ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlphaStrike", "StrategicData");

        public static readonly JsonSerializerSettings Format = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
            ContractResolver = new PublicFields(),
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 32
        };

        public static StrategicCatalog Read(string path)
        {
            using var file = File.OpenRead(path);
            using var zipped = new GZipStream(file, CompressionMode.Decompress);
            using var stream = new StreamReader(zipped);
            using var json = new JsonTextReader(stream);
            var catalog = JsonSerializer.Create(Format).Deserialize<StrategicCatalog>(json)
                ?? throw new InvalidDataException("Empty strategic catalog.");
            catalog.Validate();
            return catalog;
        }

        public static void Write(string path, StrategicCatalog catalog)
        {
            catalog.Validate();
            AtomicWrite(path, file =>
            {
                using var zipped = new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true);
                using var stream = new StreamWriter(zipped);
                using var json = new JsonTextWriter(stream);
                JsonSerializer.Create(Format).Serialize(json, catalog);
            });
        }

        internal static void AtomicWrite(string path, Action<Stream> write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew))
                {
                    write(file);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private sealed class PublicFields : DefaultContractResolver
        {
            protected override System.Collections.Generic.List<MemberInfo> GetSerializableMembers(Type type) =>
                type.GetFields(BindingFlags.Instance | BindingFlags.Public).Cast<MemberInfo>().ToList();
        }
    }
}
