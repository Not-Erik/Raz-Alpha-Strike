using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class DatabaseOverrides
    {
        internal enum Kind { Units, Chassis, Factions, Pilots, Terrain, Objects, BattlefieldSupport, ObjectiveAssets }
        internal sealed class Record
        {
            public Kind Kind;
            public string Id, SourceId;
            public bool Disabled;
            public JObject Properties = new();
        }

        internal sealed class PaintBinding
        {
            public string Model, Scheme;
        }

        internal sealed class Document
        {
            public int Version = 1;
            public Record[] Entries = Array.Empty<Record>();
            public Dictionary<string, string> ChassisModels = new();
            public Dictionary<string, string> VariantModels = new();
            public Dictionary<string, int> ModelYaw = new();
            public Dictionary<string, PaintBinding> VariantPaint = new();
        }

        private const long Limit = 16 * 1024 * 1024;
        private readonly string path;
        private bool unreadable;
        private Dictionary<(Kind, string), Record> index = new();
        internal static DatabaseOverrides Current { get; private set; }
        internal Document Data { get; private set; } = new();
        internal DatabaseOverrides(string path) => this.path = path;

        internal static void Initialize()
        {
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-database-overrides");
            string file = PlayerData.TestRoot == null && option >= 0 && option + 1 < args.Length ? args[option + 1] :
                Path.Combine(PlayerData.Root, "Database", "Overrides.json");
            Current = new DatabaseOverrides(file);
            try { if (File.Exists(Current.path)) Current.SetData(Read(Current.path)); }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                Current.unreadable = true;
                Debug.LogWarning($"Database overrides could not load: {error.Message}");
            }
        }

        internal static bool ValidId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160 &&
            id.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or ':' or '.');

        internal static bool ValidAssetId(string id) => id != null && id.Length <= 200 &&
            id.Split('/').All(part => !string.IsNullOrWhiteSpace(part) && part is not ("." or "..") &&
                part.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or ':' or '.' or ' ' or '(' or ')'));

        internal static Document Read(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > Limit) throw new InvalidDataException("Override file exceeds 16 MiB.");
            using var text = new StreamReader(stream);
            using var reader = new JsonTextReader(text) { MaxDepth = 32, DateParseHandling = DateParseHandling.None };
            var json = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || json["Version"]?.Type != JTokenType.Integer || (int)json["Version"] != 1)
                throw new InvalidDataException("Expected a database override document at version 1.");
            var data = json.ToObject<Document>();
            Validate(data);
            return data;
        }

        internal static void Validate(Document data)
        {
            if (data?.Version != 1 || data.Entries == null || data.ChassisModels == null ||
                data.VariantModels == null || data.ModelYaw == null || data.VariantPaint == null)
                throw new InvalidDataException("Invalid database override document.");
            var ids = new HashSet<(Kind, string)>();
            foreach (var entry in data.Entries)
                if (entry == null || !Enum.IsDefined(typeof(Kind), entry.Kind) || !ValidId(entry.Id) ||
                    entry.Properties == null || entry.SourceId != null &&
                    (entry.Kind != Kind.Units || !entry.Id.StartsWith("custom:", StringComparison.Ordinal) || !ValidId(entry.SourceId)) || !ids.Add((entry.Kind, entry.Id)))
                    throw new InvalidDataException("An override has an invalid or duplicate ID.");
            foreach (var pair in data.ChassisModels.Concat(data.VariantModels))
                if (!ValidId(pair.Key) || !ValidAssetId(pair.Value))
                    throw new InvalidDataException("Invalid model assignment.");
            foreach (var pair in data.VariantPaint)
                if (!ValidId(pair.Key) || pair.Value == null || !ValidAssetId(pair.Value.Model) ||
                    pair.Value.Scheme == null || !pair.Value.Scheme.StartsWith("Unit-", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(pair.Value.Scheme.Substring(5), "N", out _))
                    throw new InvalidDataException("Invalid variant paint reference.");
            foreach (var pair in data.ModelYaw)
                if (!ValidAssetId(pair.Key) || pair.Value is < 0 or >= 360)
                    throw new InvalidDataException("Model yaw must be a whole degree from 0 to 359.");
        }

        internal void PreserveUnusableFile()
        {
            unreadable = true;
            SetData(new Document());
        }

        internal Document Copy() => JObject.FromObject(Data).ToObject<Document>();

        internal void Save(Document data)
        {
            if (unreadable) throw new InvalidDataException("The local override file is unreadable. Repair or move it, then restart.");
            Write(path, data, true);
            SetData(data);
        }

        private void SetData(Document data)
        {
            Data = data;
            index = data.Entries.ToDictionary(entry => (entry.Kind, entry.Id));
        }

        internal static void Write(string destination, Document data, bool replace)
        {
            Validate(data);
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data, Formatting.Indented));
            if (bytes.LongLength > Limit) throw new InvalidDataException("Override file exceeds 16 MiB.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
            ArmyLibrary.WriteAtomic(destination, bytes, replace && File.Exists(destination));
        }

        internal IEnumerable<Record> EntriesFor(Kind kind) => Data.Entries.Where(entry => entry.Kind == kind);

        internal static Record Entry(Kind kind, string id) => Current?.index.GetValueOrDefault((kind, id));

        internal static string AssignedModel(string variant, string chassis)
        {
            var data = Current?.Data;
            if (data == null) return null;
            if (variant != null && data.VariantModels.TryGetValue(variant, out var model)) return model;
            return chassis != null && data.ChassisModels.TryGetValue(chassis, out model) ? model : null;
        }

        internal static string PaintFor(string variant, string model) => variant != null && model != null &&
            Current?.Data.VariantPaint.TryGetValue(variant, out var binding) == true && binding.Model == model ? binding.Scheme : null;

        internal static int? SavedYaw(string model) => model != null &&
            Current?.Data.ModelYaw.TryGetValue(model, out var yaw) == true ? yaw : null;

        internal static bool HasYaw(string model) => model != null && Current?.Data.ModelYaw.ContainsKey(model) == true;

        internal static float Yaw(string model, float automatic) =>
            model != null && Current?.Data.ModelYaw.TryGetValue(model, out var yaw) == true ? yaw : automatic;

        internal static void SaveYaw(string model, int? yaw)
        {
            var store = Current ?? throw new InvalidOperationException("Open the Model Editor from the game.");
            var data = store.Copy();
            if (yaw.HasValue) data.ModelYaw[model] = (yaw.Value % 360 + 360) % 360;
            else data.ModelYaw.Remove(model);
            store.Save(data);
            MechGameplayVisuals.InvalidateSavedVisuals();
        }
    }
}
