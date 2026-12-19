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
        private readonly PortraitCatalog catalog = PortraitCatalog.Shared;
        private readonly Func<ArmySetupRules> rules;
        private readonly Action<string> closed;
        private readonly RectTransform root, panel, header, body, content;
        private readonly PilotPortraitView preview;
        private readonly TMP_InputField name, callsign, origin;
        private readonly HudText originLabel;
        private readonly HudText heading, training, warning, skill, appearance;
        private readonly Button apply, cancel, randomize, lessSkill, moreSkill, spa, role, command;
        private readonly Button shuffleName, shuffleCallsign, shuffleAppearance, shuffleSpa;
        private readonly List<(PortraitCatalog.Layer Layer, Button Part, Button Color)> layerRows = new();
        private readonly List<AbilityTag> abilities = new();
        private readonly HashSet<CommandAbility> commands = new();
        private RectTransform popup;
        private ArmyDraft draft;
        private ArmySlot slot;
        private ArmyOfficer officer;
        private int selectedSkill;
        private string cultureId;
        private PortraitLayerChoice[] parts;
        private bool portraitEdited;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;

        internal PilotEditorView(Transform parent, Func<ArmySetupRules> rules, Action<string> closed, Action<string> hint = null)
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
            apply = ArmyUiIcon.Button(header, "Apply pilot", "check", Apply, HudWidgets.Amber);
            randomize = ArmyUiIcon.Button(header, "Randomize pilot", ArmyGlyph.Shuffle, Randomize);
            cancel = ArmyUiIcon.Button(header, "Cancel pilot editor", "x", Close, Color.white);
            body = HudWidgets.Scroll(panel, "Pilot settings scroll", out content);
            preview = new PilotPortraitView(panel);
            name = HudWidgets.Input(content, "Pilot name input", "Pilot name");
            name.characterLimit = 44;
            callsign = HudWidgets.Input(content, "Callsign input", "Callsign");
            callsign.characterLimit = 24;
            originLabel = HudWidgets.Label(content, "Pilot origin label", "Faction of origin", 15);
            origin = HudWidgets.Input(content, "Pilot origin input", "Unspecified");
            origin.characterLimit = 80;
            shuffleName = ArmyUiIcon.Button(content, "Shuffle pilot name", ArmyGlyph.Shuffle, () => ShuffleIdentity(true));
            shuffleCallsign = ArmyUiIcon.Button(content, "Shuffle callsign", ArmyGlyph.Shuffle, () => ShuffleIdentity(false));
            shuffleAppearance = ArmyUiIcon.Button(panel, "Shuffle appearance", ArmyGlyph.Shuffle, () => SetRandomPortrait(PilotRandomizer.CreateRandom()));
            shuffleSpa = ArmyUiIcon.Button(content, "Shuffle pilot abilities", ArmyGlyph.Shuffle, () => ShuffleTraining(PilotRandomizer.CreateRandom()));
            lessSkill = HudWidgets.Button(content, "Decrease pilot skill rating", "−", () => AdjustSkill(-1));
            moreSkill = HudWidgets.Button(content, "Increase pilot skill rating", "+", () => AdjustSkill(1));
            skill = HudWidgets.Label(content, "Pilot skill and adjusted PV", "", 16);
            skill.alignment = TextAlignmentOptions.Midline;
            spa = HudWidgets.Button(content, "Choose pilot abilities", "Pilot abilities", PickSpa);
            appearance = HudWidgets.Label(panel, "Appearance heading", "Appearance", 16);
            role = HudWidgets.Button(content, "Choose pilot officer role", "Officer role", PickRole);
            command = HudWidgets.Button(content, "Choose pilot command abilities", "Command abilities", PickCommand);
            training = HudWidgets.Label(content, "Pilot training summary", "", 15);
            training.alignment = TextAlignmentOptions.TopLeft;
            training.overflowMode = TextOverflowModes.Ellipsis;
            warning = HudWidgets.Label(panel, "Pilot validation", "", 15, HudWidgets.Damage);
            if (hint != null)
            {
                HudIcons.Hint(apply.targetGraphic, "Apply pilot changes", hint);
                HudIcons.Hint(cancel.targetGraphic, "Discard pilot changes", hint);
                HudIcons.Hint(randomize.targetGraphic, "Shuffle identity, appearance, Skill and SPAs", hint);
                HudIcons.Hint(shuffleName.targetGraphic, "Shuffle name", hint);
                HudIcons.Hint(shuffleCallsign.targetGraphic, "Shuffle callsign", hint);
                HudIcons.Hint(shuffleAppearance.targetGraphic, "Shuffle appearance", hint);
                HudIcons.Hint(shuffleSpa.targetGraphic, "Shuffle eligible SPAs at the current Skill", hint);
            }
            foreach (var layer in catalog.Layers)
            {
                var part = HudWidgets.Button(content, "Choose portrait " + layer.id, layer.label, () => PickPart(layer));
                var color = HudWidgets.Button(content, "Choose portrait color " + layer.id, "Color", () => PickColor(layer));
                if (layer.id.StartsWith(PortraitCollection.ColorPrefix, StringComparison.Ordinal)) part.gameObject.SetActive(false);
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
            origin.SetTextWithoutNotify(draft.OriginLabel(pilot.OriginFaction) ?? "");
            cultureId = pilot.CultureId;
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
            float panelWidth = Mathf.Min(w - 24, 660), panelHeight = Mathf.Min(h - 24, 615);
            float head = touch + 8, panelInner = panelWidth - 20;
            float frame = Mathf.Min(3 * touch + 16, panelInner * .27f);
            float inner = panelInner - frame - 8;
            HudWidgets.Place(panel, (w - panelWidth) / 2, (h - panelHeight) / 2, panelWidth, panelHeight);
            HudWidgets.Place(header, 0, 0, panelWidth, head);
            HudWidgets.Place(heading.rectTransform, 10, 0, panelInner - 3 * touch - 16, head);
            Put(apply, panelWidth - 3 * (touch + 4), 4, touch);
            Put(randomize, panelWidth - 2 * (touch + 4), 4, touch);
            Put(cancel, panelWidth - touch - 4, 4, touch);
            HudWidgets.Place(warning.rectTransform, 10, panelHeight - 39, panelInner, 37);
            HudWidgets.Place(body, 18 + frame, head + 8, inner, panelHeight - head - 49);
            HudWidgets.Place(preview.Root, 10, head + 8, frame, frame);
            float shuffleY = head + frame + 13;
            HudWidgets.Place(appearance.rectTransform, 10, shuffleY, frame - touch - 2, touch);
            Put(shuffleAppearance, 10 + frame - touch, shuffleY, touch);
            PlaceField(name, shuffleName, 0);
            PlaceField(callsign, shuffleCallsign, touch + 4);
            float originY = 2 * (touch + 4);
            float originWidth = Mathf.Min(136, inner * .42f);
            HudWidgets.Place(originLabel.rectTransform, 0, originY, originWidth, touch);
            HudWidgets.Place((RectTransform)origin.transform, originWidth + 4, originY, inner - originWidth - 4, touch);
            float skillY = originY + touch + 4;
            Put(lessSkill, 0, skillY, touch);
            Put(moreSkill, inner - touch, skillY, touch);
            HudWidgets.Place(skill.rectTransform, touch, skillY, inner - 2 * touch, touch);
            float y = skillY + touch + 7;
            float half = inner / 2 - 3;
            Put(spa, 0, y, half - touch - 4);
            Put(shuffleSpa, half - touch, y, touch);
            Put(role, half + 6, y, half);
            y += touch + 4;
            Put(command, 0, y, half);
            HudWidgets.Place(training.rectTransform, half + 7, y, half - 4, touch);
            y += touch + 4;
            int columns = inner >= 410 ? 2 : 1;
            float column = (inner - 6 * (columns - 1)) / columns;
            for (int i = 0; i < layerRows.Count; i++)
            {
                var row = layerRows[i];
                float start = i % columns * (column + 6);
                float top = y + i / columns * (touch + 4);
                bool tint = row.Layer.id.StartsWith(PortraitCollection.ColorPrefix, StringComparison.Ordinal);
                float colorWidth = tint ? column : row.Layer.palette.Length == 0 ? 0 : Mathf.Min(94, column * .35f);
                if (!tint) Put(row.Part, start, top, column - colorWidth);
                row.Color.gameObject.SetActive(colorWidth != 0);
                if (tint) Put(row.Color, start, top, column);
                else if (colorWidth != 0) Put(row.Color, start + column - colorWidth + 4, top, colorWidth - 4);
            }
            y += Mathf.CeilToInt((float)layerRows.Count / columns) * (touch + 4);

            void PlaceField(TMP_InputField field, Button shuffle, float top)
            {
                HudWidgets.Place((RectTransform)field.transform, 0, top, inner - touch - 4, touch);
                Put(shuffle, inner - touch, top, touch);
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
                    portraitEdited || slot.Pilot.Portrait.Count == 0
                        ? catalog.WithUnrecognizedParts(parts, slot.Pilot.Portrait) : slot.Pilot.Portrait,
                    EditedOrigin(), cultureId);
                warning.text = draft.ApplyPilot(slot, pilot, officer,
                    officer == ArmyOfficer.Commander ? commands.ToArray() : null, rules()) ?? "";
                if (warning.text.Length == 0) Close();
            }
            catch (ArgumentException error)
            {
                warning.text = error.Message;
            }
        }

        private void AdjustSkill(int delta)
        {
            selectedSkill = Mathf.Clamp(selectedSkill + delta, 0, 7);
            Refresh();
        }

        private string EditedOrigin() => origin.text.Trim() == draft.OriginLabel(slot.Pilot.OriginFaction)
            ? slot.Pilot.OriginFaction : draft.OriginTag(origin.text);

        private PilotNameCatalog.Culture Background(System.Random random)
        {
            var background = PilotNameCatalog.Shared.Background(random, cultureId);
            cultureId = background.id;
            return background;
        }

        private void ShuffleIdentity(bool changeName)
        {
            var random = PilotRandomizer.CreateRandom();
            if (changeName) ShuffleName(random, Background(random));
            else ShuffleCallsign(random);
        }

        private void ShuffleName(System.Random random, PilotNameCatalog.Culture background)
        {
            string originTag = EditedOrigin();
            string faction = draft.OriginLabel(string.IsNullOrEmpty(originTag) ? draft.FactionId : originTag);
            string value = name.text;
            for (int attempt = 0; attempt < 12 && value == name.text; attempt++)
                value = PilotRandomizer.Name(random, background, faction, draft.Year);
            name.SetTextWithoutNotify(value);
        }

        private void ShuffleCallsign(System.Random random)
        {
            string value;
            do { value = PilotRandomizer.Callsign(random); }
            while (value == callsign.text);
            callsign.SetTextWithoutNotify(value);
        }

        private void SetRandomPortrait(System.Random random)
        {
            parts = PilotRandomizer.Portrait(random, Background(random));
            portraitEdited = true;
            Refresh();
        }

        private void Randomize()
        {
            var random = PilotRandomizer.CreateRandom();
            cultureId = null;
            var background = Background(random);
            ShuffleName(random, background);
            ShuffleCallsign(random);
            var legal = Enumerable.Range(0, 8).Where(value => value != selectedSkill &&
                ValidateTraining(value, Array.Empty<AbilityTag>())).ToArray();
            if (legal.Length > 0) selectedSkill = legal[random.Next(legal.Length)];
            parts = PilotRandomizer.Portrait(random, background);
            portraitEdited = true;
            ShuffleTraining(random);
        }

        private void ShuffleTraining(System.Random random)
        {
            var chosen = PilotRandomizer.Training(random, selectedSkill, tags => ValidateTraining(selectedSkill, tags));
            abilities.Clear();
            abilities.AddRange(chosen);
            Refresh();
        }

        private bool ValidateTraining(int rating, AbilityTag[] training)
        {
            var candidate = new BattlePilot(slot.Pilot.Id, slot.Pilot.Name, slot.Pilot.Callsign, rating, training);
            return draft.ValidatePilot(slot, candidate, officer, officer == ArmyOfficer.Commander ? commands.ToArray() : null,
                rules(), out _) == null;
        }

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
            shuffleAppearance.interactable = catalog.Collection != null;
            var (maxAbilities, points) = PilotRules.TrainingLimits(selectedSkill);
            int totalSkill = draft.Slots.Sum(item => item.Skill) - slot.Skill + selectedSkill;
            int allowance = BattleTurn.CommandSlots(totalSkill, draft.Slots.Count, commands.Count == 1 ? commands.First() : null);
            int spent = abilities.Sum(tag => PilotRules.TrainingCost(tag.Code));
            skill.text = $"Skill {selectedSkill} · {AdjustedPv(selectedSkill)}";
            lessSkill.interactable = selectedSkill > 0;
            moreSkill.interactable = selectedSkill < 7;
            shuffleSpa.interactable = rules().Pilots && slot.Definition != null;
            SetCaption(spa, $"SPA · {spent}/{points} points");
            SetCaption(role, "Officer · " + officer);
            SetCaption(command, officer == ArmyOfficer.Commander ? $"Command abilities · {commands.Count}/{allowance}" : "Command abilities");
            spa.interactable = rules().Pilots && slot.Definition != null || abilities.Count > 0;
            command.interactable = officer == ArmyOfficer.Commander && (rules().Commands || commands.Count > 0);
            training.text = $"Base PV {slot.Definition?.Profile.Pv.ToString() ?? "unavailable"} · SPA {abilities.Count}/{maxAbilities} · {spent}/{points} points";
            if (abilities.Count > 0) training.text += "\n" + string.Join(", ", abilities.Select(tag => tag.Code));
            if (commands.Count > 0 && officer == ArmyOfficer.Commander)
                training.text += "\n" + string.Join(", ", commands.OrderBy(value => value).Select(value => ArmyBuilderView.Readable(value.ToString())));
            if (catalog.Collection == null) training.text += "\nModular portrait collection unavailable.";
            foreach (var row in layerRows)
            {
                var part = Part(row.Layer);
                var variant = catalog.Find(part);
                SetCaption(row.Part, $"{row.Layer.label} · {variant?.label ?? "Unavailable"}");
                row.Part.interactable = catalog.Choices(row.Layer.id, parts).Length > 1;
                string color = catalog.ColorLabel(part.ColorId) ?? "Color";
                bool tint = row.Layer.id.StartsWith(PortraitCollection.ColorPrefix, StringComparison.Ordinal);
                SetCaption(row.Color, tint ? $"{row.Layer.label} · {color}" : color);
                row.Color.interactable = tint;
            }
        }

        private string AdjustedPv(int rating) => slot.Definition != null
            ? $"{CombatPointValue.Adjust(slot.Definition.Profile.Pv, rating)} PV" : "PV unavailable";

        private void Put(Button button, float x, float y, float w) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, touch);

        private static void SetCaption(Button button, string caption) => button.GetComponentInChildren<HudText>().text = caption;
    }
}
