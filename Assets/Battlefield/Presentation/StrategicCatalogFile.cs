using System;
using System.Collections.Generic;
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
            var serializer = JsonSerializer.Create(Format);
            serializer.Converters.Add(new FactReader());
            var catalog = serializer.Deserialize<StrategicCatalog>(json)
                ?? throw new InvalidDataException("Empty strategic catalog.");
            catalog.Validate();
            ShareSymbols(catalog);
            return catalog;
        }

        // Several hundred thousand facts dominate cold loading. Read this fixed record directly
        // from the same JSON stream and leave all other records and validation on the standard path.
        private sealed class FactReader : JsonConverter<StrategicFact>
        {
            public override bool CanWrite => false;
            public override void WriteJson(JsonWriter writer, StrategicFact value, JsonSerializer serializer) =>
                throw new NotSupportedException();

            public override StrategicFact ReadJson(JsonReader reader, Type type, StrategicFact existing,
                bool hasExistingValue, JsonSerializer serializer)
            {
                if (reader.TokenType != JsonToken.StartObject) throw new JsonSerializationException("Expected a strategic fact.");
                var fact = new StrategicFact();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndObject) return fact;
                    if (reader.TokenType != JsonToken.PropertyName) throw new JsonSerializationException("Invalid strategic fact.");
                    var field = (string)reader.Value;
                    switch (field)
                    {
                        case "Date": fact.Date = reader.ReadAsInt32() ?? throw new JsonSerializationException("Missing date."); break;
                        case "Body": fact.Body = reader.ReadAsInt32() ?? throw new JsonSerializationException("Missing body."); break;
                        case "Key": fact.Key = reader.ReadAsString(); break;
                        case "Citation": fact.Citation = reader.ReadAsString(); break;
                        case "Evidence":
                            if (!reader.Read()) throw new JsonSerializationException("Missing evidence.");
                            fact.Evidence = reader.TokenType == JsonToken.Integer
                                ? (StrategicEvidence)Convert.ToInt32(reader.Value)
                                : serializer.Deserialize<StrategicEvidence>(reader);
                            break;
                        case "Values":
                            if (!reader.Read()) throw new JsonSerializationException("Missing values.");
                            fact.Values = serializer.Deserialize<string[]>(reader);
                            break;
                        default:
                            if (!reader.Read()) throw new JsonSerializationException("Missing property value.");
                            reader.Skip();
                            break;
                    }
                }
                throw new JsonSerializationException("Incomplete strategic fact.");
            }
        }

        private static void ShareSymbols(StrategicCatalog catalog)
        {
            var pool = new Dictionary<string, string>(StringComparer.Ordinal);
            var singles = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var facts in catalog.Systems.Select(s => s.Facts).Concat(catalog.Factions.Select(f => f.Facts)))
                foreach (var fact in facts)
                {
                    fact.Key = Share(fact.Key);
                    fact.Citation = Share(fact.Citation);
                    if (fact.Values.Length == 0) fact.Values = Array.Empty<string>();
                    else if (fact.Values.Length == 1)
                    {
                        var value = Share(fact.Values[0]);
                        if (!singles.TryGetValue(value, out var canonical)) singles.Add(value, canonical = new[] { value });
                        fact.Values = canonical;
                    }
                    else
                        for (var i = 0; i < fact.Values.Length; i++) fact.Values[i] = Share(fact.Values[i]);
                }

            string Share(string value)
            {
                if (value == null) return null;
                if (pool.TryGetValue(value, out var canonical)) return canonical;
                pool.Add(value, value);
                return value;
            }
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
