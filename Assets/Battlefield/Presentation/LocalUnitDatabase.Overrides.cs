using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using static AlphaStrike.Battlefield.DatabaseOverrides;

namespace AlphaStrike.Battlefield
{
    public sealed partial class LocalUnitDatabase
    {
        internal readonly struct EditorEntry
        {
            internal readonly string Id, Label;
            internal readonly bool Disabled;
            internal EditorEntry(string id, string label, bool disabled = false) =>
                (Id, Label, Disabled) = (id, label, disabled);
        }

        private HashSet<(Kind, string)> disabled = new();

        internal IEnumerable<EditorEntry> EditorEntries(Kind kind) => kind switch
        {
            Kind.Units => variants.Values.Select(row => new EditorEntry(row.id,
                (row.metadata.chassis + " " + row.metadata.model).Trim(), disabled.Contains((kind, row.id)))),
            Kind.Chassis => chassis.Values.Select(row => new EditorEntry(row.id, row.name, disabled.Contains((kind, row.id)))),
            Kind.Factions => nativeFactions.Select(row => new EditorEntry($"mul:{row.Key}", EditorFactionLabel(row.Key),
                disabled.Contains((kind, $"mul:{row.Key}")))),
            _ => Array.Empty<EditorEntry>()
        };

        private Dictionary<int, string> factionLabels = new();
        private string EditorFactionLabel(int id) => factionLabels.GetValueOrDefault(id) ?? nativeFactions.GetValueOrDefault(id);

        internal JObject EditorProperties(Kind kind, string id) => id == null ? null : kind switch
        {
            Kind.Units when variants.TryGetValue(id, out var row) => UnitProperties(row),
            Kind.Chassis when chassis.TryGetValue(id, out var row) => JObject.FromObject(new { row.name, row.unitClass }),
            Kind.Factions when HasNativeFaction(id) => new JObject { ["name"] = EditorFactionLabel(int.Parse(id.AsSpan(4))) },
            _ => null
        };

        private static JObject UnitProperties(Variant variant) => JObject.FromObject(new
        {
            variant.chassisId, variant.unitClass, variant.introductionYear,
            metadata = new { variant.metadata.chassis, variant.metadata.model, variant.metadata.techBase, variant.metadata.role },
            movement = variant.movement,
            card = variant.card == null ? null : new
            {
                variant.card.PV, variant.card.SZ, variant.card.TMM, variant.card.OV, variant.card.Arm, variant.card.Str,
                variant.card.dmg
            }
        });

        internal string EditorChassis(string id) => id != null && variants.TryGetValue(id, out var row) ? row.chassisId : null;

        internal string EditorChassisModel(string owner)
        {
            foreach (var row in variants.Values)
            {
                if (row.chassisId != owner) continue;
                var asset = MechGameplayVisuals.AssetIdFor(row.visualSource ?? row.id, row.metadata.chassis,
                    row.card?.SZ ?? 2, null, row.unitClass is "BattleMech" or "IndustrialMech");
                if (asset != null) return asset;
            }
            return null;
        }

        internal string[] EditorAbilities(string id) => id != null && variants.TryGetValue(id, out var row)
            ? row.card?.specials ?? Array.Empty<string>() : Array.Empty<string>();

        internal bool EditorHasId(Kind kind, string id) => kind switch
        {
            Kind.Units => id != null && variants.ContainsKey(id),
            Kind.Chassis => id != null && chassis.ContainsKey(id),
            Kind.Factions => HasNativeFaction(id),
            _ => false
        };

        internal static LocalUnitDatabase EmptyForEditor() => new(new Snapshot
        {
            schemaVersion = SchemaVersion, variants = Array.Empty<Variant>(),
            chassis = Array.Empty<Chassis>(), modelReferences = Array.Empty<ModelReference>()
        }, UnitUnlockPolicy.LoadDefault());

        internal LocalUnitDatabase WithOverrides(Document data)
        {
            var current = (LocalUnitDatabase)MemberwiseClone();
            current.variants = new Dictionary<string, Variant>(variants, StringComparer.Ordinal);
            current.chassis = new Dictionary<string, Chassis>(chassis, StringComparer.Ordinal);
            current.disabled = new HashSet<(Kind, string)>();
            current.factionLabels = new Dictionary<int, string>();
            foreach (var entry in data.Entries)
            {
                if (entry.Disabled) current.disabled.Add((entry.Kind, entry.Id));
                if (entry.Kind == Kind.Chassis) current.ApplyChassis(entry, this);
                if (entry.Kind == Kind.Factions) current.ApplyFaction(entry);
            }
            foreach (var entry in data.Entries)
                if (entry.Kind == Kind.Units) current.ApplyVariant(entry, this);
            foreach (string id in data.ChassisModels.Keys)
                if (!current.chassis.ContainsKey(id)) throw new InvalidDataException($"Unknown chassis: {id}.");
            foreach (string id in data.VariantModels.Keys)
                if (!current.variants.ContainsKey(id)) throw new InvalidDataException($"Unknown unit: {id}.");
            foreach (string id in data.VariantPaint.Keys)
                if (!current.variants.ContainsKey(id)) throw new InvalidDataException("A painted variant is missing from the database.");
            return current;
        }

        internal void AdoptOverrides(LocalUnitDatabase update)
        {
            variants = update.variants;
            chassis = update.chassis;
            disabled = update.disabled;
            factionLabels = update.factionLabels;
        }

