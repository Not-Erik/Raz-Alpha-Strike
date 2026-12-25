using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class DatabaseEditorView
    {
        private bool IsStrategic => tabMode is Tab.Systems or Tab.Factions or Tab.Events;
        private bool IsEvent => tabMode == Tab.Events;
        private bool IsSystem => tabMode == Tab.Systems;
        private StrategicCatalog strategicBaseline, strategicEffective;
        private StrategicHexLayout strategicLayout;
        private StrategicOverrides.Document strategicData;
        private Task<(StrategicCatalog Base, StrategicOverrides.Document Data, StrategicCatalog Effective)> strategicLoading;
        private Dictionary<string, StrategicSystem> strategicSystems = new(StringComparer.Ordinal);
        private Dictionary<string, StrategicFaction> strategicFactions = new(StringComparer.Ordinal);
        private int historyPage;
        private StrategicHistoricalEvent[] baselineEvents, effectiveEvents = Array.Empty<StrategicHistoricalEvent>();

        private void BeginStrategicLoad()
        {
            if (strategicBaseline != null || strategicLoading != null) return;
            strategicLoading = LoadStrategic();
        }

        private static async Task<(StrategicCatalog Base, StrategicOverrides.Document Data, StrategicCatalog Effective)> LoadStrategic()
        {
            try
            {
                var atlas = await StrategicAtlasCache.Load().ConfigureAwait(false);
                // The editor owns its draft. The shared catalogs are read-only.
                return (StrategicAtlasCache.For(atlas).Baseline, StrategicOverrides.Load(), atlas.Catalog);
            }
            catch (FileNotFoundException) when (!File.Exists(Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName)) &&
                                                !File.Exists(StrategicOverrides.PathName))
            {
                var empty = new StrategicCatalog();
                return (empty, new StrategicOverrides.Document(), empty);
            }
        }

        private void PollStrategic()
        {
            if (strategicLoading == null || !strategicLoading.IsCompleted) return;
            var completed = strategicLoading;
            strategicLoading = null;
            if (!completed.IsCompletedSuccessfully)
            {
                if (IsStrategic) status.text = "Strategic data unavailable: " + completed.Exception?.GetBaseException().Message;
                return;
            }
            (strategicBaseline, strategicData, strategicEffective) = completed.Result;
            IndexStrategic();
            if (!IsStrategic) return;
            Refresh(true);
            RefreshStrategicSelection();
        }

        private void IndexStrategic()
        {
            strategicLayout = new StrategicHexLayout(strategicEffective.Systems);
            strategicSystems = strategicEffective.Systems.Where(s => !s.Connector).ToDictionary(s => s.Id, StringComparer.Ordinal);
            strategicFactions = strategicEffective.Factions.ToDictionary(f => f.Id, StringComparer.Ordinal);
            baselineEvents ??= CampaignStrategic.BaselineTimeline();
            effectiveEvents = CampaignStrategic.MergeTimeline(baselineEvents, strategicData.Events);
        }

        private IEnumerable<LocalUnitDatabase.EditorEntry> StrategicEntries()
        {
            if (IsEvent) return effectiveEvents.Select(item => new LocalUnitDatabase.EditorEntry(item.Id, $"{item.Date} · {item.Label}"));
            if (IsSystem)
                return strategicSystems.Values.Select(s => new LocalUnitDatabase.EditorEntry(s.Id, s.Name));
            return strategicFactions.Values.Select(f => new LocalUnitDatabase.EditorEntry(f.Id, f.Name));
        }

        private void SelectStrategic(string key)
        {
            id = key;
            section = Section.General;
            editingNew = candidateDisabled = false;
            sourceId = null;
            historyPage = 0;
            draft = null;
            if (key != null && strategicData != null)
            {
                var serializer = JsonSerializer.Create(StrategicCatalogFile.Format);
                draft = IsEvent ? EventDraft(effectiveEvents.Single(item => item.Id == key)) : IsSystem
                    ? JObject.FromObject(strategicData.Systems.FirstOrDefault(edit => edit.Id == key) ?? new StrategicOverrides.SystemEdit { Id = key }, serializer)
                    : JObject.FromObject(strategicData.Factions.FirstOrDefault(edit => edit.Id == key) ?? new StrategicOverrides.FactionEdit { Id = key }, serializer);
                draft.Remove("Id");
                if (!IsSystem && draft["Rgb"] is JValue rgb) draft["Rgb"] = ((int)rgb).ToString("X6", CultureInfo.InvariantCulture);
            }
            status.text = strategicLoading != null ? "Loading local atlas…" : "";
            RefreshStrategicSelection();
        }

        private void RefreshStrategicSelection()
        {
            title.text = IsEvent ? (string)draft?["Label"] ?? "Historical events" : Name(draft) ?? (IsSystem ? strategicSystems.GetValueOrDefault(id ?? "")?.Name :
                strategicFactions.GetValueOrDefault(id ?? "")?.Name) ?? (IsSystem ? "Systems" : "Factions");
            toggle.gameObject.SetActive(false);
            duplicate.gameObject.SetActive(false);
            create.gameObject.SetActive(IsSystem || IsEvent);
            create.interactable = strategicData != null;
            validate.gameObject.SetActive(true);
            save.gameObject.SetActive(true);
            restore.gameObject.SetActive(true);
            validate.interactable = save.interactable = draft != null;
            restore.interactable = id != null && (IsEvent ? strategicData?.Events.Any(item => item.Id == id) : IsSystem ? strategicData?.Systems.Any(s => s.Id == id) :
                strategicData?.Factions.Any(f => f.Id == id)) == true;
            BuildForm();
            StrategicContext();
            browser.Refresh();
        }

        private void NewStrategic(bool copy)
        {
            if (IsEvent && !copy && strategicData != null)
            {
                history.Sync(Capture());
                id = "local-event-" + Guid.NewGuid().ToString("N");
                editingNew = true;
                section = Section.General;
                draft = EventDraft(new StrategicHistoricalEvent { Date = 30610101, Label = "New historical event" });
                RefreshStrategicSelection();
                history.Record(Capture());
                return;
            }
            if (!IsSystem || copy || strategicData == null) return;
            history.Sync(Capture());
            id = StrategicOverrides.CustomPrefix + Guid.NewGuid().ToString("N");
            editingNew = true;
            section = Section.General;
            historyPage = 0;
            draft = new JObject { ["Name"] = "Custom system", ["Facts"] = new JArray() };
            RefreshStrategicSelection();
            history.Record(Capture());
            status.text = "Set coordinates and validate the proposed placement.";
        }

        private void StrategicForm()
        {
            if (IsEvent) { EventForm(); return; }
            if (draft == null)
            {
                Read(IsSystem ? "Systems" : "Factions", strategicLoading != null ? "Loading external data." :
                    "Select an entry. Source data stays immutable; saved edits are local overrides.", 62);
                return;
            }
            if (section == Section.General)
            {
                Text(draft, "Name", "Name override", limit: 128);
                if (IsSystem)
                {
                    Text(draft, "X", "Original X (LY)", limit: 24);
                    Text(draft, "Y", "Original Y (LY)", limit: 24);
                    Check("Resolve occupied hex", (bool?)draft["Relocate"] == true, enabled => draft["Relocate"] = enabled);
                    // This checkbox belongs to strategic placement, not the shared enable/disable state.
                    availabilityEnabled = null;
                }
                else
                {
                    Text(draft, "Rgb", "Color (hex RGB)", limit: 7);
                    Choice(draft, "CapitalSystemId", "Capital override", strategicSystems.Values
                        .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Select(s => (s.Id, s.Name)).Prepend(("", "Source capital")));
                }
            }
            else if (section == Section.Abilities && IsSystem)
            {
                Read("Properties", "Blank uses the source. Dated overrides are managed in Availability.", 50);
                foreach (var field in StrategicOverrides.SystemFields.Where(f => f.Key is not ("name" or "alias" or "faction")))
                    EditDefault(field.Key, field.Label);
            }
            else if (section == Section.Abilities)
            {
                Read("Faction properties", "Use Availability for dated names and capitals.", 48);
                foreach (var field in StrategicOverrides.FactionFields.Where(field => field.Key is "regularReferencePv" or "openingCommittedPv"))
                    EditDefault(field.Key, field.Label);
            }
            else StrategicHistoryForm();
        }

        private void EditDefault(string key, string caption)
        {
            var existing = Facts().OfType<JObject>().FirstOrDefault(f => (string)f["Key"] == key && (int?)f["Date"] == 0);
            var item = new JObject { ["Value"] = string.Join("; ", (existing?["Values"] as JArray)?.Values<string>() ?? Array.Empty<string>()) };
            Text(item, "Value", caption, limit: 160, onChanged: value =>
            {
                if (existing != null) existing.Remove();
                existing = null;
                if (string.IsNullOrWhiteSpace(value)) return;
                existing = new JObject { ["Key"] = key, ["Date"] = 0, ["Values"] = Tokens(value) };
                Facts().Add(existing);
            });
        }

        private static JObject EventDraft(StrategicHistoricalEvent entry)
        {
            var form = JObject.FromObject(entry);
            form.Remove("Id");
            form["Kind"] = entry.Kind.ToString();
            form["Systems"] = string.Join("; ", entry.Systems);
            form["AlternateOwners"] = string.Join("; ", entry.AlternateOwners);
            return form;
        }

        private void EventForm()
        {
            if (draft == null)
            {
                Read("Historical events", "Select a dated event. Overrides apply when starting a new strategic campaign.");
                return;
            }
            Text(draft, "Label", "Event label", limit: 140);
            Number(draft, "Date", "Date (YYYYMMDD)");
            Choice(draft, "Kind", "Event type", Enum.GetNames(typeof(StrategicEventKind)).Select(key => (key, key)));
            var factions = strategicFactions.Values.OrderBy(item => item.Name, StringComparer.Ordinal)
                .Select(item => (item.Id, item.Name)).Prepend(("", "None")).ToArray();
            Choice(draft, "A", "First participant", factions);
            Choice(draft, "B", "Second participant", factions);
            Choice(draft, "AlternateA", "Fallback first participant", factions);
            Choice(draft, "AlternateB", "Fallback second participant", factions);
            Text(draft, "War", "Linked war identifier");
            Choice(draft, "Site", "Location", strategicSystems.Values.OrderBy(item => item.Name, StringComparer.Ordinal)
                .Select(item => (item.Id, item.Name)).Prepend(("", "None")));
            Number(draft, "AllegianceDate", "Allegiance/front date (0 = none)");
            Number(draft, "FrontierDeploymentDate", "Forward deployment date (0 = none)");
            Number(draft, "DeploymentRegiments", "Already stationed regiments");
            Text(draft, "ReserveShare", "Reserve split % (blank = roll)", limit: 3);
            Text(draft, "Systems", "System references", limit: 1000);
            Text(draft, "AlternateOwners", "Alternate host faction codes", limit: 300);
            Text(draft, "Source", "Historical reference", limit: 300);
        }

        private void ApplyEvent(bool saveChanges)
        {
            var entry = (JObject)draft.DeepClone();
            entry["Id"] = id;
            entry["Systems"] = new JArray(Tokens((string)draft["Systems"] ?? ""));
            entry["AlternateOwners"] = new JArray(Tokens((string)draft["AlternateOwners"] ?? ""));
            string share = (string)draft["ReserveShare"];
            if (!string.IsNullOrWhiteSpace(share) && !int.TryParse(share, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                throw new InvalidDataException("Reserve share must be a whole percentage.");
            entry["ReserveShare"] = string.IsNullOrWhiteSpace(share) ? JValue.CreateNull() :
                new JValue(int.Parse(share, CultureInfo.InvariantCulture));
            foreach (string key in new[] { "A", "B", "Site", "War", "AlternateA", "AlternateB" })
                if (string.IsNullOrWhiteSpace((string)entry[key])) entry[key] = JValue.CreateNull();
            var item = entry.ToObject<StrategicHistoricalEvent>();
            if (item.Systems.Any(key => !strategicSystems.ContainsKey(key)) ||
                item.AlternateOwners.Any(key => !strategicFactions.ContainsKey(key)))
                throw new InvalidDataException("Use existing system and faction references.");
            if (item.Kind is StrategicEventKind.War or StrategicEventKind.Peace && string.IsNullOrWhiteSpace(item.War) ||
                item.Kind is not StrategicEventKind.Peace and not StrategicEventKind.Conference and not StrategicEventKind.Record &&
                (item.A == null || item.B == null || item.A == item.B) ||
                item.Kind == StrategicEventKind.Conference && item.Site == null)
                throw new InvalidDataException("Set the required war, participants or conference location.");
            history.Sync(Capture());
            var data = new StrategicOverrides.Document
            {
                Systems = strategicData.Systems, Factions = strategicData.Factions,
                Events = strategicData.Events.Where(value => value.Id != id).Append(item).ToArray()
            };
            AdoptStrategic(data, saveChanges);
            if (saveChanges) CaptureAfter();
            status.text = saveChanges ? "Historical event override saved." : "Historical event validated.";
        }

        private void StrategicHistoryForm()
        {
            var edits = Facts();
            var availableFields = IsSystem ? StrategicOverrides.SystemFields : StrategicOverrides.FactionFields;
            var world = IsSystem ? strategicSystems.GetValueOrDefault(id) : null;
            var faction = IsSystem ? null : strategicFactions.GetValueOrDefault(id);
            var source = IsSystem ? world?.Facts : faction?.Facts;
            var keys = IsSystem ? new[] { "faction", "name" } : new[] { "name", "capital" };
            // Display source history separately from drafts so an edit never serializes a copied baseline.
            var recent = source?.Where(f => f.Date > 0 && keys.Contains(f.Key) && f.Evidence != StrategicEvidence.Override)
                .Where(f => !IsSystem || f.Body == world.Primary || f.Key == "faction")
                .Reverse().Take(8).Select(f => $"{StrategicDate.Label(f.Date)}  {string.Join(" / ", f.Values.Select(OwnerLabel))}").ToArray();
            if (recent?.Length > 0) Read("Latest source entries", string.Join("\n", recent), 151);
            Read("Dated overrides", "Choose the effective date and value. An override at a source date replaces that field for the selected body.", 57);
            var actions = Row("Strategic history controls");
            Slice(actions, "Add entry", .37f, .67f, () => ChangeForm(() =>
            {
                edits.Add(new JObject { ["Key"] = IsSystem ? "faction" : "name", ["Date"] = 30611231, ["Values"] = new JArray() });
                historyPage = (edits.Count - 1) / 8;
            }, true));
            Slice(actions, "Previous", .68f, .84f, () => { historyPage = Math.Max(0, historyPage - 1); BuildForm(); })
                .interactable = historyPage > 0;
            Slice(actions, "Next", .85f, 1, () => { historyPage++; BuildForm(); })
                .interactable = (historyPage + 1) * 8 < edits.Count;
            foreach (var item in edits.OfType<JObject>().Skip(historyPage * 8).Take(8))
            {
                var key = (string)item["Key"];
                Choice(item, "Key", "Field", availableFields, selected: _ => item["Values"] = new JArray());
                var day = new JObject { ["Value"] = (int?)item["Date"] is int raw && raw > 0 ? StrategicDate.Label(raw) : "" };
                Text(day, "Value", "Effective date", limit: 10, onChanged: value =>
                    item["Date"] = value.Length == 0 ? 0 : StrategicDate.Parse(value) is var dateCode && dateCode > 0 ? dateCode : -1);
                var values = item["Values"] as JArray ?? new JArray();
                if (key == "faction")
                {
                    var row = Row("Ownership values");
                    FieldLabel(row, "Claimants");
                    Slice(row, "Add claimant", .37f, 1, () => PickClaimant(item));
                    foreach (var value in values.Values<string>())
                    {
                        var claim = Row("Claimant " + OwnerLabel(value));
                        FieldLabel(claim, OwnerLabel(value));
                        Slice(claim, "Remove claimant", .62f, 1, () => ChangeForm(() =>
                            item["Values"] = new JArray(values.Values<string>().Where(v => v != value)), true));
                    }
                }
                else if (key == "capitalId")
                {
                    var proposal = new JObject { ["Value"] = values.Values<string>().FirstOrDefault() };
                    Choice(proposal, "Value", "Capital", strategicSystems.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(s => (s.Id, s.Name)), selected: pick => item["Values"] = new JArray(pick));
                }
                else
                {
                    var value = new JObject { ["Value"] = string.Join("; ", values.Values<string>()) };
                    Text(value, "Value", "Value", limit: 160, onChanged: text => item["Values"] = Tokens(text));
                }
                var remove = Row("Remove history entry");
                Slice(remove, "Remove entry", .62f, 1, () => ChangeForm(() =>
                {
                    item.Remove();
                    historyPage = Math.Min(historyPage, Math.Max(0, edits.Count - 1) / 8);
                }, true));
            }
        }

        private static JArray Tokens(string value) => new(value.Split(';').Select(v => v.Trim()).Where(v => v.Length > 0));

        private void PickClaimant(JObject item)
        {
            CloseChoice();
            var options = strategicFactions.Values.Select(f => (f.Id, f.Name))
                .Concat(new[] { ("IND", "Independent"), ("ABN", "Abandoned"), ("UND", "Undiscovered"), ("NONE", "Unclaimed") })
                .GroupBy(f => f.Item1).Select(g => g.First()).OrderBy(f => f.Item2, StringComparer.OrdinalIgnoreCase);
            choice = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 30, "Ownership claimant", options, null, (key, _) =>
            {
                CloseChoice();
                ChangeForm(() => item["Values"] = new JArray(((JArray)item["Values"]).Values<string>().Append(key).Distinct()), true);
            }, CloseChoice);
        }

        private string OwnerLabel(string code) => strategicFactions.TryGetValue(code, out var owner) ? owner.Name : code;
        private JArray Facts() => draft["Facts"] is JArray values ? values : (JArray)(draft["Facts"] = new JArray());

        private void StrategicContext()
        {
            assign.gameObject.SetActive(false);
            paint.gameObject.SetActive(false);
            editModel.gameObject.SetActive(false);
            portrait.Root.gameObject.SetActive(false);
            preview.Hide();
            if (id != null && IsSystem && strategicSystems.TryGetValue(id, out var system))
            {
                var profile = new StrategicPlanetaryProfile(system, 30611231);
                var hex = strategicLayout.Positions[system.Id].Assigned;
                details.text = FormattableString.Invariant($"Display hex ({hex.Q}, {hex.R}) · Original ({system.X:0.###}, {system.Y:0.###}) LY\n3061 owners: {string.Join(" / ", system.Ownership(30611231).Owners.Select(OwnerLabel))}\n{profile.Atmosphere ?? "Atmosphere unknown"}");
            }
            else if (id != null && !IsSystem && strategicFactions.TryGetValue(id, out var faction))
                details.text = $"Source capital: {faction.Capital ?? "Unknown"}\n" +
                    (faction.ExistingId == null ? "No unique unit-browser faction mapping." : "Linked to the existing unit-browser faction.");
            else details.text = "Source records stay external and immutable.";
        }

        private double? Coordinate(string key)
        {
            string text = (string)draft[key];
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new InvalidDataException("Enter astronomical coordinates as decimal numbers.");
            return value;
        }

        private void ApplyStrategic(bool saveChanges)
        {
            if (draft == null || strategicData == null) return;
            if (IsEvent) { ApplyEvent(saveChanges); return; }
            var data = new StrategicOverrides.Document { Systems = strategicData.Systems, Factions = strategicData.Factions, Events = strategicData.Events };
            var facts = Facts().ToObject<StrategicFact[]>(JsonSerializer.Create(StrategicCatalogFile.Format));
            var name = (string)draft["Name"];
            if (string.IsNullOrWhiteSpace(name)) name = null;
            if (IsSystem)
                data.Systems = data.Systems.Where(e => e.Id != id).Append(new StrategicOverrides.SystemEdit { Id = id, Name = name,
                    X = Coordinate("X"), Y = Coordinate("Y"), Facts = facts, Relocate = (bool?)draft["Relocate"] == true }).ToArray();
            else
            {
                string color = ((string)draft["Rgb"])?.TrimStart('#');
                int? rgb = null;
                if (!string.IsNullOrWhiteSpace(color))
                {
                    if (color.Length != 6 || !int.TryParse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed))
                        throw new InvalidDataException("Enter six hexadecimal RGB digits.");
                    rgb = parsed;
                }
                var capital = (string)draft["CapitalSystemId"];
                data.Factions = data.Factions.Where(e => e.Id != id).Append(new StrategicOverrides.FactionEdit { Id = id,
                    Name = name, Rgb = rgb, CapitalSystemId = string.IsNullOrEmpty(capital) ? null : capital, Facts = facts }).ToArray();
            }

            history.Sync(Capture());
            HashSet<string> checkPlacement = null;
            if (IsSystem)
            {
                var next = data.Systems.Single(e => e.Id == id);
                var current = strategicSystems.GetValueOrDefault(id);
                var original = strategicBaseline.Systems.FirstOrDefault(s => s.Id == id);
                if (current == null || (next.X ?? original?.X) != current.X || (next.Y ?? original?.Y) != current.Y)
                    checkPlacement = new(StringComparer.Ordinal) { id };
            }
            var effective = AdoptStrategic(data, saveChanges, checkPlacement);
            string placement = IsSystem && effective.Systems.FirstOrDefault(s => s.Id == id) is StrategicSystem system
                ? $" Assigned hex ({system.Q}, {system.R})." : "";
            if (saveChanges) CaptureAfter();
            status.text = (saveChanges ? "Local override saved." : "Validation passed.") + placement;
        }

        private void RestoreStrategic()
        {
            if (strategicData == null || id == null) return;
            history.Sync(Capture());
            var data = new StrategicOverrides.Document { Systems = IsSystem ? strategicData.Systems.Where(e => e.Id != id).ToArray() : strategicData.Systems,
                Factions = IsSystem || IsEvent ? strategicData.Factions : strategicData.Factions.Where(e => e.Id != id).ToArray(),
                Events = IsEvent ? strategicData.Events.Where(item => item.Id != id).ToArray() : strategicData.Events };
            AdoptStrategic(data, true);
            if (IsSystem && !strategicSystems.ContainsKey(id)) id = null;
            if (IsEvent) SelectStrategic(effectiveEvents.Any(item => item.Id == id) ? id : null);
            CaptureAfter();
            status.text = "Local override removed.";
        }

        private void ImportStrategic(string path)
        {
            if (strategicData == null) throw new InvalidDataException("Load the strategic database before importing overrides.");
            var incoming = StrategicOverrides.Read(path);
            if (incoming.Version != 1 || incoming.Systems == null || incoming.Factions == null)
                throw new InvalidDataException("Unsupported strategic override schema.");
            history.Sync(Capture());
            var replacedSystems = incoming.Systems.Select(e => e?.Id).ToHashSet(StringComparer.Ordinal);
            var replacedFactions = incoming.Factions.Select(e => e?.Id).ToHashSet(StringComparer.Ordinal);
            StrategicSimulation.ValidateHistory(incoming.Events);
            var replacedEvents = incoming.Events.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var merged = new StrategicOverrides.Document
            {
                Systems = strategicData.Systems.Where(e => !replacedSystems.Contains(e.Id)).Concat(incoming.Systems).ToArray(),
                Factions = strategicData.Factions.Where(e => !replacedFactions.Contains(e.Id)).Concat(incoming.Factions).ToArray(),
                Events = strategicData.Events.Where(item => !replacedEvents.Contains(item.Id)).Concat(incoming.Events).ToArray()
            };
            AdoptStrategic(merged, true);
            CaptureAfter();
            status.text = "Strategic overrides imported and validated.";
        }

        private StrategicCatalog AdoptStrategic(StrategicOverrides.Document data, bool persist, ISet<string> checkPlacement = null)
        {
            var effective = StrategicOverrides.Apply(strategicBaseline, data, checkPlacement);
            if (!persist) return effective;
            StrategicOverrides.Write(StrategicOverrides.PathName, data, true);
            strategicData = data;
            strategicEffective = effective;
            IndexStrategic();
            Refresh(false);
            return effective;
        }
    }
}
