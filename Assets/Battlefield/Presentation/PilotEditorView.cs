using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class PilotEditorView
    {
        private static readonly string[] GivenNames = { "Ari", "Dara", "Inez", "Kai", "Lin", "Mara", "Noor", "Ren", "Sora", "Tariq" };
        private static readonly string[] Surnames = { "Arden", "Batra", "Chen", "Duarte", "Okafor", "Park", "Reyes", "Sato", "Vale" };
        private static readonly string[] Callsigns = { "Anchor", "Beacon", "Bramble", "Cipher", "Flint", "Kite", "Mica", "Rook", "Talon", "Wren" };
        private readonly PortraitCatalog catalog = PortraitCatalog.Shared;
        private readonly Func<ArmySetupRules> rules;
        private readonly Action<string> closed;
        private readonly RectTransform root, panel, header, body, content;
        private readonly PilotPortraitView preview;
        private readonly TMP_InputField name, callsign;
        private readonly HudText heading, training, warning;
        private readonly Button apply, cancel, randomize, skill, spa, role, command;
        private readonly List<(PortraitCatalog.Layer Layer, Button Part, Button Color)> layerRows = new();
        private readonly List<AbilityTag> abilities = new();
        private readonly HashSet<CommandAbility> commands = new();
        private RectTransform popup;
        private ArmyDraft draft;
        private ArmySlot slot;
        private ArmyOfficer officer;
        private int selectedSkill;
        private PortraitLayerChoice[] parts;
        private bool portraitEdited;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;

        internal PilotEditorView(Transform parent, Func<ArmySetupRules> rules, Action<string> closed)
        {
            this.rules = rules;
            this.closed = closed;
            root = HudWidgets.Rect(parent, "Pilot editor overlay");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(0, 0, 0, .65f));
            panel = HudWidgets.Rect(root, "Pilot editor");
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            header = HudWidgets.Rect(panel, "Pilot editor title bar");
            HudWidgets.Surface(header, HudWidgets.Title);
            heading = HudWidgets.Label(header, "Pilot editor title", "Edit pilot", 20);
            heading.overflowMode = TextOverflowModes.Ellipsis;
            apply = HudWidgets.Button(header, "Apply pilot", "Apply", Apply, HudWidgets.Amber);
            cancel = HudWidgets.Button(header, "Cancel pilot editor", "Cancel", () => Close());
            body = HudWidgets.Scroll(panel, "Pilot settings scroll", out content);
            preview = new PilotPortraitView(content);
            name = HudWidgets.Input(content, "Pilot name input", "Pilot name");
            name.characterLimit = 44;
            callsign = HudWidgets.Input(content, "Callsign input", "Callsign");
            callsign.characterLimit = 24;
            randomize = HudWidgets.Button(content, "Randomize pilot", "Random name, callsign & portrait", Randomize);
            skill = HudWidgets.Button(content, "Choose pilot skill", "Skill", PickSkill);
            spa = HudWidgets.Button(content, "Choose pilot abilities", "Pilot abilities", PickSpa);
            role = HudWidgets.Button(content, "Choose pilot officer role", "Officer role", PickRole);
            command = HudWidgets.Button(content, "Choose pilot command abilities", "Command abilities", PickCommand);
            training = HudWidgets.Label(content, "Pilot training summary", "", 15);
            training.alignment = TextAlignmentOptions.TopLeft;
            training.overflowMode = TextOverflowModes.Ellipsis;
            warning = HudWidgets.Label(panel, "Pilot validation", "", 15, HudWidgets.Damage);
            foreach (var layer in catalog.Layers)
            {
                var part = HudWidgets.Button(content, "Choose portrait " + layer.id, layer.label, () => PickPart(layer));
                var color = HudWidgets.Button(content, "Choose portrait color " + layer.id, "Color", () => PickColor(layer));
                layerRows.Add((layer, part, color));
            }
            root.gameObject.SetActive(false);
        }

        internal void Open(ArmyDraft source, ArmySlot target, float w, float h, float t)
        {
            draft = source;
            slot = target;
            var pilot = slot.Pilot;
            selectedSkill = pilot.Skill;
            name.SetTextWithoutNotify(pilot.Name);
            callsign.SetTextWithoutNotify(pilot.Callsign);
            parts = catalog.Normalize(pilot.Portrait);
            portraitEdited = false;
            abilities.Clear();
            abilities.AddRange(pilot.Abilities);
            commands.Clear();
            commands.UnionWith(draft.Commands);
            officer = slot.Officer;
            heading.text = "Edit pilot · " + slot.DisplayName;
            warning.text = "";
            content.anchoredPosition = Vector2.zero;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            Layout(w, h, t);
            Refresh();
        }

        internal void Layout(float w, float h, float t)
        {
            if (!IsOpen) return;
            ClosePopup();
            (width, height, touch) = (w, h, Mathf.Max(44, t));
            float panelWidth = Mathf.Min(w - 24, 620), panelHeight = Mathf.Min(h - 24, 745);
            float head = touch + 10, inner = panelWidth - 20;
            HudWidgets.Place(panel, (w - panelWidth) / 2, (h - panelHeight) / 2, panelWidth, panelHeight);
            HudWidgets.Place(header, 0, 0, panelWidth, head);
            HudWidgets.Place(heading.rectTransform, 10, 0, inner - 178, head);
            Put(cancel, panelWidth - 88, 5, 80);
            Put(apply, panelWidth - 174, 5, 80);
            HudWidgets.Place(warning.rectTransform, 10, panelHeight - 42, inner, 40);
            HudWidgets.Place(body, 10, head + 8, inner, panelHeight - head - 53);
            float frame = Mathf.Min(3 * touch + 10, inner * .34f);
            HudWidgets.Place(preview.Root, 0, 0, frame, frame);
            float x = frame + 8, side = inner - x;
            HudWidgets.Place((RectTransform)name.transform, x, 0, side, touch);
            HudWidgets.Place((RectTransform)callsign.transform, x, touch + 5, side, touch);
            Put(randomize, x, 2 * (touch + 5), side);
            float y = Mathf.Max(frame, 3 * touch + 10) + 8;
            Put(skill, 0, y, inner / 2 - 3);
            Put(spa, inner / 2 + 3, y, inner / 2 - 3);
            y += touch + 5;
            Put(role, 0, y, inner / 2 - 3);
            Put(command, inner / 2 + 3, y, inner / 2 - 3);
            y += touch + 5;
            HudWidgets.Place(training.rectTransform, 2, y, inner - 4, 68);
            y += 72;
            foreach (var row in layerRows)
            {
                float colorWidth = row.Layer.palette.Length == 0 ? 0 : Mathf.Min(146, inner / 3);
                Put(row.Part, 0, y, inner - colorWidth);
                row.Color.gameObject.SetActive(colorWidth != 0);
                Put(row.Color, inner - colorWidth + 4, y, colorWidth - 4);
                y += touch + 4;
            }
            content.sizeDelta = new Vector2(0, y);
        }

        internal void Back()
        {
            if (popup != null) ClosePopup();
            else Close();
        }

        private void Close()
        {
            ClosePopup();
            EventSystem.current?.SetSelectedGameObject(null);
            root.gameObject.SetActive(false);
            closed(null);
        }

        private void Apply()
        {
            try
            {
                var pilot = new BattlePilot(slot.Pilot.Id, name.text, callsign.text, selectedSkill, abilities,
                    portraitEdited || slot.Pilot.Portrait.Count == 0 ? parts : slot.Pilot.Portrait);
                warning.text = draft.ApplyPilot(slot, pilot, officer,
                    officer == ArmyOfficer.Commander ? commands.ToArray() : null, rules()) ?? "";
                if (warning.text.Length == 0) Close();
            }
            catch (ArgumentException error)
            {
                warning.text = error.Message;
            }
        }

        internal static (string Name, string Callsign) RandomIdentity(System.Random random) =>
            ($"{GivenNames[random.Next(GivenNames.Length)]} {Surnames[random.Next(Surnames.Length)]}",
                Callsigns[random.Next(Callsigns.Length)]);

        private void Randomize()
        {
            var random = new System.Random(Guid.NewGuid().GetHashCode());
            var identity = RandomIdentity(random);
            name.SetTextWithoutNotify(identity.Name);
            callsign.SetTextWithoutNotify(identity.Callsign);
            parts = catalog.Normalize(null, random);
            portraitEdited = true;
            Refresh();
        }

        private void PickSkill() => Pick("Skill", Enumerable.Range(0, 8).Select(value =>
            (value.ToString(), $"Skill {value} · {AdjustedPv(value)}")),
            selectedSkill.ToString(), key => selectedSkill = int.Parse(key));

        private static string Family(string name) => name.Split(" (", StringSplitOptions.None)[0];

        private void PickSpa()
        {
            var options = new List<(string Key, string Label)>();
            foreach (var tag in abilities) options.Add(("-" + tag.Code, "Remove · " + tag.Code));
            if (rules().Pilots && slot.Definition != null)
                foreach (var ability in PilotRules.SupportedAbilities.OrderBy(value => value, StringComparer.Ordinal))
                {
                    bool charges = ability is "Lucky" or "Float Like a Butterfly";
                    for (int i = 1; i <= (charges ? 4 : 1); i++)
                    {
                        string key = charges ? $"{ability} ({i})" : ability;
                        if (abilities.Any(tag => tag.Code == key)) continue;
                        string verb = abilities.Any(tag => Family(tag.Code) == ability) ? "Change · " : "Add · ";
                        options.Add((key, verb + key + " · " + PilotRules.Tag(key).Explanation.Split('.')[0]));
                    }
                }
            Pick("Special Pilot Abilities", options, null, key =>
            {
                if (key[0] == '-') abilities.RemoveAll(tag => tag.Code == key.Substring(1));
                else
                {
                    abilities.RemoveAll(tag => Family(tag.Code) == Family(key));
                    abilities.Add(PilotRules.Tag(key));
                }
            });
        }

        private void PickRole() => Pick("Officer assignment", Enum.GetValues(typeof(ArmyOfficer)).Cast<ArmyOfficer>()
            .Select(value => (value.ToString(), value.ToString())), officer.ToString(),
                key => officer = Enum.Parse<ArmyOfficer>(key));

        private void PickCommand() => Pick("Special Command Abilities", Enum.GetValues(typeof(CommandAbility)).Cast<CommandAbility>()
            .Where(value => value != CommandAbility.RegionalSpecialization && (rules().Commands || commands.Contains(value)))
            .Select(value => (value.ToString(), (commands.Contains(value) ? "Remove · " : "Add · ") + ArmyBuilderView.Readable(value.ToString()))),
            null, key =>
            {
                var value = Enum.Parse<CommandAbility>(key);
                if (!commands.Remove(value)) commands.Add(value);
            });

        private void PickPart(PortraitCatalog.Layer layer) => Pick(layer.label,
            catalog.Choices(layer.id, parts).Select(variant => (variant.id, variant.label)), Part(layer).VariantId,
            key => SetPart(layer, key, Part(layer).ColorId));

        private void PickColor(PortraitCatalog.Layer layer) => Pick(layer.label + " color",
            layer.palette.Select(id => (id, catalog.ColorLabel(id) ?? id)), Part(layer).ColorId,
            key => SetPart(layer, Part(layer).VariantId, key));

        private PortraitLayerChoice Part(PortraitCatalog.Layer layer) => Array.Find(parts, part => part.LayerId == layer.id);

        private void SetPart(PortraitCatalog.Layer layer, string part, string color)
        {
            parts = catalog.Normalize(parts.Where(choice => choice.LayerId != layer.id)
                .Append(new PortraitLayerChoice(layer.id, part, color)).ToArray());
            portraitEdited = true;
        }

        private void Pick(string heading, IEnumerable<(string Key, string Label)> options, string current, Action<string> selected)
        {
            ClosePopup();
            popup = HudChoicePopup.Open(root, width, height, touch, heading, options, current,
                (key, _) =>
                {
                    ClosePopup();
                    selected(key);
                    Refresh();
                }, ClosePopup);
        }

        private void ClosePopup()
        {
            if (popup == null) return;
            popup.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(popup.gameObject);
            popup = null;
        }

        private void Refresh()
        {
            preview.Bind(parts);
            var (maxAbilities, points) = PilotRules.TrainingLimits(selectedSkill);
            int totalSkill = draft.Slots.Sum(item => item.Skill) - slot.Skill + selectedSkill;
            int allowance = BattleTurn.CommandSlots(totalSkill, draft.Slots.Count, commands.Count == 1 ? commands.First() : null);
            int spent = abilities.Sum(tag => PilotRules.TrainingCost(tag.Code));
            SetCaption(skill, $"Skill {selectedSkill} · {AdjustedPv(selectedSkill)}");
            SetCaption(spa, $"SPA · {spent}/{points} points");
            SetCaption(role, "Officer · " + officer);
            SetCaption(command, officer == ArmyOfficer.Commander ? $"Command abilities · {commands.Count}/{allowance}" : "Command abilities");
            spa.interactable = rules().Pilots && slot.Definition != null || abilities.Count > 0;
            command.interactable = officer == ArmyOfficer.Commander && (rules().Commands || commands.Count > 0);
            training.text = $"Base PV {slot.Definition?.Profile.Pv.ToString() ?? "unavailable"} · SPA {abilities.Count}/{maxAbilities} · {spent}/{points} points";
            if (abilities.Count > 0) training.text += "\n" + string.Join(", ", abilities.Select(tag => tag.Code));
            if (commands.Count > 0 && officer == ArmyOfficer.Commander)
                training.text += "\n" + string.Join(", ", commands.OrderBy(value => value).Select(value => ArmyBuilderView.Readable(value.ToString())));
            if (!portraitEdited && slot.Pilot.Portrait.Count > 0 && !parts.SequenceEqual(slot.Pilot.Portrait))
                training.text += "\nUnavailable portrait parts use a preview fallback. Portrait edits replace them.";
            foreach (var row in layerRows)
            {
                var part = Part(row.Layer);
                var variant = catalog.Find(part);
                SetCaption(row.Part, $"{row.Layer.label} · {variant?.label ?? "Unavailable"}");
                row.Part.interactable = catalog.Choices(row.Layer.id, parts).Length > 1;
                SetCaption(row.Color, catalog.ColorLabel(part.ColorId) ?? "Color");
                row.Color.interactable = variant != null && (variant.tile >= 0 || !string.IsNullOrEmpty(variant.sprite));
            }
        }

        private string AdjustedPv(int rating) => slot.Definition != null
            ? $"{CombatPointValue.Adjust(slot.Definition.Profile.Pv, rating)} PV" : "PV unavailable";

        private void Put(Button button, float x, float y, float w) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, touch);

        private static void SetCaption(Button button, string caption) => button.GetComponentInChildren<HudText>().text = caption;
    }
}
