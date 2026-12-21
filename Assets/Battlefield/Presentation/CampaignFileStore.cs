using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class CampaignFileStore : ICampaignRepository
    {
        public const int Version = 2;
        private readonly string directory;
        private static readonly JsonLoadSettings LoadSettings = new()
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        };
        private static readonly JsonSerializerSettings Format = new()
        {
            Formatting = Formatting.Indented,
            MissingMemberHandling = MissingMemberHandling.Error,
            DateParseHandling = DateParseHandling.None,
            CheckAdditionalContent = true
        };

        public CampaignFileStore(string directory) => this.directory = Path.GetFullPath(directory);
        public static CampaignFileStore ForPlayer() => new(Path.Combine(Application.persistentDataPath, "Campaigns"));

        public void Create(CampaignState state)
        {
            if (state == null || state.Revision != 0) throw new ArgumentException("A new campaign starts at revision zero.");
            state.Validate();
            state = state.Copy();
            string path = FilePath(state.Id);
            Directory.CreateDirectory(directory);
            using var lease = Lease(path);
            if (File.Exists(path)) throw new IOException("A campaign with this ID already exists.");
            Write(path, state);
        }

        public CampaignState Load(Guid id) => Load(FilePath(id), id);

        internal System.Collections.Generic.IEnumerable<(Guid Id, DateTime Utc)> RecentFiles()
        {
            if (!Directory.Exists(directory)) yield break;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("campaign-*.json")
                         .OrderByDescending(item => item.LastWriteTimeUtc).ThenBy(item => item.Name, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(file.Name);
                if (Guid.TryParseExact(name.AsSpan("campaign-".Length), "N", out var id))
                    yield return (id, file.LastWriteTimeUtc);
            }
        }

        internal System.Collections.Generic.IEnumerable<(Guid Id, string Label)> Entries()
        {
            foreach (var (id, _) in RecentFiles())
            {
                string label;
                try
                {
                    var state = Load(id);
                    label = $"{state.CompanyName} · {state.Month / 100:0000}-{state.Month % 100:00} · {state.Career}";
                }
                catch (Exception error) when (ArmyLibrary.FileError(error))
                {
                    label = "Unreadable campaign · " + id.ToString("N")[..8];
                }
                yield return (id, label);
            }
        }

        public bool TryCommit(long expectedRevision, CampaignState state)
        {
            if (state == null || expectedRevision < 0 || state.Revision != checked(expectedRevision + 1))
                throw new ArgumentException("A campaign commit must increment the expected revision once.");
            state.Validate();
            state = state.Copy();
            string path = FilePath(state.Id);
            using var lease = Lease(path);
            var current = Load(path, state.Id);
            if (current.Revision != expectedRevision) return false;
            if (state.Month != current.Month && state.Month != CampaignCalendar.Add(current.Month, 1))
                throw new ArgumentException("A commit may stay in the current month or open the next month.");
            if (!state.History.Take(current.History.Length).SequenceEqual(current.History))
                throw new ArgumentException("A commit must preserve existing campaign history.");
            Write(path, state);
            return true;
        }

        private string FilePath(Guid id)
        {
            if (id == Guid.Empty) throw new ArgumentException("A campaign needs a stable ID.", nameof(id));
            return Path.Combine(directory, $"campaign-{id:N}.json");
        }

        // Keep the lease file as a stable lock location across atomic document replacements.
        private static FileStream Lease(string path) =>
            new(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        private static CampaignState Load(string path, Guid id)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var stream = new StreamReader(file);
            using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
            try
            {
                var root = JObject.Load(reader, LoadSettings);
                if (reader.Read() || root.Properties().Count() != 2 || root["Version"]?.Type != JTokenType.Integer ||
                    root["State"] is not JObject record)
                    throw new InvalidDataException("Invalid campaign save envelope.");
                int version = (int)root["Version"];
                if (version == 1) MigrateMonth(record);
                else if (version != Version) throw new InvalidDataException($"Unsupported campaign save version {version}.");
                foreach (var field in typeof(CampaignState).GetFields())
                    if (record.Property(field.Name) == null)
                        throw new InvalidDataException($"Campaign save is missing {field.Name}.");
                RequireInteger(record["Treasury"], "Treasury");
                RequireInteger(record["Month"], "Month");
                RequireInteger(record["Revision"], "Revision");
                RequireInteger(record["RandomState"], "RandomState");
                foreach (var key in new[] { "MonthlyEntries", "History" })
                    if (record[key] is JArray rows)
                        foreach (var row in rows.OfType<JObject>()) RequireInteger(row["Amount"], key);
                if (record["Travel"] is JObject travel) RequireInteger(travel["Cost"], "Travel.Cost");
                var state = record.ToObject<CampaignState>(JsonSerializer.Create(Format));
                state.Validate();
                if (state.Id != id) throw new InvalidDataException("Campaign ID does not match the save filename.");
                return state;
            }
            catch (Exception error) when (error is JsonException or ArgumentException or OverflowException)
            {
                throw new InvalidDataException("Invalid campaign JSON or state.", error);
            }
        }

        private static void MigrateMonth(JObject record)
        {
            RequireInteger(record["Year"], "Year");
            RequireInteger(record["MonthOfYear"], "MonthOfYear");
            int year = (int)record["Year"];
            int month = (int)record["MonthOfYear"];
            if (record.Property("Month") != null || year is < 1 or > 9999 || month is < 1 or > 12)
                throw new InvalidDataException("Invalid version 1 campaign date.");
            record.Remove("Year");
            record.Remove("MonthOfYear");
            record["Month"] = year * 100 + month;
        }

        private static void RequireInteger(JToken token, string field)
        {
            if (token?.Type != JTokenType.Integer)
                throw new InvalidDataException($"Campaign field {field} must be an integer.");
        }

        private static void Write(string path, CampaignState state)
        {
            StrategicCatalogFile.AtomicWrite(path, file =>
            {
                using var stream = new StreamWriter(file, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true);
                using var json = new JsonTextWriter(stream);
                JsonSerializer.Create(Format).Serialize(json, new { Version, State = state });
            });
        }
    }
}
