using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.DatabaseOverrides;
using static AlphaStrike.Battlefield.DatabaseModelPicker;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class DatabaseEditorView
    {
        private enum Tab { Units, Models, Pilots, Objects, Systems, Factions, Events }
        private sealed class State
        {
            internal readonly Document Data;
            internal readonly Tab Tab;
            internal readonly Kind Kind;
            internal readonly string Id, Source;
            internal readonly bool New, Disabled;
            internal readonly JObject Form;
            internal readonly StrategicOverrides.Document Strategic;
            internal State(Document data, Tab tab, Kind kind, string id, string source, bool isNew, bool disabled, JObject form,
                StrategicOverrides.Document strategic) =>
                (Data, Tab, Kind, Id, Source, New, Disabled, Form, Strategic) = (data, tab, kind, id, source, isNew, disabled, form, strategic);
        }
        private readonly EditorHistory<State> history = new((a, b) => ReferenceEquals(a.Data, b.Data) &&
            a.Tab == b.Tab && a.Kind == b.Kind && a.Id == b.Id && a.Source == b.Source && a.New == b.New &&
            a.Disabled == b.Disabled && ReferenceEquals(a.Strategic, b.Strategic) && JToken.DeepEquals(a.Form, b.Form));
        private readonly LocalUnitDatabase baseline, effective;
        private readonly DatabaseOverrides store;
        private readonly Func<Kind, IEnumerable<(string Id, JObject Properties)>> registered;
        private readonly Action changed, back;
        private readonly RectTransform root, scope;
        private readonly BrowserList browser;
        private readonly CatalogModelPreview preview;
        private readonly PilotPortraitView portrait;
        private readonly DatabaseModelPicker models;
        private readonly HudText title, status, details;
        private readonly TMP_InputField search, file;
        private readonly Button[] categories = new Button[7];
        private readonly Button variants, chassis, assign, paint, editModel, toggle, validate, save, restore, create, duplicate;
        private readonly Action<string> openModelEditor;
        private readonly Action<string, string, string, Action<string>, float?> openPaint;
        private readonly Dictionary<string, string> modelNames = MechPaintCatalog.Load()
            .Where(row => ValidAssetId(row.assetId)).GroupBy(row => row.assetId)
            .ToDictionary(group => group.Key, group => group.First().DisplayName);
        private LocalUnitDatabase.EditorEntry[] results = Array.Empty<LocalUnitDatabase.EditorEntry>();
        private Tab tabMode;
        private Kind kind;
        private string id, sourceId;
        private bool editingNew, candidateDisabled;
        internal bool IsOpen => root.gameObject.activeSelf;

        internal DatabaseEditorView(RectTransform parent, LocalUnitDatabase baseline, LocalUnitDatabase live,
            DatabaseOverrides store, Func<Kind, IEnumerable<(string Id, JObject Properties)>> registered,
            Action changed, Action back, Action<string> openModelEditor,
            Action<string, string, string, Action<string>, float?> openPaint)
        {
            (this.baseline, effective, this.store, this.registered, this.changed, this.back, this.openModelEditor, this.openPaint) =
                (baseline, live, store, registered, changed, back, openModelEditor, openPaint);
            root = HudWidgets.Rect(parent, "Database Editor");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, HudWidgets.Background);
            var keyboard = root.gameObject.AddComponent<DatabaseEditorKeyboard>();
            keyboard.Step = Undo;
            keyboard.Poll = PollStrategic;

            var header = HudWidgets.Rect(root, "Database Editor header");
            Top(header, 5, 38);
            HudWidgets.Surface(header, HudWidgets.Title);
            var heading = HudWidgets.Label(header, "Database Editor title", "Database Editor", 21);
            Top(heading.rectTransform, 0, 38);
            var close = (RectTransform)HudWidgets.Button(header, "Return from Database Editor", "Return", Back).transform;
            HudWidgets.Anchor(close, 1, 1);
            HudWidgets.Place(close, -4, 3, 96, 32);
            var tools = HudWidgets.Rect(header, "History");
            HudWidgets.Anchor(tools, 1, 1);
            HudWidgets.Place(tools, -108, 3, 155, 32);
            Slice(tools, "Undo", 0, .5f, () => Undo(false));
            Slice(tools, "Redo", .5f, 1, () => Undo(true));

            var window = HudWidgets.Rect(root, "Database columns");
            Stretch(window, 49, 51);
            var left = Portion(window, "Entry browser", 0, .29f);
            var center = Portion(window, "Properties", .29f, .68f);
            var right = Portion(window, "Contextual preview", .68f, 1);
            foreach (var column in new[] { left, center, right }) HudWidgets.Surface(column, HudWidgets.Graphite);

            var tabs = HudWidgets.Rect(left, "Database tabs");
            Top(tabs, 4, 36);
            string[] names = { "Units", "Unit Models", "Pilots", "Objects", "Systems", "Factions", "Events" };
            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
                categories[(int)tab] = Slice(tabs, names[(int)tab], (float)tab / names.Length, ((int)tab + 1f) / names.Length,
                    () => Category(tab, tab == Tab.Pilots ? Kind.Pilots : tab == Tab.Objects ? Kind.Objects :
                        tab is Tab.Systems or Tab.Factions or Tab.Events ? Kind.Factions : Kind.Units));

            scope = HudWidgets.Rect(left, "Units scope");
            Top(scope, 45, 27);
            variants = Slice(scope, "Variants", 0, .5f, () => Category(Tab.Units, Kind.Units));
            chassis = Slice(scope, "Chassis", .5f, 1, () => Category(Tab.Units, Kind.Chassis));
            search = HudWidgets.Input(left, "Search entries", "Search by name", _ => Refresh(true));
            browser = new BrowserList(left, "Database entries", index => (results[index].Label,
                results[index].Disabled ? HudWidgets.Secondary : HudWidgets.Ink, results[index].Id == id), i => Select(results[i].Id));
            create = Bottom(left, "New", .02f, .48f, () => New(false));
            duplicate = Bottom(left, "Duplicate", .50f, .98f, () => New(true));

            title = HudWidgets.Label(center, "Selected entry", "", 20);
            title.richText = false;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            Top(title.rectTransform, 4, 32);
            CreateForm(center);
            validate = Bottom(center, "Validate", .01f, .24f, () => Apply(false));
            save = Bottom(center, "Save", .25f, .49f, () => Apply(true));
            toggle = Bottom(center, "Disable", .50f, .74f,
                () => ChangeForm(() => candidateDisabled = !candidateDisabled));
            restore = Bottom(center, "Restore", .75f, .99f, Restore);

            details = HudWidgets.Label(right, "Entry context", "", 15);
            details.richText = false;
            details.alignment = TextAlignmentOptions.TopLeft;
            details.textWrappingMode = TextWrappingModes.Normal;
            Top(details.rectTransform, 7, 101);
            var frame = HudWidgets.Rect(right, "Model preview frame");
            Stretch(frame, 112, 51);
            var image = HudWidgets.Rect(frame, "Database model preview").gameObject.AddComponent<RawImage>();
            Square(image.rectTransform);
            preview = image.gameObject.AddComponent<CatalogModelPreview>();
            preview.Initialize(image, orbit: true);
            portrait = new PilotPortraitView(frame);
            Square(portrait.Root);
            assign = Bottom(right, "Assign model", .01f, .49f, PickModel);
            paint = Bottom(right, "Paint / Recolor", .50f, .99f, PaintUnit);
            editModel = Bottom(right, "Model Editor", .01f, .99f, EditModel);

            var footer = HudWidgets.Rect(root, "Database file controls");
            footer.anchorMin = Vector2.zero;
            footer.anchorMax = Vector2.right;
            footer.offsetMin = new Vector2(5, 5);
            footer.offsetMax = new Vector2(-5, 48);
            HudWidgets.Surface(footer, HudWidgets.Title);
            status = HudWidgets.Label(Portion(footer, "Validation messages", 0, .49f), "Database status", "", 14);
            status.richText = false;
            HudWidgets.Fill(status.rectTransform, 4);
            status.textWrappingMode = TextWrappingModes.Normal;
            file = HudWidgets.Input(Portion(footer, "Import and export path", .49f, .78f),
                "Override JSON path", "Override JSON file path");
            file.characterLimit = 450;
            HudWidgets.Fill((RectTransform)file.transform, 2);
            Bottom(footer, "Import", .78f, .89f, Import, 4);
            Bottom(footer, "Export", .89f, 1, Export, 4);
            models = new DatabaseModelPicker(root);
            root.gameObject.SetActive(false);
        }

        private static void Square(RectTransform rect)
        {
            HudWidgets.Fill(rect);
            var aspect = rect.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectRatio = 1;
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        }

        internal void Open()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Category(tabMode, kind);
            history.Reset(Capture());
        }

        internal void Close()
        {
            models.Close();
            CloseChoice();
            preview.Hide();
            root.gameObject.SetActive(false);
        }

        internal void Back()
        {
            if (EditorHistoryInput.Typing) return;
            if (models.IsOpen) models.Close();
            else if (choice != null) CloseChoice();
            else back();
        }

        private void Category(Tab tab, Kind category)
        {
            (tabMode, kind) = (tab, category);
            if (IsStrategic) BeginStrategicLoad();
            SetTabLayout();
            search.SetTextWithoutNotify("");
            Select(null);
            Refresh(true);
        }

        private void SetTabLayout()
        {
            bool unitTab = tabMode == Tab.Units;
            scope.gameObject.SetActive(unitTab);
            Top((RectTransform)search.transform, unitTab ? 76 : 45, 34);
            Stretch(browser.Root, unitTab ? 115 : 84, tabMode == Tab.Models ? 8 : 45);
            for (int i = 0; i < categories.Length; i++)
                categories[i].targetGraphic.color = i == (int)tabMode ? HudWidgets.Title : HudWidgets.Background;
            variants.targetGraphic.color = kind == Kind.Units ? HudWidgets.Title : HudWidgets.Background;
            chassis.targetGraphic.color = kind == Kind.Chassis ? HudWidgets.Title : HudWidgets.Background;
        }

        private IEnumerable<LocalUnitDatabase.EditorEntry> All()
        {
            if (IsStrategic)
            {
                foreach (var entry in StrategicEntries()) yield return entry;
                yield break;
            }
            if (tabMode == Tab.Models)
            {
                foreach (var row in modelNames) yield return new(row.Key, row.Value);
                yield break;
            }
            foreach (var row in effective.EditorEntries(kind)) yield return row;
            foreach (var row in registered(kind))
            {
                var patch = store.Data.Entries.FirstOrDefault(entry => entry.Kind == kind && entry.Id == row.Id);
                yield return new(row.Id, Name(patch?.Properties) ?? Name(row.Properties) ?? "Unnamed entry", patch?.Disabled == true);
            }
            foreach (var entry in store.Data.Entries.Where(entry => entry.Kind == kind &&
                entry.Id.StartsWith("custom:", StringComparison.Ordinal)))
                if (!effective.EditorHasId(kind, entry.Id))
                    yield return new(entry.Id, Name(entry.Properties) ?? "Unnamed entry", entry.Disabled);
        }

        private static string Name(JObject value) => (string)(value?["name"] ?? value?["Name"]);

        private void Refresh(bool resetScroll)
        {
            string value = search.text.Trim();
            results = All().Where(row => (row.Label ?? "").Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(row => row.Label, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
            browser.SetCount(results.Length, resetScroll);
        }

        private JObject Original(Kind category, string key) => key == null ? null : baseline.EditorProperties(category, key) ??
            registered(category).FirstOrDefault(row => row.Id == key).Properties;

        private void Select(string key)
        {
            if (IsStrategic) { SelectStrategic(key); return; }
            id = key;
            section = Section.General;
            editingNew = false;
            var record = tabMode == Tab.Models ? null : store.Data.Entries.FirstOrDefault(entry => entry.Kind == kind && entry.Id == key);
            candidateDisabled = record?.Disabled == true;
            sourceId = record?.SourceId;
            draft = tabMode == Tab.Models ? null : effective.EditorProperties(kind, key);
            if (draft == null && key != null && tabMode != Tab.Models)
            {
                draft = Original(kind, key) ?? new JObject();
                if (record != null) draft.Merge(record.Properties, new JsonMergeSettings
                    { MergeArrayHandling = MergeArrayHandling.Replace });
            }
            status.text = "";
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            if (IsStrategic) { RefreshStrategicSelection(); return; }
            title.text = id == null ? "Select an entry" : tabMode == Tab.Models ? modelNames.GetValueOrDefault(id) :
                kind == Kind.Units ? string.Join(" ", new[] {(string)draft?["metadata"]?["chassis"], (string)draft?["metadata"]?["model"]}
                    .Where(value => !string.IsNullOrWhiteSpace(value))) : Name(draft) ?? "New entry";
            if (string.IsNullOrWhiteSpace(title.text)) title.text = "New entry";
            toggle.GetComponentInChildren<HudText>().text = candidateDisabled ? "Enable" : "Disable";
            bool managing = tabMode != Tab.Models;
            foreach (var button in new[] { create, duplicate, validate, save, toggle, restore }) button.gameObject.SetActive(managing);
            foreach (var button in new[] { duplicate, validate, save, toggle }) button.interactable = id != null;
            restore.interactable = id != null && Original(kind, id) != null;
            BuildForm();
            RenderContext();
            browser.Refresh();
        }

        private void New(bool copy)
        {
            if (IsStrategic) { NewStrategic(copy); return; }
            if (copy && draft == null) return;
            history.Sync(Capture());
            var data = copy ? (JObject)draft.DeepClone() : Seed(kind);
            sourceId = copy && kind == Kind.Units ? sourceId ?? (baseline.EditorHasId(kind, id) ? id : null) : null;
            if (kind == Kind.Pilots) data["Id"] = Guid.NewGuid();
            id = "custom:" + Guid.NewGuid().ToString("N");
            editingNew = true;
            candidateDisabled = false;
            draft = data;
            section = Section.General;
            RefreshSelection();
            history.Record(Capture());
            status.text = "Fill in the properties, validate, then save.";
        }

        private static JObject Seed(Kind category) => category switch
        {
            Kind.Units => JObject.Parse("{\"chassisId\":\"\",\"unitClass\":\"BattleMech\",\"introductionYear\":3061," +
                "\"metadata\":{\"chassis\":\"Custom\",\"model\":\"Prototype\"},\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}]," +
                "\"card\":{\"PV\":10,\"SZ\":1,\"TMM\":1,\"OV\":0,\"Arm\":1,\"Str\":1,\"dmg\":{\"dmgS\":\"1\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}}"),
            Kind.Chassis => new JObject { ["name"] = "Custom chassis", ["unitClass"] = "BattleMech" },
            _ => SupplementalDatabase.Seed(category)
        };

        private void ChangeForm(Action apply, bool rebuild = false)
        {
            history.Sync(Capture());
            apply();
            history.Record(Capture());
            toggle.GetComponentInChildren<HudText>().text = candidateDisabled ? "Enable" : "Disable";
            availabilityEnabled?.SetIsOnWithoutNotify(!candidateDisabled);
            if (rebuild) BuildForm(keepScroll: true);
            if (kind == Kind.Pilots) RenderContext();
            status.text = "Unsaved changes";
        }

        private void Apply(bool persist) => Run(() =>
        {
            if (IsStrategic) { ApplyStrategic(persist); return; }
            if (draft == null) return;
            var patch = LocalUnitDatabase.Difference(Original(kind, id), draft);
            var data = store.Copy();
            data.Entries = data.Entries.Where(entry => entry.Kind != kind || entry.Id != id).Append(
                new Record { Id = id, Kind = kind, SourceId = sourceId, Disabled = candidateDisabled, Properties = patch }).ToArray();
            Commit(data, persist);
            if (persist) CaptureAfter();
            status.text = persist ? "Saved. New battles use the updated database." : "Validation passed.";
        });

        private void Restore() => Run(() =>
        {
            if (IsStrategic) { RestoreStrategic(); return; }
            if (id == null || Original(kind, id) == null) return;
            var data = store.Copy();
            data.Entries = data.Entries.Where(entry => entry.Kind != kind || entry.Id != id).ToArray();
            if (kind == Kind.Units) { data.VariantModels.Remove(id); data.VariantPaint.Remove(id); }
            if (kind == Kind.Chassis) data.ChassisModels.Remove(id);
            Commit(data, true);
            CaptureAfter();
            status.text = "Original entry restored.";
        });

        private void Commit(Document data, bool persist, bool record = true)
        {
            DatabaseOverrides.Validate(data);
            SupplementalDatabase.Validate(data, registered, baseline);
            var update = baseline.WithOverrides(data);
            if (!persist) return;
            if (record) history.Sync(Capture());
            store.Save(data);
            effective.AdoptOverrides(update);
            MechGameplayVisuals.InvalidateSavedVisuals();
            changed();
            Refresh(false);
        }

        private void CaptureAfter()
        {
            Select(id);
            history.Record(Capture());
        }

        private State Capture() => new(store.Data, tabMode, kind, id, sourceId, editingNew, candidateDisabled,
            draft == null ? null : (JObject)draft.DeepClone(), strategicData);

        private void Undo(bool forward) => Run(() =>
        {
            if (!IsOpen || models.IsOpen || choice != null || EditorHistoryInput.Typing) return;
            history.Sync(Capture());
            if (!history.Step(forward, state =>
            {
                if (!ReferenceEquals(state.Data, store.Data)) Commit(state.Data, true, false);
                if (state.Strategic != null && !ReferenceEquals(state.Strategic, strategicData))
                    AdoptStrategic(state.Strategic, true);
                bool changeScope = tabMode != state.Tab || kind != state.Kind;
                (tabMode, kind, id, sourceId, editingNew, candidateDisabled) =
                    (state.Tab, state.Kind, state.Id, state.Source, state.New, state.Disabled);
                if (changeScope) { section = Section.General; search.SetTextWithoutNotify(""); }
                draft = state.Form == null ? null : (JObject)state.Form.DeepClone();
                SetTabLayout();
                Refresh(false);
                RefreshSelection();
                return true;
            })) return;
            status.text = forward ? "Redone" : "Undone";
        });

        private void Import() => Run(() =>
        {
            if (string.IsNullOrWhiteSpace(file.text)) throw new InvalidDataException("Enter an override JSON path.");
            if (IsStrategic) { ImportStrategic(file.text.Trim()); return; }
            var imported = DatabaseOverrides.Read(file.text.Trim());
            var data = store.Copy();
            var incoming = imported.Entries.Select(entry => (entry.Kind, entry.Id)).ToHashSet();
            data.Entries = data.Entries.Where(entry => !incoming.Contains((entry.Kind, entry.Id))).Concat(imported.Entries).ToArray();
            foreach (var pair in imported.ChassisModels) data.ChassisModels[pair.Key] = pair.Value;
            foreach (var pair in imported.VariantModels) data.VariantModels[pair.Key] = pair.Value;
            foreach (var pair in imported.VariantPaint) data.VariantPaint[pair.Key] = pair.Value;
            foreach (var pair in imported.ModelYaw) data.ModelYaw[pair.Key] = pair.Value;
            Commit(data, true);
            CaptureAfter();
            status.text = "Imported and validated.";
        });

        private void Export() => Run(() =>
        {
            if (string.IsNullOrWhiteSpace(file.text)) throw new InvalidDataException("Enter a new override JSON path.");
            if (IsStrategic)
            {
                StrategicOverrides.Write(file.text.Trim(), strategicData ?? new StrategicOverrides.Document(), false);
                status.text = "Strategic overrides exported.";
                return;
            }
            DatabaseOverrides.Write(file.text.Trim(), store.Data, false);
            status.text = "Overrides exported.";
        });

        private bool IsAssignable => tabMode == Tab.Units && id != null && !editingNew;
        private string Assigned() => kind == Kind.Units ? DatabaseOverrides.AssignedModel(id, effective.EditorChassis(id)) :
            store.Data.ChassisModels.GetValueOrDefault(id);

        private string ResolvedModel()
        {
            if (tabMode == Tab.Models) return id;
            if (!IsAssignable) return null;
            var card = effective.EditorProperties(kind, id);
            if (kind == Kind.Chassis)
            {
                if (Assigned() is string assigned && modelNames.ContainsKey(assigned)) return assigned;
                string variant = effective.EditorRepresentative(id);
                if (variant == null) return null;
                var profile = effective.EditorProperties(Kind.Units, variant);
                return MechGameplayVisuals.AssetIdFor(variant, (string)card?["name"], (int?)profile?["card"]?["SZ"] ?? 2,
                    assigned: null, automatic: (string)card?["unitClass"] == "BattleMech");
            }
            string label = string.Join(" ", new[] { (string)card?["metadata"]?["chassis"], (string)card?["metadata"]?["model"] }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            return MechGameplayVisuals.AssetIdFor(id, label, (int?)card?["card"]?["SZ"] ?? 2,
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
                history.Record(Capture());
                RenderContext();
                status.text = asset == null ? "Automatic model mapping restored." : "Model assignment saved.";
            }));
        }

        private void EditModel()
        {
            if (tabMode != Tab.Models || id == null) return;
            history.Sync(Capture());
            openModelEditor(id);
        }

        private void PaintUnit()
        {
            string model = ResolvedModel(), variant = id;
            if (tabMode != Tab.Units || kind != Kind.Units || model == null) return;
            history.Sync(Capture());
            var previous = PaintFor(variant, model);
            var card = SelectedVariant();
            float? height = card?.UnitClass == "BattleMech" ? MechGameplayVisuals.HeightMm(variant, card.Value.Size ?? 2) :
                card.HasValue ? 0 : null;
            openPaint(model, previous, "Unit-" + Guid.NewGuid().ToString("N"), scheme => Run(() =>
            {
                var data = store.Copy();
                data.VariantPaint[variant] = new PaintBinding { Model = model, Scheme = scheme };
                Commit(data, true);
                history.Record(Capture());
            }), height);
        }

        internal void PainterReturned()
        {
            history.Record(Capture());
            if (tabMode == Tab.Models) BuildForm();
            RenderContext();
        }

        private CatalogUnit? SelectedVariant() =>
            tabMode == Tab.Units && kind == Kind.Units && effective.TryDescribe(id, out var card) ? card : null;

        internal void RenderContext()
        {
            if (IsStrategic) { StrategicContext(); return; }
            string model = ResolvedModel();
            assign.gameObject.SetActive(tabMode == Tab.Units);
            assign.interactable = IsAssignable;
            paint.gameObject.SetActive(tabMode == Tab.Units && kind == Kind.Units);
            paint.interactable = model != null;
            editModel.gameObject.SetActive(tabMode == Tab.Models);
            editModel.interactable = model != null;
            portrait.Root.gameObject.SetActive(kind == Kind.Pilots && draft != null);
            if (portrait.Root.gameObject.activeSelf) portrait.Bind(PilotParts(), Name(draft), PresetBirthplace);
            if (model == null) preview.Hide();
            else if (SelectedVariant() is { } card)
                preview.Show(card.UnitClass, null, card.Id, card.Chassis, card.Size ?? 2, model, PaintFor(card.Id, model));
            else preview.Show("BattleMech", null, assigned: model,
                paint: tabMode == Tab.Units && kind == Kind.Units ? PaintFor(id, model) : null);
            string description = model == null ? "No installed model selected." :
                $"{modelNames.GetValueOrDefault(model) ?? "Registered model"}\nDrag to orbit. Scroll to zoom.";
            details.text = tabMode switch
            {
                Tab.Models => description,
                Tab.Units when kind == Kind.Units && id != null && !editingNew =>
                    (effective.GetEligibility(id, applyCutoff: false).Block ?? "Compatible with the simulator") + "\n" + description,
                Tab.Units when kind == Kind.Chassis => "Variants inherit the chassis model.\n" + description,
                Tab.Pilots => "Pilot preset for Army Builder",
                Tab.Objects => "Objects keep the geometry and rules of their installed asset.",
                _ => description
            };
        }

        private void Run(Action work)
        {
            try { work(); }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is InvalidOperationException or FormatException or OverflowException)
            {
                string message = error.Message;
                if (!string.IsNullOrEmpty(id)) message = message.Replace(id, "the selected entry", StringComparison.Ordinal);
                if (!string.IsNullOrEmpty(sourceId)) message = message.Replace(sourceId, "the source variant", StringComparison.Ordinal);
                status.text = message;
            }
        }
    }

    internal sealed class DatabaseEditorKeyboard : MonoBehaviour
    {
        internal Action<bool> Step;
        internal Action Poll;
        private void Update()
        {
            Poll?.Invoke();
            if (EditorHistoryInput.TryRead(out bool redo)) Step?.Invoke(redo);
        }
    }
}
