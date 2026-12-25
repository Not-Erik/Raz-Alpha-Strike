using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal static class StrategicOverrides
    {
        internal const string Name = "strategic-overrides-v1.json";
        internal const string CustomPrefix = "custom:system:";
        internal static string PathName => Path.Combine(StrategicCatalogFile.Folder, Name);

        internal sealed class Document
        {
            public int Version = 1;
            public SystemEdit[] Systems = Array.Empty<SystemEdit>();
            public FactionEdit[] Factions = Array.Empty<FactionEdit>();
            public StrategicHistoricalEvent[] Events = Array.Empty<StrategicHistoricalEvent>();
        }
        internal sealed class SystemEdit
        {
            public string Id, Name;
            public double? X, Y;
            public bool Relocate;
            public StrategicFact[] Facts = Array.Empty<StrategicFact>();
        }
        internal sealed class FactionEdit
        {
            public string Id, Name, CapitalSystemId;
            public int? Rgb;
            public StrategicFact[] Facts = Array.Empty<StrategicFact>();
        }

        internal static readonly string[] ProductionKeys =
            { "production", "battlemechProduction", "vehicleProduction", "battleArmorProduction", "equipmentProduction" };
        internal static readonly (string Key, string Label)[] SystemFields =
        {
            ("name", "Historical name"), ("alias", "Alias"), ("faction", "Ownership claims"),
            ("colonizationDate", "Colonization date"), ("abandonmentDate", "Abandonment date"),
            ("biomes", "Biomes"), ("gravity", "Gravity (g)"), ("atmosphere", "Atmosphere"),
            ("pressure", "Pressure"), ("composition", "Atmospheric composition"), ("temperature", "Temperature (°C)"),
            ("water", "Surface water (%)"), ("population", "Population"),
            ("wealth", "Wealth (1–5)"), ("technology", "Technology (1–5)"), ("industry", "Industry (1–5)"),
            ("battlemechProduction", "BattleMech products"), ("vehicleProduction", "Vehicle products"),
            ("battleArmorProduction", "Battle armor products"), ("equipmentProduction", "Equipment products"),
            ("production", "Other production"), ("spaceport", "Spaceports"), ("repairFacility", "Repair facilities"),
            ("zenithCharge", "Zenith recharge station"), ("nadirCharge", "Nadir recharge station"),
            ("spectralType", "Stellar type"), ("rechargeHours", "Recharge duration (hours)"), ("transitDays", "Transit (days)"),
            ("hpg", "HPG"), ("hiringHall", "Hiring hall"), ("militaryFacility", "Military facility"),
            ("economicTier", "Strategic economy tier (0–6)"), ("garrisonTier", "Garrison tier (0–6)"),
            ("garrisonPv", "Opening garrison PV"), ("regularGarrisonPv", "Regular PV committed to garrison"),
            ("regionalCapital", "Regional capital (true/false)"), ("logisticsHub", "Hub (None/Industrial/Regional/Primary)"),
            ("grossMilitaryProduction", "Gross monthly military PV")
        };
        internal static readonly (string Key, string Label)[] FactionFields =
        {
            ("name", "Faction name"), ("capitalId", "Capital"), ("regularReferencePv", "Regular reference PV"),
            ("openingCommittedPv", "Regular PV already committed")
        };

        internal static StrategicCatalog LoadBaseline()
        {
            var path = Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName);
            return File.Exists(path) ? StrategicCatalogFile.Read(path) : new StrategicCatalog();
        }

        internal static Document Load() => File.Exists(PathName) ? Read(PathName) : new Document();

        internal static Document Read(string path) => JsonConvert.DeserializeObject<Document>(File.ReadAllText(path), StrategicCatalogFile.Format)
            ?? throw new InvalidDataException("Empty strategic overrides.");

        internal static void Write(string path, Document data, bool overwrite)
        {
            if (!overwrite && File.Exists(path)) throw new IOException("An override file already exists at this path.");
            StrategicCatalogFile.AtomicWrite(path, stream =>
            {
                using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true);
                using var json = new JsonTextWriter(writer) { Formatting = Formatting.Indented };
                JsonSerializer.Create(StrategicCatalogFile.Format).Serialize(json, data);
            });
        }

        internal static StrategicCatalog Apply(StrategicCatalog baseline, Document data, ISet<string> validatePlacement = null)
        {
            StrategicSimulation.ValidateHistory(data.Events);
            if (data == null || data.Version != 1 || data.Systems == null || data.Factions == null)
                throw new InvalidDataException("Unsupported strategic override schema.");
            if (data.Systems.Length == 0 && data.Factions.Length == 0) return baseline;
            var systems = baseline.Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);
            var factions = baseline.Factions.ToDictionary(f => f.Id, StringComparer.Ordinal);
            var editedIds = new HashSet<string>(StringComparer.Ordinal);
            var namedBodies = baseline.Systems.Where(s => !s.Connector).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var edit in data.Systems)
            {
                if (edit == null || string.IsNullOrWhiteSpace(edit.Id) || !editedIds.Add(edit.Id))
                    throw new InvalidDataException("Missing or duplicate system override ID.");
                systems.TryGetValue(edit.Id, out var existing);
                if (existing?.Connector == true || existing == null && !edit.Id.StartsWith(CustomPrefix, StringComparison.Ordinal))
                    throw new InvalidDataException("System override references a missing named system or a connector.");
                var name = edit.Name?.Trim() ?? existing?.Name;
                var x = edit.X ?? existing?.X ?? double.NaN;
                var y = edit.Y ?? existing?.Y ?? double.NaN;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || double.IsNaN(x) || double.IsNaN(y) ||
                    Math.Abs(x) > 100000 || Math.Abs(y) > 100000)
                    throw new InvalidDataException("Set a system name and finite coordinates of at most ±100,000 LY.");
                if (existing?.Id == "mekhq:system:Terra" && (x != 0 || y != 0))
                    throw new InvalidDataException("Terra defines the strategic coordinate origin.");
                var primary = existing == null || existing.Primary < 0 ? 0 : existing.Primary;
                var facts = Merge(edit.Name == null ? existing?.Facts : existing?.Facts.Where(f =>
                    f.Date != 0 || f.Key != "name" || f.Body != primary).ToArray(), edit.Facts, primary, factions, false, namedBodies);
                systems[edit.Id] = new StrategicSystem { Id = edit.Id, Name = name, X = x, Y = y, Primary = primary,
                    Entry = existing?.Entry,
                    SucsId = existing?.SucsId, Facts = facts };
                namedBodies.Add(edit.Id);
            }
            var coordinates = new HashSet<(double X, double Y)>();
            foreach (var system in systems.Values.Where(s => !s.Connector))
            {
                if (!coordinates.Add((system.X, system.Y))) throw new InvalidDataException("Two named systems have identical astronomical coordinates.");
            }
            if (data.Systems.Length != 0)
            {
                var layout = new StrategicHexLayout(systems.Values);
                var collisions = layout.Positions.Values.GroupBy(p => p.Preferred)
                    .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
                foreach (var edit in data.Systems)
                {
                    var position = layout.Positions[edit.Id];
                    if (validatePlacement?.Contains(edit.Id) == true && !edit.Relocate && collisions.Contains(position.Preferred))
                    {
                        var cell = position.Preferred;
                        throw new InvalidDataException($"Hex ({cell.Q}, {cell.R}) is occupied. Adjust coordinates or allow nearest-free placement.");
                    }
                    (systems[edit.Id].Q, systems[edit.Id].R) = position.Assigned;
                }
            }

            var factionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var edit in data.Factions)
            {
                if (edit == null || string.IsNullOrWhiteSpace(edit.Id) || !factionIds.Add(edit.Id) ||
                    !factions.TryGetValue(edit.Id, out var original))
                    throw new InvalidDataException("Missing or duplicate faction override.");
                if (edit.Rgb is < 0 or > 0xffffff || edit.Name != null && string.IsNullOrWhiteSpace(edit.Name))
                    throw new InvalidDataException("A faction requires a name and valid RGB color.");
                if (edit.CapitalSystemId != null && !namedBodies.Contains(edit.CapitalSystemId))
                    throw new InvalidDataException("The capital must reference an available named system.");
                factions[edit.Id] = new StrategicFaction { Id = edit.Id, Name = edit.Name ?? original.Name,
                    Capital = original.Capital, CapitalSystemId = edit.CapitalSystemId, Rgb = edit.Rgb ?? original.Rgb,
                    Entry = original.Entry, HistoryId = original.HistoryId, ExistingId = original.ExistingId, MulIds = original.MulIds,
                    Facts = Merge(edit.Name == null ? original.Facts : original.Facts.Where(f => f.Date != 0 || f.Key != "name").ToArray(),
                        edit.Facts, -1, factions, true, namedBodies) };
            }
            var effective = new StrategicCatalog { Attribution = baseline.Attribution, Revision = baseline.Revision, Sources = baseline.Sources,
                Systems = systems.Values.OrderBy(s => s.Id, StringComparer.Ordinal).ToArray(),
                Factions = factions.Values.OrderBy(f => f.Id, StringComparer.Ordinal).ToArray() };
            effective.Validate();
            return effective;
        }

        private static StrategicFact[] Merge(StrategicFact[] baseline, StrategicFact[] facts, int primary,
            IReadOnlyDictionary<string, StrategicFaction> factions, bool faction, ISet<string> namedBodies)
        {
            if (facts == null || facts.Length > 4096) throw new InvalidDataException("Invalid override history.");
            var names = new HashSet<(string, int)>();
            var newFacts = new List<StrategicFact>(facts.Length);
            foreach (var fact in facts)
            {
                if (fact == null || fact.Values == null || fact.Values.Length > 128 || !names.Add((fact.Key, fact.Date)) ||
                    fact.Date != 0 && !StrategicDate.Valid(fact.Date) || fact.Values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 200))
                    throw new InvalidDataException("Invalid or duplicate override field/date.");
                var validKey = (faction ? FactionFields : SystemFields).Any(f => f.Key == fact.Key);
                if (!validKey || fact.Key != "faction" && fact.Values.Length == 0) throw new InvalidDataException("Choose a field and value.");
                var value = fact.Value;
                var field = fact.Key;
                if (field == "faction" && fact.Values.Any(owner => !factions.ContainsKey(owner) && owner is not ("IND" or "ABN" or "UND" or "NONE")))
                    throw new InvalidDataException("Select an available ownership code.");
                if (field == "capitalId" && !namedBodies.Contains(value))
                    throw new InvalidDataException("The dated capital must reference a named system.");
                if (field is "colonizationDate" or "abandonmentDate" && StrategicDate.Parse(value) == 0)
                    throw new InvalidDataException("Use YYYY-MM-DD for settlement dates.");
                if (field is "wealth" or "technology" or "industry" &&
                    (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rating) || rating is < 1 or > 5))
                    throw new InvalidDataException("Economic and industrial ratings range from one to five.");
                if (field == "population" && (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var population) || population < 0))
                    throw new InvalidDataException("Population must be a non-negative whole number.");
                if (field is "economicTier" or "garrisonTier" or "garrisonPv" or "regularGarrisonPv" or "grossMilitaryProduction" or
                    "regularReferencePv" or "openingCommittedPv" &&
                    (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int pv) || pv < 0 ||
                        field is "economicTier" or "garrisonTier" && pv > 6))
                    throw new InvalidDataException("Enter a non-negative whole number within the stated range.");
                if (field == "logisticsHub" && (!Enum.TryParse(value, true, out StrategicHub hub) || !Enum.IsDefined(typeof(StrategicHub), hub)))
                    throw new InvalidDataException("Choose None, Industrial, Regional or Primary for the hub.");
                if (field == "regionalCapital" && !bool.TryParse(value, out _))
                    throw new InvalidDataException("Enter true or false for regional capital.");
                if (field is "temperature" or "gravity" or "water" or "rechargeHours" or "transitDays")
                {
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                        double.IsNaN(number) || double.IsInfinity(number) || field != "temperature" && number < 0 || field == "water" && number > 100)
                        throw new InvalidDataException("Enter a finite environmental or travel value within its allowed range.");
                }
                int body = field is "zenithCharge" or "nadirCharge" or "spectralType" or "rechargeHours" or "transitDays" ? -1 : primary;
                newFacts.Add(new StrategicFact { Key = field, Date = fact.Date, Body = body, Evidence = StrategicEvidence.Override,
                    Values = fact.Values.ToArray() });
            }
            // Overrides on a given field/date supersede source entries for that body on that date.
            return (baseline ?? Array.Empty<StrategicFact>()).Concat(newFacts).OrderBy(f => f.Date).ToArray();
        }
    }
}
