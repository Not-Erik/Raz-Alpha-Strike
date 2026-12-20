using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.DatabaseOverrides;
using static AlphaStrike.Battlefield.DatabaseModelPicker;

namespace AlphaStrike.Battlefield
{
    internal sealed class DatabaseEditorView
    {
        private readonly LocalUnitDatabase baseline, live;
        private readonly DatabaseOverrides store;
        private readonly Func<Kind, IEnumerable<(string Id, JObject Properties)>> registered;
        private readonly Action changed, back;
        private readonly RectTransform root, window;
        private readonly BrowserList browser;
        private readonly CatalogModelPreview preview;
        private readonly DatabaseModelPicker models;
        private readonly HudText title, status, details;
        private readonly TMP_InputField search, properties, file;
        private readonly Button[] categories;
        private readonly Button assign, editModel, toggle;
        private readonly Action<string> openModelEditor;
        private readonly Dictionary<string, string> modelNames = MechPaintCatalog.Load()
            .Where(row => row.assetId != null).GroupBy(row => row.assetId)
            .ToDictionary(group => group.Key, group => group.First().DisplayName);
        private LocalUnitDatabase effective;
        private LocalUnitDatabase.EditorEntry[] results;
        private Kind kind;
        private string id, sourceId;
        private bool editingNew;
        private bool? candidateDisabled;
        internal bool IsOpen => root.gameObject.activeSelf;

        internal DatabaseEditorView(RectTransform parent, LocalUnitDatabase baseline, LocalUnitDatabase live,
            DatabaseOverrides store, Func<Kind, IEnumerable<(string Id, JObject Properties)>> registered,
            Action changed, Action back, Action<string> openModelEditor)
        {
            (this.baseline, this.live, this.store, this.registered, this.changed, this.back, this.openModelEditor) =
                (baseline, live, store, registered, changed, back, openModelEditor);
            effective = live;
            root = HudWidgets.Rect(parent, "Database Editor");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, HudWidgets.Background);
            var header = HudWidgets.Rect(root, "Database Editor header");
            Top(header, 5, 36);
            HudWidgets.Surface(header, HudWidgets.Title);
            var heading = HudWidgets.Label(header, "Database Editor title", "Database Editor", 21);
            Top(heading.rectTransform, 0, 36);
            var close = (RectTransform)HudWidgets.Button(header, "Return from Database Editor", "Return", back).transform;
            HudWidgets.Anchor(close, 1, 1);
            HudWidgets.Place(close, -4, 2, 96, 32);
            window = HudWidgets.Rect(root, "Database columns");
            Stretch(window, 47, 55);
            var left = Portion(window, "Entry browser", 0, .28f);
            var center = Portion(window, "Properties", .28f, .68f);
            var right = Portion(window, "Contextual preview", .68f, 1);
            HudWidgets.Surface(left, HudWidgets.Graphite);
            HudWidgets.Surface(center, HudWidgets.Graphite);
            HudWidgets.Surface(right, HudWidgets.Graphite);

            var filter = HudWidgets.Rect(left, "Database categories");
            Top(filter, 3, 124);
            var kinds = (Kind[])Enum.GetValues(typeof(Kind));
            categories = new Button[kinds.Length];
            foreach (var category in kinds)
            {
                int index = (int)category;
                var button = categories[index] = HudWidgets.Button(filter, category.ToString(), Label(category), () => Category(category));
                var rect = (RectTransform)button.transform;
                float x = index % 2 * .5f;
                rect.anchorMin = new Vector2(x, 1);
                rect.anchorMax = new Vector2(x + .5f, 1);
                rect.offsetMin = new Vector2(2, -30 * (index / 2 + 1));
                rect.offsetMax = new Vector2(-2, -30 * (index / 2) - 2);
            }

            search = HudWidgets.Input(left, "Search entries", "Search name or stable ID", _ => Refresh(true));
            Top((RectTransform)search.transform, 128, 36);
            browser = new BrowserList(left, "Database entries", index => (results[index].Label,
                results[index].Disabled ? HudWidgets.Secondary : HudWidgets.Ink, results[index].Id == id),
                index => Select(results[index].Id));
            Stretch(browser.Root, 169, 45);
            Bottom(left, "New", .02f, .48f, () => New(false));
            Bottom(left, "Duplicate", .50f, .98f, () => New(true));