        private void ApplyChassis(Record entry, LocalUnitDatabase baseline)
        {
            baseline.chassis.TryGetValue(entry.Id, out var original);
            RequireNewId(entry, original != null);
            Keys(entry.Properties, "name", "unitClass");
            var value = Merge(original == null ? new JObject() : baseline.EditorProperties(Kind.Chassis, entry.Id), entry.Properties);
            var row = value.ToObject<Chassis>();
            row.id = entry.Id;
            row.modelReferenceId = original?.modelReferenceId;
            if (string.IsNullOrWhiteSpace(row.name) || string.IsNullOrWhiteSpace(row.unitClass) ||
                original != null && original.unitClass != row.unitClass)
                throw new InvalidDataException($"Invalid name or changed unit class for chassis {entry.Id}.");
            chassis[entry.Id] = row;
        }

        private void ApplyFaction(Record entry)
        {
            if (!HasNativeFaction(entry.Id)) return; // User-defined factions carry no MUL claims.
            Keys(entry.Properties, "name");
            if (entry.Properties.TryGetValue("name", out var value))
            {
                if (value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)value))
                    throw new InvalidDataException("Faction display name is required.");
                factionLabels[int.Parse(entry.Id.AsSpan(4))] = (string)value;
            }
        }

        private void ApplyVariant(Record entry, LocalUnitDatabase baseline)
        {
            baseline.variants.TryGetValue(entry.Id, out var original);
            RequireNewId(entry, original != null);
            var patch = entry.Properties;
            Keys(patch, "chassisId", "unitClass", "introductionYear", "metadata", "movement", "card");
            if (patch["metadata"] is JObject metadata) Keys(metadata, "chassis", "model", "techBase", "role");
            if (patch["card"] is JObject card)
            {
                Keys(card, "PV", "SZ", "TMM", "OV", "Arm", "Str", "dmg");
                if (card["dmg"] is JObject damage) Keys(damage, "dmgS", "dmgM", "dmgL", "dmgE");
            }
            if (patch["movement"] is JArray movement)
                foreach (var move in movement)
                {
                    if (move is not JObject item || item["mode"]?.Type != JTokenType.String ||
                        item["inches"]?.Type != JTokenType.Integer || (int)item["inches"] < 0 ||
                        item["primary"]?.Type != JTokenType.Boolean)
                        throw new InvalidDataException("Each movement entry needs a mode, nonnegative inches and primary flag.");
                    Keys(item, "mode", "inches", "primary");
                }

            var inherited = original;
            if (entry.SourceId != null && !baseline.variants.TryGetValue(entry.SourceId, out inherited))
                throw new InvalidDataException($"The duplicate source {entry.SourceId} is missing.");
            var data = Merge(inherited == null ? new JObject() : JObject.FromObject(inherited), patch);
            var row = data.ToObject<Variant>();
            row.id = entry.Id;
            if (!chassis.TryGetValue(row.chassisId ?? "", out var owner) || row.unitClass != owner.unitClass ||
                row.metadata == null || string.IsNullOrWhiteSpace(row.metadata.chassis) ||
                original != null && (row.chassisId != original.chassisId || row.unitClass != original.unitClass ||
                    row.introductionYear != original.introductionYear))
                throw new InvalidDataException($"Invalid chassis reference, metadata or changed historical identity for {entry.Id}.");
            if (inherited == null)
            {
                if (!(row.introductionYear > 0) || row.card == null)
                    throw new InvalidDataException("Custom units need an introduction year and a complete card.");
                row.card.TP = row.unitClass switch
                {
                    "BattleMech" => "BM", "IndustrialMech" => "IM", "CombatVehicle" or "Vtol" => "CV",
                    "SupportVehicle" => "SV", "BattleArmor" => "BA", _ => null
                };
                row.card.usesOV = row.unitClass is "BattleMech" or "IndustrialMech";
                row.simulationAbilities = Array.Empty<string>();
                row.card.specials = Array.Empty<string>();
            }
            row.supportReason = inherited?.supportReason ?? row.implementationBlock ?? ValidateSimulationProfile(row);
            if (entry.SourceId != null && row.chassisId == inherited.chassisId && inherited.movement != null &&
                row.movement?.Select(move => move.mode).SequenceEqual(inherited.movement.Select(move => move.mode)) == true)
                row.visualSource = entry.SourceId;
            if (row.supportReason != null && inherited?.supportReason == null)
                throw new InvalidDataException(row.supportReason);
            if (row.card != null && row.movement != null && (original == null || patch["movement"] != null))
                row.card.MV = string.Join("/", row.movement.Where(move => move != null).Select(move => $"{move.inches}{move.mode}"));
            variants[entry.Id] = row;
        }

        internal static void RequireNewId(Record entry, bool exists)
        {
            if (!exists && !entry.Id.StartsWith("custom:", StringComparison.Ordinal))
                throw new InvalidDataException($"Entry {entry.Id} is missing from the baseline. Custom IDs begin with custom:.");
        }

        internal static void Keys(JObject value, params string[] names)
        {
            if (value.Properties().Any(property => !names.Contains(property.Name, StringComparer.Ordinal)))
                throw new InvalidDataException("Properties include an unsupported or protected field.");
        }

        private static JObject Merge(JObject source, JObject patch)
        {
            source.Merge(patch, new JsonMergeSettings
            {
                MergeArrayHandling = MergeArrayHandling.Replace,
                MergeNullValueHandling = MergeNullValueHandling.Merge
            });
            return source;
        }

        internal static JObject Difference(JObject original, JObject proposed)
        {
            var patch = new JObject();
            foreach (var property in proposed.Properties())
            {
                var before = original?[property.Name];
                if (JToken.DeepEquals(before, property.Value)) continue;
                patch[property.Name] = before is JObject baseline && property.Value is JObject revised
                    ? Difference(baseline, revised) : property.Value.DeepClone();
            }
            return patch;
        }
    }
}
