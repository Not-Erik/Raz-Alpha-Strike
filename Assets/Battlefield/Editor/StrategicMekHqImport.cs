using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class StrategicMekHqImport
    {
        private const string Named = "data/universe/planetary_systems/canon_systems.zip";
        private const string Connectors = "data/universe/planetary_systems/connector_systems.zip";
        private const string Factions = "data/universe/factions";
        private const string Attribution = "MegaMek Data © 2025 The MegaMek Team. CC BY-NC-SA 4.0; underlying rights unresolved. https://creativecommons.org/licenses/by-nc-sa/4.0/ . Converted locally for AlphaStrike development.";
        private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
        {
            "name", "shortName", "alias", "aliases", "faction", "population", "socioIndustrial", "zenithCharge",
            "nadirCharge", "hpg", "hiringHall", "gravity", "pressure", "atmosphere", "composition", "temperature",
            "water", "type", "orbitalDist", "sysPos", "diameter", "density", "dayLength", "yearLength", "lifeForm",
            "spectralType", "primarySlot", "colonizationDate", "abandonmentDate", "biome", "biomes",
            "rechargeHours", "transitDays", "spaceport", "repairFacility", "production", "wealth", "technology", "industry",
            "sucsCodes", "successors", "tags", "fallBackFactions"
        };

        [MenuItem("Tools/AlphaStrike/Convert local MekHQ strategic data")]
        public static void ConvertInteractive()
        {
            var source = EditorUtility.OpenFolderPanel("MekHQ installation (read-only)", "", "");
            if (string.IsNullOrEmpty(source)) return;
            var path = Convert(source, StrategicCatalogFile.Folder, Environment.GetEnvironmentVariable("ALPHASTRIKE_MEK_BAY"));
            Debug.Log("Strategic catalog converted: " + path);
        }

        public static void ConvertFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Option(string name) => Array.IndexOf(args, name) is var index && index >= 0 && index + 1 < args.Length
                ? args[index + 1] : null;
            var source = Option("-mekhq-source") ?? throw new ArgumentException("Supply -mekhq-source followed by the local installation directory.");
            Debug.Log("Strategic catalog converted: " + Convert(source,
                Option("-strategic-data") ?? StrategicCatalogFile.Folder, Option("-mekbay-catalog")));
        }

        public static string Convert(string source, string destination, string mekBay = null)
        {
            source = Path.GetFullPath(source);
            destination = Path.GetFullPath(destination);
            if (Under(destination, source) || Under(destination, Application.dataPath))
                throw new ArgumentException("Choose a destination outside the installation and Unity Assets.");
            var audit = new Audit();
            var catalog = new StrategicCatalog { Attribution = Attribution,
                Revision = File.ReadAllText(Path.Combine(source, "docs", "mhq-revision.txt")).Trim() };
            var systems = ReadSystems(source, Named, false, catalog, audit).Concat(ReadSystems(source, Connectors, true, catalog, audit))
                .OrderBy(system => system.Id, StringComparer.Ordinal).ToArray();
            if (systems.Length != 4424 || systems.Count(system => !system.Connector) != 3186)
                throw new InvalidDataException("Unexpected archive coverage for MekHQ 0.51.0. Review archive schema before importing.");
            catalog.Systems = systems;
            var crosswalk = ExistingFactions(mekBay);
            catalog.Factions = Directory.EnumerateFiles(Path.Combine(source, Factions), "*.yml")
                .OrderBy(file => file, StringComparer.Ordinal)
                .Select(file => ReadFaction(file, catalog, crosswalk, audit)).ToArray();
            catalog.Validate();
            var geometry = new StrategicHexLayout(systems);
            foreach (var world in geometry.Occupied.Values)
                (world.Q, world.R) = geometry.Positions[world.Id].Assigned;
            var namedCells = geometry.Occupied;
            if (namedCells.Count != 3186 || systems.Single(s => s.Id == "mekhq:system:Terra") is not { X: 0, Y: 0, Q: 0, R: 0 })
                throw new InvalidDataException("Named system collision or incorrect Terra reference.");
            var duplicateCoordinates = systems.GroupBy(s => (s.X, s.Y)).Where(g => g.Count() > 1).ToArray();
            var duplicateSucs = systems.Where(s => s.SucsId.HasValue).GroupBy(s => s.SucsId).Where(g => g.Count() > 1).ToArray();
            if (duplicateSucs.Length != 0) throw new InvalidDataException("Duplicate numeric SUCS IDs.");
            var aliases = systems.Where(s => !s.Connector).SelectMany(s => s.Names.Select(n => (Name: n, s.Id)))
                .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToArray();
            var factionIds = catalog.Factions.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
            var unknown = audit.Owners.Except(factionIds).OrderBy(id => id, StringComparer.Ordinal);
            var output = Path.Combine(destination, StrategicCatalog.FileName);
            StrategicCatalogFile.Write(output, catalog);
            File.WriteAllText(Path.Combine(destination, "strategic-import-audit.txt"), string.Join(Environment.NewLine, new[]
            {
                Attribution, "Revision " + catalog.Revision,
                $"3186 named / 1238 connectors / {namedCells.Count} named hexes / {catalog.Factions.Length} factions / {catalog.Factions.Count(f => f.ExistingId != null)} mapped",
                $"Duplicate coordinates {duplicateCoordinates.Length}; duplicate SUCS IDs {duplicateSucs.Length}; ambiguous names {aliases.Length}",
                $"Source events: {audit.SystemEvents} system, {audit.PlanetEvents} body, {audit.OwnershipEvents} ownership; {audit.ConflictingFields} same-day changed fields, {audit.InvalidDates} invalid dates",
                $"Ownership bounds {StrategicDate.Label(audit.Min)} to {StrategicDate.Label(audit.Max)}",
                "Unmatched owner codes: " + string.Join(", ", unknown),
                "Named primary field coverage: " + string.Join("; ", new[] { "population", "gravity", "temperature", "water", "socioIndustrial",
                    "biomes", "wealth", "colonizationDate", "abandonmentDate", "production", "repairFacility", "spaceport", "rechargeHours", "transitDays" }
                    .Select(field => field + "=" + systems.Count(s => !s.Connector && s.Primary >= 0 && s.At(field, 99991231, s.Primary) != null))),
                "Ambiguous names: " + string.Join("; ", aliases.Select(g => g.Key + "=" + string.Join(",", g.Select(a => a.Id)))),
                "Invalid date / same-day conflict examples: " + string.Join("; ", audit.Examples),
                "Archive and faction hashes:", string.Join(Environment.NewLine, catalog.Sources.Select(s => s.Key + " " + s.Value))
            }), new UTF8Encoding(false));
            return output;
        }

        private static bool Under(string child, string root)
        {
            root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            child = child.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return child.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                child.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static IEnumerable<StrategicSystem> ReadSystems(string root, string archive, bool connector, StrategicCatalog catalog, Audit audit)
        {
            var path = Path.Combine(root, archive);
            catalog.Sources.Add(archive, Hash(path));
            using var zip = ZipFile.OpenRead(path);
            foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                if (!entry.FullName.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)) continue;
                using var reader = new StreamReader(entry.Open());
                StrategicSourceYaml node;
                try { node = StrategicSourceYaml.Parse(reader.ReadToEnd()); }
                catch (FormatException error) { throw new FormatException(archive + "/" + entry.FullName, error); }
                var id = node["id"].Value ?? throw new InvalidDataException("Missing system ID: " + entry.FullName);
                var x = Number(node["xcood"].Value);
                var y = Number(node["ycood"].Value);
                var cell = StrategicHex.Cell(x, y);
                var system = new StrategicSystem { Id = "mekhq:system:" + id, Name = id, Entry = archive + "!/" + entry.FullName,
                    SucsId = Integer(node["sucsId"].Value), Connector = connector, X = x, Y = y, Q = cell.Q, R = cell.R };
                var facts = new List<StrategicFact>();
                State(node, 0, -1, facts);
                Events(node, -1, facts, audit, system.Id);
                var planets = node["planet"].Items.ToArray();
                var primarySlot = Integer(node["primarySlot"].Value);
                for (var i = 0; i < planets.Length; i++)
                {
                    var body = planets[i];
                    if (primarySlot.HasValue && Integer(body["sysPos"].Value) == primarySlot && system.Primary < 0) system.Primary = i;
                    State(body, 0, i, facts);
                    Events(body, i, facts, audit, system.Id);
                }
                system.Facts = facts.OrderBy(fact => fact.Date).ToArray();
                yield return system;
            }
        }

        private static void Events(StrategicSourceYaml node, int body, List<StrategicFact> facts, Audit audit, string system)
        {
            var start = facts.Count;
            foreach (var item in node["event"].Items)
            {
                if (body < 0) audit.SystemEvents++; else audit.PlanetEvents++;
                var date = StrategicDate.Parse(item["date"].Value);
                if (date == 0)
                {
                    audit.InvalidDates++;
                    audit.Sample(system + "/" + body + " invalid " + item["date"].Value);
                    continue;
                }
                if (item["faction"].List != null || item["faction"].Map != null)
                {
                    audit.OwnershipEvents++;
                    audit.Min = Math.Min(audit.Min, date);
                    audit.Max = Math.Max(audit.Max, date);
                }
                State(item, date, body, facts);
            }
            var ownFacts = facts.Skip(start).ToArray();
            foreach (var own in ownFacts.Where(f => f.Key == "faction")) audit.Owners.UnionWith(own.Values);
            foreach (var repeated in ownFacts.GroupBy(f => (f.Date, f.Key)))
            {
                if (repeated.Select(f => string.Join("|", f.Values)).Distinct(StringComparer.Ordinal).Count() <= 1) continue;
                audit.ConflictingFields++;
                audit.Sample(system + "/" + body + "/" + repeated.Key.Date + "/" + repeated.Key.Key);
            }
        }

        private static void State(StrategicSourceYaml node, int date, int body, List<StrategicFact> facts)
        {
            if (node.Map == null) return;
            foreach (var field in node.Map)
            {
                if (!Fields.Contains(field.Key)) continue;
                var wrapped = field.Value.Map?.ContainsKey("value") == true;
                var data = wrapped ? field.Value["value"] : field.Value;
                var values = data.List != null ? data.Items.Select(item => item.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToArray() :
                    string.IsNullOrWhiteSpace(data.Value) ? Array.Empty<string>() : new[] { data.Value };
                if (values.Length == 0 && !(field.Key == "faction" && data.List != null)) continue;
                var key = field.Key is "shortName" or "aliases" ? "alias" : field.Key;
                facts.Add(new StrategicFact { Key = key, Date = date, Body = body, Values = values,
                    Citation = field.Value["source"].Value });
            }
        }

        private static StrategicFaction ReadFaction(string path, StrategicCatalog catalog, Dictionary<string, JToken> crosswalk, Audit audit)
        {
            var entry = Factions + "/" + Path.GetFileName(path);
            catalog.Sources.Add(entry, Hash(path));
            var node = StrategicSourceYaml.Parse(File.ReadAllText(path));
            var id = node["key"].Value;
            var name = node["name"].Value ?? id;
            var color = node["color"];
            int? rgb = null;
            if (Integer(color["red"].Value) is int r && Integer(color["green"].Value) is int g && Integer(color["blue"].Value) is int b)
                rgb = r << 16 | g << 8 | b;
            var facts = new List<StrategicFact>();
            State(node, 0, -1, facts);
            Changes(node["nameChanges"], "name", facts, audit, id);
            Changes(node["capitalChanges"], "capital", facts, audit, id);
            foreach (var interval in node["yearsActive"].Items)
                facts.Add(new StrategicFact { Key = "activeYears", Values = new[] { interval["start"].Value ?? "?", interval["end"].Value ?? "open" } });
            foreach (var leader in node["factionLeaders"].Items)
            {
                var values = new[] { leader["title"].Value, leader["firstName"].Value, leader["surname"].Value,
                    leader["startYear"].Value, leader["endYear"].Value }.Select(v => string.IsNullOrWhiteSpace(v) ? "?" : v).ToArray();
                facts.Add(new StrategicFact { Key = "leader", Values = values });
            }
            if (!crosswalk.TryGetValue("code:" + id, out var existing))
                crosswalk.TryGetValue("name:" + name.Trim(), out existing);
            var mul = existing?["mulIds"]?.Select(number => "mul:" + number).ToArray() ?? Array.Empty<string>();
            return new StrategicFaction { Id = id, Name = name, ExistingId = mul.Length == 1 ? mul[0] : null,
                HistoryId = (string)existing?["id"], MulIds = mul, Rgb = rgb, Entry = entry,
                Capital = node["capital"].Value, Facts = facts.OrderBy(f => f.Date).ToArray() };
        }

        private static void Changes(StrategicSourceYaml node, string field, List<StrategicFact> facts, Audit audit, string id)
        {
            if (node.Map == null) return;
            foreach (var change in node.Map)
            {
                var text = change.Key.Length == 4 ? change.Key + "-01-01" : change.Key;
                var date = StrategicDate.Parse(text);
                if (date == 0) { audit.InvalidDates++; audit.Sample(id + "/" + field + "/" + text); continue; }
                if (!string.IsNullOrWhiteSpace(change.Value.Value))
                    facts.Add(new StrategicFact { Key = field, Date = date, Values = new[] { change.Value.Value },
                        Citation = change.Key.Length == 4 ? "Year precision" : null });
            }
        }

        private static Dictionary<string, JToken> ExistingFactions(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return new(StringComparer.OrdinalIgnoreCase);
            var root = JObject.Parse(File.ReadAllText(path));
            var records = (root["historyFactions"] ?? new JArray()).Where(t => t["name"] != null && t["id"] != null).ToArray();
            return records.SelectMany(t => new[] { (Key: "code:" + (string)t["id"], Value: t),
                    (Key: "name:" + ((string)t["name"]).Trim(), Value: t) })
                .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        }

        private static int? Integer(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
        private static double Number(string value) => double.Parse(value ?? throw new FormatException("Missing coordinate."), CultureInfo.InvariantCulture);
        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private sealed class Audit
        {
            internal int SystemEvents, PlanetEvents, OwnershipEvents, ConflictingFields, InvalidDates;
            internal int Min = int.MaxValue, Max;
            internal readonly SortedSet<string> Owners = new(StringComparer.Ordinal);
            internal readonly List<string> Examples = new();
            internal void Sample(string example) { if (Examples.Count < 40) Examples.Add(example); }
        }
    }
}