            title = HudWidgets.Label(center, "Selected entry", "", 18);
            title.overflowMode = TextOverflowModes.Ellipsis;
            Top(title.rectTransform, 4, 32);
            properties = HudWidgets.Input(center, "Entry properties", "Select an entry");
            Stretch((RectTransform)properties.transform, 41, 52);
            properties.textComponent.alignment = TextAlignmentOptions.TopLeft;
            properties.lineType = TMP_InputField.LineType.MultiLineNewline;
            properties.characterLimit = 24000;
            var vertical = ScrollbarFor(properties);
            properties.verticalScrollbar = vertical;
            Bottom(center, "Validate", .01f, .24f, () => Apply(false));
            Bottom(center, "Save", .25f, .49f, () => Apply(true));
            toggle = Bottom(center, "Disable", .50f, .74f, ToggleDisabled);
            Bottom(center, "Restore", .75f, .99f, Restore);

            details = HudWidgets.Label(right, "Entry context", "", 16);
            details.alignment = TextAlignmentOptions.TopLeft;
            details.textWrappingMode = TextWrappingModes.Normal;
            Top(details.rectTransform, 7, 127);
            var frame = HudWidgets.Rect(right, "Model preview frame");
            Stretch(frame, 140, 57);
            var image = HudWidgets.Rect(frame, "Database model preview").gameObject.AddComponent<RawImage>();
            HudWidgets.Fill(image.rectTransform);
            var aspect = image.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectRatio = 1;
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            preview = image.gameObject.AddComponent<CatalogModelPreview>();
            preview.Initialize(image, orbit: true);
            assign = Bottom(right, "Assign model", .01f, .33f, PickModel);
            editModel = Bottom(right, "Model Editor", .34f, .67f, EditModel);
            Bottom(right, "Browse models", .68f, .99f, () => models.Open(null, asset => { if (asset != null) openModelEditor(asset); }));

            var footer = HudWidgets.Rect(root, "Database file controls");
            Stretch(footer, 0, 5);
            footer.anchorMax = new Vector2(1, 0);
            footer.offsetMax = new Vector2(-5, 49);
            HudWidgets.Surface(footer, HudWidgets.Title);
            var message = Portion(footer, "Validation messages", 0, .49f);
            status = HudWidgets.Label(message, "Database status", "", 15);
            HudWidgets.Fill(status.rectTransform, 4);
            status.textWrappingMode = TextWrappingModes.Normal;
            var paths = Portion(footer, "Import and export path", .49f, .78f);
            file = HudWidgets.Input(paths, "Override JSON path", "Override JSON file path");
            file.characterLimit = 450;
            HudWidgets.Fill((RectTransform)file.transform, 2);
            Bottom(footer, "Import", .78f, .89f, Import, 5);
            Bottom(footer, "Export", .89f, 1, Export, 5);
            models = new DatabaseModelPicker(root);
            root.gameObject.SetActive(false);
        }

