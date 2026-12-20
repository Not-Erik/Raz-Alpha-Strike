using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static AlphaStrike.Battlefield.DatabaseOverrides;

namespace AlphaStrike.Battlefield
{
    internal static class SupplementalDatabase
    {
        internal static JObject Seed(Kind kind) => kind switch
        {
            Kind.Pilots => JObject.FromObject(ArmyFilePilot.From(new BattlePilot(Guid.NewGuid(), "New pilot", "", 4))),
            Kind.Terrain => new JObject { ["name"] = "Terrain preset", ["terrainId"] = "clear", ["color"] = new JArray(.35, .42, .30) },
            Kind.Objects => new JObject { ["name"] = "Object preset", ["assetId"] = "" },
            Kind.BattlefieldSupport => new JObject { ["name"] = "Support preset", ["supportId"] = BattlefieldSupport.LightStrike.ToString() },
            Kind.ObjectiveAssets => new JObject { ["name"] = "Objective site", ["height"] = 0, ["construction"] = 0, ["cargo"] = 0, ["hidden"] = false },
            _ => new JObject { ["name"] = "Custom faction" }
        };

        internal static string Description(Kind kind) => kind switch
        {
            Kind.Pilots => "Pilot profiles use the existing Army Builder identity and appearance schema.",
            Kind.Terrain => "Terrain display names and colors leave movement and LOS rules intact. Presets reference existing terrain IDs.",
            Kind.Objects => "Object presets reference installed assets. Footprints and model geometry stay with the registered asset.",
            Kind.BattlefieldSupport => "Support presets reference the implemented BSP table. Published costs and resolution stay intact.",
            Kind.ObjectiveAssets => "Objective sites use scenario structure, cargo and visibility parameters. Hex placement belongs to scenario authoring.",
            _ => ""
        };

        internal static void Validate(Document data,
            Func<Kind, IEnumerable<(string Id, JObject Properties)>> registered, LocalUnitDatabase baseline)
        {
            var indexes = new Dictionary<Kind, Dictionary<string, JObject>>();
            foreach (var entry in data.Entries)
            {
                if (entry.Kind is Kind.Units or Kind.Chassis ||
                    entry.Kind == Kind.Factions && baseline.EditorHasId(Kind.Factions, entry.Id)) continue;
                if (!indexes.TryGetValue(entry.Kind, out var index))
                    indexes[entry.Kind] = index = registered(entry.Kind).ToDictionary(row => row.Id, row => row.Properties);
                bool exists = index.TryGetValue(entry.Id, out var original);
                LocalUnitDatabase.RequireNewId(entry, exists);
                var properties = exists ? (JObject)original.DeepClone() : new JObject();
                properties.Merge(entry.Properties, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                if (entry.Kind == Kind.Pilots)
                {
                    var pilot = properties.ToObject<ArmyFilePilot>();
                    pilot.Validate();
                    if (pilot.Spa.Any(code => PilotRules.TrainingCost(code) <= 0))
                        throw new InvalidDataException("A pilot preset contains an unsupported SPA.");
                    continue;
                }
                if (properties["name"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)properties["name"]))
                    throw new InvalidDataException("The entry needs a name.");
                switch (entry.Kind)
                {
                    case Kind.Factions:
                        LocalUnitDatabase.Keys(properties, "name");
                        break;
                    case Kind.Terrain:
                        LocalUnitDatabase.Keys(properties, "name", "terrainId", "color");
                        Reference(index, properties, "terrainId", original);
                        if (properties["color"] is not JArray color || color.Count != 3 ||
                            color.Any(channel => channel.Type is not (JTokenType.Float or JTokenType.Integer) || (double)channel is < 0 or > 1))
                            throw new InvalidDataException("Terrain color must have three RGB channels from 0 to 1.");
                        break;
                    case Kind.Objects:
                        LocalUnitDatabase.Keys(properties, "name", "assetId");
                        Reference(index, properties, "assetId", original);
                        break;
                    case Kind.BattlefieldSupport:
                        LocalUnitDatabase.Keys(properties, "name", "supportId");
                        Reference(index, properties, "supportId", original);
                        break;
                    case Kind.ObjectiveAssets:
                        LocalUnitDatabase.Keys(properties, "name", "height", "construction", "cargo", "hidden");
                        if (properties["hidden"]?.Type != JTokenType.Boolean)
                            throw new InvalidDataException("Objective visibility must be true or false.");
                        _ = new ScenarioSite(entry.Id, (string)properties["name"], default, Number("height"), Number("construction"),
                            Number("cargo"), (bool)properties["hidden"]);
                        break;
                }

                int Number(string key) => properties[key]?.Type == JTokenType.Integer ? (int)properties[key] :
                    throw new InvalidDataException($"Expected an integer for {key}.");
            }
        }

