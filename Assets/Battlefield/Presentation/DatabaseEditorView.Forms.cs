using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.DatabaseModelPicker;
using static AlphaStrike.Battlefield.DatabaseOverrides;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class DatabaseEditorView
    {
        private enum Section { General, Combat, Abilities, Availability }
        private readonly Button[] sectionButtons = new Button[4];
        private RectTransform formContent, formTabs, choice;
        private ScrollRect formScroll;
        private Toggle availabilityEnabled;
        private Section section;
        private JObject draft;
        private float rowY;

        private void CreateForm(RectTransform center)
        {
            formTabs = HudWidgets.Rect(center, "Property sections");
            Top(formTabs, 41, 32);
            foreach (Section page in Enum.GetValues(typeof(Section)))
                sectionButtons[(int)page] = Slice(formTabs, page.ToString(), (int)page / 4f, ((int)page + 1) / 4f,
                    () => { section = page; BuildForm(); });
            formScroll = BrowserList.CreateScroll(center, "Property form", out formContent);
            Stretch((RectTransform)formScroll.transform, 80, 50);
            HudWidgets.Surface((RectTransform)formScroll.transform, new Color32(0x29, 0x2B, 0x2F, 255)).raycastTarget = false;
        }

        private void BuildForm(bool keepScroll = false)
        {
            float position = keepScroll ? formContent.anchoredPosition.y : 0;
            CloseChoice();
            availabilityEnabled = null;
            foreach (Transform item in formContent)
            {
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }
            rowY = 4;
            foreach (Section page in Enum.GetValues(typeof(Section)))
            {
                var tab = sectionButtons[(int)page];
                tab.gameObject.SetActive(tabMode == Tab.Units && kind == Kind.Units ||
                    page == Section.General || tabMode == Tab.Pilots && page == Section.Abilities ||
                    IsStrategic && !IsEvent && page is Section.Abilities or Section.Availability);
                tab.targetGraphic.color = page == section ? HudWidgets.Title : HudWidgets.Background;
            }

            if (IsStrategic) StrategicForm();
            else if (tabMode == Tab.Models)
            {
                Read("Installed models", modelNames.Count.ToString(CultureInfo.InvariantCulture));
                if (id != null)
                {
                    Read("Model", modelNames.GetValueOrDefault(id));
                    var yaw = SavedYaw(id);
                    Read("Alignment", yaw is int angle ? $"{angle}° custom" : "Automatic");
                    Read("Tools", "Dev Regions, temporary recolor, templates and hex alignment", 60);
                }
            }
            else if (draft == null)
            {
                Read("Select an entry", "Choose a row to inspect its properties.", 60);
            }
            else if (kind == Kind.Units) UnitForm();
            else if (kind == Kind.Chassis)
            {
                Text(draft, "name", "Chassis name");
                Choice(draft, "unitClass", "Unit type", UnitTypes(), baseline.EditorHasId(kind, id));
            }
            else if (kind == Kind.Pilots) PilotForm();
            else if (kind == Kind.Objects)
            {
                Text(draft, "name", "Display name");
                Choice(draft, "assetId", "Installed object", registered(Kind.Objects)
                    .Select(row => (row.Id, Name(row.Properties))), Original(kind, id) != null);
            }
            formContent.sizeDelta = new Vector2(0, rowY + 4);
            formScroll.StopMovement();
            formContent.anchoredPosition = new Vector2(0, Mathf.Clamp(position, 0, Mathf.Max(0, rowY - formScroll.viewport.rect.height)));
        }

        private IEnumerable<(string, string)> UnitTypes() =>
            new[] { "BattleMech", "IndustrialMech", "CombatVehicle", "SupportVehicle", "Vtol", "BattleArmor" }
                .Select(type => (type, WrittenType(type)));

        private static string WrittenType(string raw) => raw switch
        {
            "BattleMech" => "BattleMech", "IndustrialMech" => "IndustrialMech", "Vtol" => "VTOL",
            "BattleArmor" => "Battle armor", "CombatVehicle" => "Combat vehicle", "SupportVehicle" => "Support vehicle",
            null or "" => "—", _ => ArmyBuilderView.Readable(raw)
        };

        private void UnitForm()
        {
            bool original = baseline.EditorHasId(kind, id);
            switch (section)
            {
                case Section.General:
                    var chassis = effective.EditorEntries(Kind.Chassis).OrderBy(row => row.Label, StringComparer.OrdinalIgnoreCase).ToArray();
                    Choice(draft, "chassisId", "Chassis", chassis.Select(row => (row.Id, row.Label)), original, selected: key =>
                    {
                        var owner = effective.EditorProperties(Kind.Chassis, key);
                        if (owner == null) return;
                        draft["unitClass"] = owner["unitClass"]?.DeepClone();
                        ObjectAt(draft, "metadata")["chassis"] = owner["name"]?.DeepClone();
                    });
                    Read("Unit type", WrittenType((string)draft["unitClass"]));
                    var metadata = ObjectAt(draft, "metadata");
                    Text(metadata, "chassis", "Display name");
                    Text(metadata, "model", "Variant");
                    Text(metadata, "techBase", "Technology");
                    Text(metadata, "role", "Role");
                    break;
                case Section.Combat:
                    if (draft["card"] is not JObject card)
                    {
                        Read("Combat card", "This source entry has no printed card.", 50);
                        break;
                    }
                    Number(card, "PV", "Point value");
                    Number(card, "SZ", "Size");
                    Number(card, "TMM", "TMM");
                    Number(card, "OV", "Overheat");
                    Number(card, "Arm", "Armor");
                    Number(card, "Str", "Structure");
                    if (card["dmg"] is JObject damage)
                    {
                        foreach (var (key, label) in new[] { ("dmgS", "Short damage"), ("dmgM", "Medium damage"),
                            ("dmgL", "Long damage"), ("dmgE", "Extreme damage") })
                            if (damage[key]?.Type != JTokenType.Null && damage[key] != null)
                                Text(damage, key, label, limit: 8);
                    }
                    Movement();
                    break;
                case Section.Abilities:
                    var printed = effective.EditorAbilities(id ?? sourceId);
                    if (editingNew && sourceId != null) printed = baseline.EditorAbilities(sourceId);
                    Read("Printed special abilities", printed.Length == 0 ? "None" : string.Join("  ·  ", printed), 82);
                    Read("Rule support", "Printed abilities and their implementation limits follow the source profile.", 58);
                    break;
                case Section.Availability:
                    Number(draft, "introductionYear", "Introduction year", original);
                    Check("Enabled", !candidateDisabled, enabled => candidateDisabled = !enabled);
                    var eras = effective.RecordedEras(id).ToArray();
                    Read("Source availability", eras.Length == 0 ? "No verified era listings" :
                        string.Join("\n", effective.BrowserEras.Where(era => eras.Contains(era.Key)).Select(era => era.Label)), 205);
                    var eligibility = editingNew ? null : effective.GetEligibility(id).Block;
                    Read("Eligibility", eligibility ?? "Historical play uses source faction and era evidence.", 70);
                    break;
            }
        }

        private static JObject ObjectAt(JObject owner, string key)
        {
            if (owner[key] is JObject value) return value;
            value = new JObject();
            owner[key] = value;
            return value;
        }

        private static readonly (string, string)[] MovementModes =
        {
            ("", "Ground"), ("j", "Jump"), ("f", "Foot"), ("t", "Tracked"), ("w", "Wheeled"),
            ("h", "Hover"), ("v", "VTOL"), ("s", "Submerged")
        };

        private void Movement()
        {
            if (draft["movement"] is not JArray moves)
            {
                Read("Movement", "The source has no editable movement entries.");
                return;
            }
            Read("Movement modes", "Inches per move. Select one primary mode.", 40);
            for (int index = 0; index < moves.Count; index++)
            {
                if (moves[index] is not JObject move) continue;
                Choice(move, "mode", $"Mode {index + 1}", MovementModes);
                Number(move, "inches", "Allowance");
                var line = Row("Movement actions");
                Slice(line, (bool?)move["primary"] == true ? "Primary ✓" : "Make primary", .37f, .69f,
                    () => ChangeForm(() =>
                    {
                        foreach (var option in moves.OfType<JObject>()) option["primary"] = option == move;
                    }, true));
                Slice(line, "Remove", .70f, 1, () => ChangeForm(() =>
                {
                    bool wasPrimary = (bool?)move["primary"] == true;
                    move.Remove();
                    if (wasPrimary && moves.First is JObject first) first["primary"] = true;
                }, true));
            }
            var add = Row("Add movement");
            Slice(add, "Add movement mode", .37f, 1, () => ChangeForm(() => moves.Add(new JObject
            {
                ["mode"] = MovementModes.FirstOrDefault(option => moves.All(move => (string)move["mode"] != option.Item1)).Item1 ?? "",
                ["inches"] = 0, ["primary"] = moves.Count == 0
            }), true)).interactable = moves.Count < MovementModes.Length;
        }

        private void PilotForm()
        {
            if (section == Section.Abilities)
            {
                var picks = draft["Spa"] as JArray ?? new JArray();
                var choices = PilotRules.SupportedAbilities.OrderBy(value => value, StringComparer.Ordinal).SelectMany(ability =>
                    ability is "Lucky" or "Float Like a Butterfly" ? Enumerable.Range(1, 4).Select(count => $"{ability} ({count})") :
                    new[] { ability });
                var label = Row("Pilot training", 31);
                FieldLabel(label, "Training");
                Slice(label, "Add ability", .37f, 1, () =>
                {
                    CloseChoice();
                    choice = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 30, "Special pilot abilities",
                        choices.Select(code => (code, code)), null, (code, _) =>
                        {
                            CloseChoice();
                            ChangeForm(() =>
                            {
                                draft["Spa"] = new JArray(picks.Values<string>().Where(value =>
                                    value.Split('(')[0].TrimEnd() != code.Split('(')[0].TrimEnd()).Append(code));
                            }, true);
                        }, CloseChoice);
                });
                foreach (string code in picks.Values<string>())
                {
                    var ability = Row(code);
                    FieldLabel(ability, code);
                    Slice(ability, "Remove", .72f, 1, () => ChangeForm(() =>
                        draft["Spa"] = new JArray(picks.Values<string>().Where(value => value != code)), true));
                }
                return;
            }

            Text(draft, "Name", "Name", limit: 44);
            Text(draft, "Callsign", "Callsign", limit: 24);
            Number(draft, "Skill", "Skill (0–7)");
            Choice(draft, "OriginFaction", "Faction Born", effective.BrowserFactions
                .Concat(SupplementalDatabase.CustomFactions()).Prepend(("", "Unknown")));
            Choice(draft, "CultureId", "Culture", PilotNameCatalog.Shared.Cultures
                .Select(culture => (culture.id, ArmyBuilderView.Readable(culture.id))).Prepend(("", "Unspecified")));
            foreach (var layer in PortraitCatalog.Shared.Layers)
            {
                var parts = PilotParts();
                var current = parts.FirstOrDefault(part => part.LayerId == layer.id);
                if (current.LayerId == null) continue;
                var choices = PortraitCatalog.Shared.Choices(layer.id, parts, PresetBirthplace);
                if (layer.palette is { Length: > 0 } && choices.Length == 0)
                {
                    var value = new JObject { ["value"] = current.ColorId };
                    Choice(value, "value", layer.label, layer.palette.Select(color => (color,
                        PortraitCatalog.Shared.ColorLabel(color) ?? color)), selected: color => SetPilotPart(layer.id, null, color));
                }
                else if (choices.Length > 0)
                {
                    var value = new JObject { ["value"] = current.VariantId };
                    Choice(value, "value", layer.label, choices.Select(option => (option.id, option.label)),
                        selected: variant => SetPilotPart(layer.id, variant, null));
                }
            }
        }

        private PortraitLayerChoice[] PilotParts()
        {
            var existing = (draft?["Portrait"] as JArray)?.ToObject<ArmyPortraitPart[]>() ?? Array.Empty<ArmyPortraitPart>();
            return PortraitCatalog.Shared.Normalize(existing.Select(part => new PortraitLayerChoice(part.LayerId, part.VariantId, part.ColorId)).ToArray(),
                factionBorn: PresetBirthplace);
        }

        private string PresetBirthplace => PortraitCollection.CanonicalBirthplace((string)draft?["OriginFaction"]);

        private void SetPilotPart(string layer, string variant, string color)
        {
            var previous = (draft["Portrait"] as JArray)?.ToObject<ArmyPortraitPart[]>() ?? Array.Empty<ArmyPortraitPart>();
            var parts = PilotParts().Select(part => part.LayerId == layer
                ? new PortraitLayerChoice(layer, variant ?? part.VariantId, color ?? part.ColorId) : part).ToArray();
            var resolved = PortraitCatalog.Shared.WithUnrecognizedParts(PortraitCatalog.Shared.Normalize(parts, factionBorn: PresetBirthplace),
                previous.Select(part => new PortraitLayerChoice(part.LayerId, part.VariantId, part.ColorId)).ToArray());
            draft["Portrait"] = JArray.FromObject(resolved.Select(part => new ArmyPortraitPart
                { LayerId = part.LayerId, VariantId = part.VariantId, ColorId = part.ColorId }));
        }

        private RectTransform Row(string name, float height = 31)
        {
            var row = HudWidgets.Rect(formContent, name);
            Top(row, rowY, height);
            rowY += height + 4;
            return row;
        }

        private void Read(string label, string value, float height = 31)
        {
            var row = Row(label, height);
            FieldLabel(row, label);
            var text = HudWidgets.Label(row, "Read-only value", value, 15);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            Range(text.rectTransform, .37f, 1);
        }

        private static void FieldLabel(RectTransform row, string title)
        {
            var label = HudWidgets.Label(row, "Property label", title, 14, HudWidgets.Secondary);
            Range(label.rectTransform, 0, .37f);
        }

        private void Text(JObject target, string key, string label, bool locked = false, int limit = 96,
            bool numeric = false, Action<string> onChanged = null, string display = null)
        {
            var row = Row(label);
            FieldLabel(row, label);
            var input = HudWidgets.Input(row, label, "—");
            input.characterLimit = limit;
            input.textViewport.offsetMin = new Vector2(8, 3);
            input.textViewport.offsetMax = new Vector2(-8, -3);
            input.interactable = !locked;
            if (locked) input.image.color = HudWidgets.Graphite;
            if (numeric) input.contentType = TMP_InputField.ContentType.IntegerNumber;
            string initial = display ?? (string)target[key] ?? "";
            input.SetTextWithoutNotify(initial);
            Range((RectTransform)input.transform, .37f, 1);
            input.onEndEdit.AddListener(value =>
            {
                if (value == initial) return;
                if (numeric && !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    input.SetTextWithoutNotify(initial);
                    status.text = "Enter a whole number.";
                    return;
                }
                ChangeForm(() =>
                {
                    target[key] = numeric ? new JValue(int.Parse(value, CultureInfo.InvariantCulture)) : new JValue(value.Trim());
                    onChanged?.Invoke(value);
                    initial = value;
                });
            });
        }

        private void Check(string title, bool value, Action<bool> change)
        {
            var row = Row(title);
            FieldLabel(row, title);
            var rect = HudWidgets.Rect(row, title + " checkbox");
            Range(rect, .37f, .46f);
            var frame = HudWidgets.Rect(rect, "Check frame");
            HudWidgets.Place(frame, 0, 3, 24, 24);
            var background = HudWidgets.Surface(frame, HudWidgets.Graphite);
            var fill = HudWidgets.Rect(frame, "Check fill");
            HudWidgets.Fill(fill, 5);
            var tick = HudWidgets.Surface(fill, HudWidgets.Amber);
            tick.raycastTarget = false;
            var toggle = availabilityEnabled = rect.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = background;
            toggle.graphic = tick;
            toggle.SetIsOnWithoutNotify(value);
            toggle.onValueChanged.AddListener(next => ChangeForm(() => change(next)));
        }

        private void Number(JObject value, string key, string label, bool locked = false) =>
            Text(value, key, label, locked, limit: 9, numeric: true);

        private void Choice(JObject target, string key, string label, IEnumerable<(string Key, string Label)> options,
            bool locked = false, Action<string> selected = null)
        {
            var choices = options.ToArray();
            var row = Row(label);
            FieldLabel(row, label);
            string current = (string)target[key];
            var match = choices.FirstOrDefault(option => option.Key == current).Label;
            var button = Slice(row, match ?? (locked ? "Unavailable" : "Choose…"), .37f, 1, () =>
            {
                CloseChoice();
                choice = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 32, label, choices, current,
                    (next, _) =>
                    {
                        CloseChoice();
                        if (current == next) return;
                        ChangeForm(() =>
                        {
                            target[key] = next;
                            selected?.Invoke(next);
                        }, true);
                    }, CloseChoice);
            });
            button.interactable = !locked && choices.Length != 0;
        }

        private void CloseChoice()
        {
            if (choice == null) return;
            choice.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(choice.gameObject);
            choice = null;
        }

        private static Button Slice(RectTransform row, string text, float left, float right, Action action)
        {
            var button = HudWidgets.Button(row, text, text, action);
            var caption = button.GetComponentInChildren<HudText>();
            caption.richText = false;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            Range((RectTransform)button.transform, left, right);
            return button;
        }

        private static void Range(RectTransform rect, float left, float right)
        {
            rect.anchorMin = new Vector2(left, 0);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(3, 0);
            rect.offsetMax = new Vector2(-3, 0);
        }
    }
}