        private static Scrollbar ScrollbarFor(TMP_InputField input)
        {
            var viewport = input.textViewport;
            viewport.offsetMax = new Vector2(-20, -8);
            var rect = HudWidgets.Rect(input.transform, "Properties scrollbar");
            rect.anchorMin = new Vector2(1, 0);
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-15, 3);
            rect.offsetMax = new Vector2(-3, -3);
            HudWidgets.Surface(rect, HudWidgets.Graphite);
            var slide = HudWidgets.Rect(rect, "Sliding area");
            HudWidgets.Fill(slide, 2);
            var handle = HudWidgets.Rect(slide, "Handle");
            HudWidgets.Fill(handle);
            var bar = rect.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle;
            bar.targetGraphic = HudWidgets.Surface(handle, HudWidgets.Secondary);
            bar.direction = Scrollbar.Direction.BottomToTop;
            return bar;
        }

        internal void Open()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Category(kind);
        }

        internal void Close()
        {
            models.Close();
            preview.Hide();
            root.gameObject.SetActive(false);
        }

        internal void Back()
        {
            if (models.IsOpen) models.Close();
            else back();
        }

        private static string Label(Kind category) => category switch
        {
            Kind.BattlefieldSupport => "Battlefield support",
            Kind.ObjectiveAssets => "Objective assets",
            _ => category.ToString()
        };

        private void Category(Kind category)
        {
            kind = category;
            foreach (var button in categories)
                button.targetGraphic.color = button == categories[(int)kind] ? HudWidgets.Title : HudWidgets.Background;
            search.SetTextWithoutNotify("");
            Select(null);
            Refresh(true);
        }

        private IEnumerable<LocalUnitDatabase.EditorEntry> All()
        {
            foreach (var row in effective.EditorEntries(kind)) yield return row;
            foreach (var row in registered(kind))
            {
                var patch = store.Data.Entries.FirstOrDefault(entry => entry.Kind == kind && entry.Id == row.Id);
                yield return new(row.Id, Name(patch?.Properties) ?? Name(row.Properties) ?? row.Id, patch?.Disabled == true);
            }
            foreach (var entry in store.Data.Entries.Where(entry => entry.Kind == kind && entry.Id.StartsWith("custom:", StringComparison.Ordinal)))
                if (!effective.EditorHasId(kind, entry.Id))
                    yield return new(entry.Id, Name(entry.Properties) ?? entry.Id, entry.Disabled);
        }

        private static string Name(JObject value) => (string)(value?["name"] ?? value?["Name"]);

        private void Refresh(bool resetScroll)
        {
            string value = search.text.Trim();
            results = All().Where(row => row.Id.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                (row.Label ?? "").Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(row => row.Label, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
            browser.SetCount(results.Length, resetScroll);
        }

        private JObject Original(Kind category, string key) => key == null ? null : baseline.EditorProperties(category, key) ??
            registered(category).FirstOrDefault(row => row.Id == key).Properties;

        private void Select(string key)
        {
            id = key;
            editingNew = false;
            var record = store.Data.Entries.FirstOrDefault(entry => entry.Kind == kind && entry.Id == key);
            candidateDisabled = record?.Disabled;
            sourceId = record?.SourceId;
            var value = effective.EditorProperties(kind, key);
            if (value == null && key != null)
            {
                value = Original(kind, key) ?? new JObject();
                if (record != null) value.Merge(record.Properties, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
            }
            properties.SetTextWithoutNotify(value?.ToString(Formatting.Indented) ?? "");
            properties.interactable = key != null;
            title.text = key ?? "Select an entry";
            toggle.GetComponentInChildren<HudText>().text = candidateDisabled == true ? "Enable" : "Disable";
            RenderContext();
            status.text = "";
            if (results != null) browser.Refresh();
        }

        private void New(bool duplicate)
        {
            if (duplicate && id == null) { status.text = "Select an entry to duplicate."; return; }
            JObject data;
            if (duplicate)
            {
                try { data = JObject.Parse(properties.text); }
                catch (JsonException error) { status.text = error.Message; return; }
            }
            else data = Seed(kind);
            sourceId = duplicate && kind == Kind.Units ? sourceId ?? (baseline.EditorHasId(kind, id) ? id : null) : null;
            if (kind == Kind.Pilots) data["Id"] = Guid.NewGuid();
            id = "custom:" + Guid.NewGuid().ToString("N");
            editingNew = true;
            candidateDisabled = false;
            title.text = id;
            properties.interactable = true;
            properties.SetTextWithoutNotify(data.ToString(Formatting.Indented));
            status.text = "New entry. Edit the properties, validate, then save.";
            RenderContext();
            browser.Refresh();
        }

        private static JObject Seed(Kind category) => category switch
        {
            Kind.Units => JObject.Parse("{\"chassisId\":\"\",\"unitClass\":\"BattleMech\",\"introductionYear\":3061," +
                "\"metadata\":{\"chassis\":\"Custom\",\"model\":\"Prototype\"},\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}]," +
                "\"card\":{\"PV\":10,\"SZ\":1,\"TMM\":1,\"OV\":0,\"Arm\":1,\"Str\":1,\"dmg\":{\"dmgS\":\"1\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}}"),
            Kind.Chassis => new JObject { ["name"] = "Custom chassis", ["unitClass"] = "BattleMech" },
            _ => SupplementalDatabase.Seed(category)
        };

        private void Apply(bool save) => Run(() =>
        {
            if (id == null) throw new InvalidDataException("Select an entry.");
            var json = JObject.Parse(properties.text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            var patch = LocalUnitDatabase.Difference(Original(kind, id), json);
            var data = store.Copy();
            data.Entries = data.Entries.Where(entry => entry.Kind != kind || entry.Id != id).Append(
                new Record { Id = id, Kind = kind, SourceId = sourceId, Disabled = candidateDisabled == true, Properties = patch }).ToArray();
            Commit(data, save);
            if (save) Select(id);
            status.text = save ? "Saved. New battles use the updated database." : "Validation passed.";
        });

        private void ToggleDisabled()
        {
            if (id == null) return;
            candidateDisabled = candidateDisabled != true;
            toggle.GetComponentInChildren<HudText>().text = candidateDisabled == true ? "Enable" : "Disable";
            status.text = candidateDisabled == true ? "Save to disable this entry." : "Save to enable this entry.";
        }

        private void Restore() => Run(() =>
        {
            if (id == null) return;
            if (Original(kind, id) == null)
                throw new InvalidDataException("Custom entries have no baseline. Use Disable to retire them.");
            var data = store.Copy();
            data.Entries = data.Entries.Where(entry => entry.Kind != kind || entry.Id != id).ToArray();
            if (kind == Kind.Units) data.VariantModels.Remove(id);
            if (kind == Kind.Chassis) data.ChassisModels.Remove(id);
            Commit(data, true);
            Select(id);
            status.text = "Original entry restored.";
        });

        private void Commit(Document data, bool save)
        {
            DatabaseOverrides.Validate(data);
            SupplementalDatabase.Validate(data, registered, baseline);
            var update = baseline.WithOverrides(data);
            if (!save) return;
            store.Save(data);
            live.AdoptOverrides(update);
            effective = live;
            changed();
            Refresh(false);
        }

        private void Import() => Run(() =>
        {
            if (string.IsNullOrWhiteSpace(file.text)) throw new InvalidDataException("Enter an override JSON path.");
            var imported = DatabaseOverrides.Read(file.text.Trim());
            var data = store.Copy();
            var incoming = imported.Entries.Select(entry => (entry.Kind, entry.Id)).ToHashSet();
            data.Entries = data.Entries.Where(entry => !incoming.Contains((entry.Kind, entry.Id))).Concat(imported.Entries).ToArray();
            foreach (var pair in imported.ChassisModels) data.ChassisModels[pair.Key] = pair.Value;
            foreach (var pair in imported.VariantModels) data.VariantModels[pair.Key] = pair.Value;
            foreach (var pair in imported.ModelYaw) data.ModelYaw[pair.Key] = pair.Value;
            Commit(data, true);
            Select(id);
            status.text = "Imported and validated.";
        });

        private void Export() => Run(() =>
        {
            if (string.IsNullOrWhiteSpace(file.text)) throw new InvalidDataException("Enter a new override JSON path.");
            DatabaseOverrides.Write(file.text.Trim(), store.Data, false);
            status.text = "Overrides exported.";
        });

        private bool IsAssignable => id != null && !editingNew && kind is (Kind.Units or Kind.Chassis);
        private string Assigned() => kind == Kind.Units ? DatabaseOverrides.AssignedModel(id, effective.EditorChassis(id)) :
            store.Data.ChassisModels.GetValueOrDefault(id);

        private string ResolvedModel()
        {
            if (!IsAssignable) return null;
            if (kind == Kind.Chassis) return MechGameplayVisuals.AssetIdFor(null,
                (string)effective.EditorProperties(kind, id)?["name"], 2, Assigned(), automatic: false);
            var card = effective.EditorProperties(kind, id);
            return MechGameplayVisuals.AssetIdFor(id, (string)card?["metadata"]?["chassis"], (int?)card?["card"]?["SZ"] ?? 2,
                Assigned(), (string)card?["unitClass"] == "BattleMech");
        }

        private void PickModel()
        {
            if (!IsAssignable) return;
            models.Open(Assigned(), asset => Run(() =>
            {
                var data = store.Copy();
                var map = kind == Kind.Units ? data.VariantModels : data.ChassisModels;
                if (asset == null) map.Remove(id);
                else map[id] = asset;
                Commit(data, true);
                RenderContext();
                status.text = asset == null ? "Automatic model mapping restored." : "Model assignment saved.";
            }));
        }

        private void EditModel()
        {
            string model = ResolvedModel();
            if (model != null) openModelEditor(model);
        }

        internal void RenderContext()
        {
            string model = ResolvedModel();
            assign.interactable = IsAssignable;
            editModel.interactable = model != null;
            if (model == null) preview.Hide();
            else preview.Show("BattleMech", null, assigned: model);
            string description = model == null ? "" : $"\nModel: {modelNames.GetValueOrDefault(model) ?? model}";
            details.text = kind switch
            {
                Kind.Units when id != null && !editingNew =>
                    (effective.GetEligibility(id, applyCutoff: false).Block ?? "Implementation compatible. Historical and era restrictions are evaluated separately.") +
                    description + "\nDrag to orbit. Scroll to zoom.",
                Kind.Chassis => "A chassis assignment is inherited by all its variants unless overridden." + description,
                Kind.Factions => "Names and disabled status are local. Source era listings and active periods are preserved.",
                _ => SupplementalDatabase.Description(kind)
            };
        }

        private void Run(Action work)
        {
            try { work(); }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is InvalidOperationException or FormatException or OverflowException)
            { status.text = error.Message; }
        }
    }
}