        internal static string DisplayName(Kind kind, string id, string original) =>
            (string)Entry(kind, id)?.Properties["name"] ?? original;

        internal static bool Disabled(Kind kind, string id) => Entry(kind, id)?.Disabled == true;

        internal static Color TerrainColor(string id, Color original)
        {
            if (Entry(Kind.Terrain, id) is not { Disabled: false } entry || entry.Properties["color"] is not JArray color || color.Count != 3)
                return original;
            return new Color((float)color[0], (float)color[1], (float)color[2]);
        }

        internal static IEnumerable<(string Id, string Name)> CustomFactions() =>
            (Current?.EntriesFor(Kind.Factions) ?? Enumerable.Empty<Record>())
                .Where(entry => !entry.Disabled && entry.Id.StartsWith("custom:", StringComparison.Ordinal))
                .Select(entry => (entry.Id, (string)entry.Properties["name"]));

        internal static IEnumerable<(string Id, string Name)> SupportChoices() =>
            (Current?.EntriesFor(Kind.BattlefieldSupport) ?? Enumerable.Empty<Record>())
                .Where(entry => !entry.Disabled && entry.Id.StartsWith("custom:", StringComparison.Ordinal))
                .Select(entry => ((string)entry.Properties["supportId"], (string)entry.Properties["name"]));

        internal static readonly string[] SiteTypes = { "Building", "Cargo", "Protected asset", "Hidden target", "Location" };

        internal static string SiteId(string name) => name.ToLowerInvariant().Replace(' ', '-');

        internal static JObject SiteProperties(string name) => new()
        {
            ["name"] = name, ["height"] = name is "Building" or "Protected asset" or "Hidden target" ? 2 : 0,
            ["construction"] = 6, ["cargo"] = name == "Cargo" ? 1 : 0, ["hidden"] = name == "Hidden target"
        };

        private static Record SiteOverride(string key) => Entry(Kind.ObjectiveAssets,
            key.StartsWith("custom:", StringComparison.Ordinal) ? key : SiteId(key));

        internal static int SiteHeight(string key)
        {
            if (key == null || !key.StartsWith("newsite:", StringComparison.Ordinal)) return 0;
            string name = key.Substring(8);
            return (int?)SiteOverride(name)?.Properties["height"] ?? (name is "Building" or "Protected asset" or "Hidden target" ? 2 : 0);
        }

        internal static ScenarioSiteFile Site(string key)
        {
            if (key == null || !key.StartsWith("newsite:", StringComparison.Ordinal)) return null;
            string name = key.Substring(8);
            var record = SiteOverride(name);
            var properties = SiteProperties(name);
            if (record != null) properties.Merge(record.Properties);
            return new ScenarioSiteFile
            {
                CatalogId = record?.Id ?? SiteId(name),
                Name = (string)properties["name"], Height = (int)properties["height"], Construction = (int)properties["construction"],
                Cargo = (int)properties["cargo"], Hidden = (bool)properties["hidden"]
            };
        }

        private static void Reference(Dictionary<string, JObject> index, JObject properties, string name, JObject original)
        {
            if (properties[name]?.Type != JTokenType.String || !index.ContainsKey((string)properties[name]))
                throw new InvalidDataException($"Unknown {name} reference.");
            if (original != null && !JToken.DeepEquals(properties[name], original[name]))
                throw new InvalidDataException($"The source {name} is fixed. Create a preset to reference another entry.");
        }
    }
}
