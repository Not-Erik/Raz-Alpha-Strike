using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PilotEditorView
    {
        private enum Tab { Pilot, Face, Hair, Gear, Colors }

        private sealed class AppearanceRow
        {
            internal PortraitCatalog.Layer Layer;
            internal Tab Tab;
            internal RectTransform Root;
            internal HudText Label;
            internal Button Previous, Value, Next;
            internal Image Swatch;
            internal (string Key, string Label)[] Options;
            internal string Current;
        }

        private readonly PortraitCatalog catalog = PortraitCatalog.Shared;
        private readonly Func<ArmySetupRules> rules;
        private readonly Action<string> closed;
        private readonly RectTransform root, panel, header, sidebar, tabStrip;
        private readonly (Button Button, RectTransform Scroll, RectTransform Content)[] pages = new (Button, RectTransform, RectTransform)[5];
        private readonly PilotPortraitView preview;
        private readonly TMP_InputField name, callsign, origin;
        private readonly HudText nameLabel, callsignLabel, originLabel, skillLabel;
        private readonly HudText heading, training, warning, skill, summaryName, summaryCallsign, summaryTraining;
        private readonly Button apply, cancel, randomize, lessSkill, moreSkill, spa, role, command, presets;
        private readonly Button shuffleName, shuffleCallsign, shuffleAppearance, shuffleSpa;
        private readonly Button pickBirthplace;
        private readonly List<AppearanceRow> layerRows = new();
        private readonly List<AbilityTag> abilities = new();
        private readonly HashSet<CommandAbility> commands = new();
        private RectTransform popup;
        private ArmyDraft draft;
        private ArmySlot slot;
        private Func<BattlePilot, string> identityEdit;
        private ArmyOfficer officer;
        private int selectedSkill;
        private string cultureId;
        private PortraitLayerChoice[] parts;
        private bool portraitEdited;
        private Tab activeTab;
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
            sidebar = HudWidgets.Rect(panel, "Live pilot summary");
            sidebar.gameObject.AddComponent<RectMask2D>();
            preview = new PilotPortraitView(sidebar);
            summaryName = Text("Live pilot name", 19);
            summaryCallsign = Text("Live callsign", 15);
            summaryTraining = Text("Live pilot training", 15);
            summaryTraining.color = HudWidgets.Secondary;
            shuffleAppearance = HudWidgets.Button(sidebar, "Shuffle appearance", "Shuffle appearance",
                () => SetRandomPortrait(PilotRandomizer.CreateRandom()));
            tabStrip = HudWidgets.Rect(panel, "Pilot editor tabs");
            foreach (var tab in Enum.GetValues(typeof(Tab)).Cast<Tab>())
            {
                var button = HudWidgets.Button(tabStrip, tab + " tab", tab.ToString(), () => ShowTab(tab));
                var scroll = HudWidgets.Scroll(panel, tab + " settings scroll", out var page);
                pages[(int)tab] = (button, scroll, page);
            }

            var content = pages[(int)Tab.Pilot].Content;
            nameLabel = HudWidgets.Label(content, "Pilot name label", "Name", 15);
            callsignLabel = HudWidgets.Label(content, "Pilot callsign label", "Callsign", 15);
            name = HudWidgets.Input(content, "Pilot name input", "Pilot name", _ => RefreshIdentity());
            name.characterLimit = 44;
            callsign = HudWidgets.Input(content, "Callsign input", "Callsign", _ => RefreshIdentity());
            callsign.characterLimit = 24;
            originLabel = HudWidgets.Label(content, "Pilot origin label", "Faction Born", 15);
            origin = HudWidgets.Input(content, "Pilot origin input", "Unknown");
            origin.characterLimit = 80;
            foreach (var input in new[] { name, callsign })
                input.onEndEdit.AddListener(_ => TrackPilot(endText: true));
            origin.onEndEdit.AddListener(_ =>
            {
                if (!IsOpen) return;
                Refresh();
                TrackPilot(endText: true);
            });
            pickBirthplace = ArmyUiIcon.Button(content, "Choose faction born", "chevron-right", () =>
                Pick("Faction Born", draft.BirthplaceOptions.Prepend(("", "Unknown")), EditedOrigin(),
                    key => origin.SetTextWithoutNotify(draft.OriginLabel(key) ?? "")));
            shuffleName = ArmyUiIcon.Button(content, "Shuffle pilot name", ArmyGlyph.Shuffle, () => ShuffleIdentity(true));
            shuffleCallsign = ArmyUiIcon.Button(content, "Shuffle callsign", ArmyGlyph.Shuffle, () => ShuffleIdentity(false));
            shuffleSpa = ArmyUiIcon.Button(content, "Shuffle pilot abilities", ArmyGlyph.Shuffle, () => ShuffleTraining(PilotRandomizer.CreateRandom()));
            lessSkill = HudWidgets.Button(content, "Decrease pilot skill rating", "−", () => AdjustSkill(-1));
            moreSkill = HudWidgets.Button(content, "Increase pilot skill rating", "+", () => AdjustSkill(1));
            skillLabel = HudWidgets.Label(content, "Pilot skill label", "Skill", 15);
            skill = HudWidgets.Label(content, "Pilot skill", "", 16);
            skill.alignment = TextAlignmentOptions.Midline;
            spa = HudWidgets.Button(content, "Choose pilot abilities", "Pilot abilities", PickSpa);
            role = HudWidgets.Button(content, "Choose pilot officer role", "Officer role", PickRole);
            command = HudWidgets.Button(content, "Choose pilot command abilities", "Command abilities", PickCommand);
            presets = HudWidgets.Button(content, "Choose pilot preset", "Pilot presets", PickPreset);
            training = HudWidgets.Label(content, "Pilot training summary", "", 15);
            training.alignment = TextAlignmentOptions.TopLeft;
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
                HudIcons.Hint(pickBirthplace.targetGraphic, "Choose the pilot’s birth faction.", hint);
            }
            foreach (var layer in catalog.Layers)
            {
                var tab = layer.palette.Length != 0 ? Tab.Colors : layer.id switch
                {
                    "Bases" or "Eyes" or "Eyebrows" or "Noses" or "Mouths" or "Details" => Tab.Face,
                    "Hair" or "FacialHair" => Tab.Hair,
                    _ => Tab.Gear
                };
                var row = new AppearanceRow { Layer = layer, Tab = tab };
                row.Root = HudWidgets.Rect(pages[(int)tab].Content, layer.id + " selector");
                string label = layer.id switch
                {
                    "Clothing" => "Uniform", "Headgear" => "Helmet / cap", "Cybernetics" => "Accessories", _ => layer.label
                };
                row.Label = HudWidgets.Label(row.Root, layer.id + " label", label, 15);
                string control = "Choose portrait " + (tab == Tab.Colors ? "color " : "") + layer.id;
                row.Previous = Arrow("Previous " + layer.id, -1);
                row.Value = HudWidgets.Button(row.Root, control, "", () => Pick(label, row.Options, row.Current,
                    key => SetSelection(row, key)));
                Caption(row.Value).overflowMode = TextOverflowModes.Ellipsis;
                Caption(row.Value).textWrappingMode = TextWrappingModes.NoWrap;
                row.Next = Arrow("Next " + layer.id, 1);
                if (tab == Tab.Colors)
                {
                    var swatch = HudWidgets.Rect(row.Value.transform, "Color swatch");
                    HudWidgets.Anchor(swatch, 0, .5f);
                    row.Swatch = HudWidgets.Surface(swatch, Color.white);
                    row.Swatch.raycastTarget = false;
                    swatch.anchoredPosition = new Vector2(5, 0);
                    swatch.sizeDelta = new Vector2(14, 14);
                    Caption(row.Value).rectTransform.offsetMin = new Vector2(23, 2);
                }
                layerRows.Add(row);

                Button Arrow(string buttonName, int direction)
                {
                    var button = ArmyUiIcon.Button(row.Root, buttonName, "chevron-right", () => Cycle(row, direction));
                    if (direction < 0) button.transform.Find("Icon").localRotation = Quaternion.Euler(0, 0, 180);
                    if (hint != null) HudIcons.Hint(button.targetGraphic, (direction < 0 ? "Previous " : "Next ") + label, hint);
                    return button;
                }
            }
            root.gameObject.SetActive(false);

            HudText Text(string label, int size)
            {
                var value = HudWidgets.Label(sidebar, label, "", size);
                value.richText = false;
                // The compact rows are shorter than TMP's full font line box.
                value.overflowMode = TextOverflowModes.Overflow;
                value.textWrappingMode = TextWrappingModes.NoWrap;
                return value;
            }
        }

        internal void Open(ArmyDraft source, ArmySlot target, float w, float h, float t,
            Func<BattlePilot, string> applyIdentity = null)
        {
            draft = source;
            slot = target;
            identityEdit = applyIdentity;
            foreach (var item in new Component[] { lessSkill, moreSkill, skillLabel, skill, spa, shuffleSpa, role, command, training })
                item.gameObject.SetActive(identityEdit == null);
            var pilot = slot.Pilot;
            selectedSkill = pilot.Skill;
            name.SetTextWithoutNotify(pilot.Name);
            callsign.SetTextWithoutNotify(pilot.Callsign);
            origin.SetTextWithoutNotify(draft.OriginLabel(pilot.OriginFaction) ?? "");
            cultureId = pilot.CultureId;
            parts = catalog.Normalize(pilot.Portrait, factionBorn: pilot.FactionBorn);
            portraitEdited = false;
            abilities.Clear();
            abilities.AddRange(pilot.Abilities);
            commands.Clear();
            commands.UnionWith(draft.Commands);
            officer = slot.Officer;
            heading.text = "Edit pilot · " + slot.DisplayName;
            warning.text = "";
            foreach (var page in pages)
            {
                page.Scroll.GetComponent<ScrollRect>().StopMovement();
                page.Content.anchoredPosition = Vector2.zero;
            }
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            ShowTab(Tab.Pilot);
            Layout(w, h, t);
            pilotHistory.Reset(CapturePilot());
            Refresh();
        }

        internal void Layout(float w, float h, float t)
        {
            if (!IsOpen) return;
            ClosePopup();
            const float pad = 10, gap = 4;
            (width, height, touch) = (w, h, Mathf.Max(44, t));
            float panelWidth = Mathf.Min(w - 24, 920), panelHeight = Mathf.Min(h - 24, 490);
            float head = touch + 8;
            float bodyHeight = panelHeight - head - 2 * pad;
            float left = (panelWidth - 3 * pad) * .34f, right = panelWidth - 3 * pad - left;
            float rightX = 2 * pad + left;
            HudWidgets.Place(panel, (w - panelWidth) / 2, (h - panelHeight) / 2, panelWidth, panelHeight);
            HudWidgets.Place(header, 0, 0, panelWidth, head);
            HudWidgets.Place(heading.rectTransform, pad, 0, panelWidth - 3 * (touch + gap) - 2 * pad, head);
            Put(apply, panelWidth - 3 * (touch + gap), 4, touch);
            Put(randomize, panelWidth - 2 * (touch + gap), 4, touch);
            Put(cancel, panelWidth - touch - gap, 4, touch);

            HudWidgets.Place(sidebar, pad, head + pad, left, bodyHeight);
            float frame = Mathf.Max(1, Mathf.Min(left, bodyHeight - 66 - touch));
            HudWidgets.Place(preview.Root, (left - frame) / 2, 0, frame, frame);
            HudWidgets.Place(summaryName.rectTransform, 0, frame + 4, left, 24);
            HudWidgets.Place(summaryCallsign.rectTransform, 0, frame + 28, left, 17);
            HudWidgets.Place(summaryTraining.rectTransform, 0, frame + 45, left, 18);
            Put(shuffleAppearance, 0, frame + 66, left);

            HudWidgets.Place(tabStrip, rightX, head + pad, right, touch);
            float tabWidth = (right - gap * (pages.Length - 1)) / pages.Length;
            float pageY = head + pad + touch + gap;
            const float warningHeight = 42;
            float viewportHeight = panelHeight - pageY - warningHeight - 2 * gap;
            for (int i = 0; i < pages.Length; i++)
            {
                Put(pages[i].Button, i * (tabWidth + gap), 0, tabWidth);
                HudWidgets.Place(pages[i].Scroll, rightX, pageY, right, viewportHeight);
            }
            HudWidgets.Place(warning.rectTransform, rightX, panelHeight - warningHeight - gap, right, warningHeight);
            LayoutPilot(right, gap);
            for (int i = 1; i < pages.Length; i++)
            {
                var tab = (Tab)i;
                var rows = layerRows.Where(row => row.Tab == tab).ToArray();
                int columns = tab == Tab.Colors && right >= 500 ? 2 : 1;
                float column = (right - (columns - 1) * gap) / columns;
                for (int index = 0; index < rows.Length; index++)
                {
                    var row = rows[index];
                    float x = index % columns * (column + gap), y = index / columns * (touch + gap);
                    float label = Mathf.Min(column * .39f, 120);
                    float arrow = Mathf.Min(touch, (column - label) * .22f);
                    HudWidgets.Place(row.Root, x, y, column, touch);
                    HudWidgets.Place(row.Label.rectTransform, 2, 0, label - 4, touch);
                    Put(row.Previous, label, 0, arrow);
                    Put(row.Value, label + arrow + gap, 0, column - label - 2 * (arrow + gap));
                    Put(row.Next, column - arrow, 0, arrow);
                }
                pages[i].Content.sizeDelta = new Vector2(0, Mathf.CeilToInt((float)rows.Length / columns) * (touch + gap));
            }
        }

        private void LayoutPilot(float width, float gap)
        {
            float labelWidth = Mathf.Min(122, width * .32f);
            float row = touch + gap;
            PlaceField(nameLabel, name, shuffleName, 0);
            PlaceField(callsignLabel, callsign, shuffleCallsign, row);
            PlaceField(originLabel, origin, pickBirthplace, 2 * row);
            HudWidgets.Place(skillLabel.rectTransform, 2, 3 * row, labelWidth - 2, touch);
            Put(lessSkill, labelWidth, 3 * row, touch);
            HudWidgets.Place(skill.rectTransform, labelWidth + touch, 3 * row, touch, touch);
            Put(moreSkill, labelWidth + 2 * touch, 3 * row, touch);

            float first = (width - gap - touch) / 2;
            Put(spa, 0, 4 * row, first - gap);
            Put(shuffleSpa, first, 4 * row, touch);
            Put(role, first + touch + gap, 4 * row, first);
            var hasPresets = DatabaseOverrides.Current?.EntriesFor(DatabaseOverrides.Kind.Pilots).Any(entry => !entry.Disabled) == true;
            presets.gameObject.SetActive(hasPresets && identityEdit == null);
            if (identityEdit != null)
            {
                pages[(int)Tab.Pilot].Content.sizeDelta = new Vector2(0, 3 * row);
                return;
            }
            Put(command, 0, 5 * row, hasPresets ? (width - gap) * .5f : width);
            Put(presets, (width + gap) * .5f, 5 * row, (width - gap) * .5f);
            HudWidgets.Place(training.rectTransform, 2, 6 * row + 2, width - 4, 58);
            SizeTrainingSummary();

            void PlaceField(HudText label, TMP_InputField field, Button shuffle, float y)
            {
                HudWidgets.Place(label.rectTransform, 2, y, labelWidth - 2, touch);
                float extras = shuffle == null ? 0 : touch + gap;
                HudWidgets.Place((RectTransform)field.transform, labelWidth, y, width - labelWidth - extras, touch);
                if (shuffle != null) Put(shuffle, width - touch, y, touch);
            }
        }

        private void ShowTab(Tab tab)
        {
            if (tab != activeTab) EventSystem.current?.SetSelectedGameObject(null);
            activeTab = tab;
            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                bool selected = (int)tab == i;
                page.Scroll.gameObject.SetActive(selected);
                Caption(page.Button).color = selected ? HudWidgets.Amber : HudWidgets.Ink;
            }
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
                string birthplace = EditedOrigin();
                if (birthplace == null)
                {
                    warning.text = "Choose an existing birth faction or leave it unknown.";
                    return;
                }
                var pilot = new BattlePilot(slot.Pilot.Id, name.text, callsign.text, selectedSkill, abilities,
                    portraitEdited || slot.Pilot.Portrait.Count == 0
                        ? catalog.WithUnrecognizedParts(parts, slot.Pilot.Portrait) : slot.Pilot.Portrait,
                    birthplace, cultureId);
                warning.text = (identityEdit != null ? identityEdit(pilot) : draft.ApplyPilot(slot, pilot, officer,
                    officer == ArmyOfficer.Commander ? commands.ToArray() : null, rules())) ?? "";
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

        private string EditedOrigin()
        {
            string value = origin.text.Trim();
            if (value.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return "";
            if (value == draft.OriginLabel(slot.Pilot.FactionBorn)) return slot.Pilot.FactionBorn;
            return draft.OriginTag(value);
        }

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
            TrackPilot();
        }

        private void ShuffleName(System.Random random, PilotNameCatalog.Culture background)
        {
            string originTag = EditedOrigin();
            string faction = draft.OriginLabel(string.IsNullOrEmpty(originTag) ? draft.FactionId : originTag);
            string value = name.text;
            for (int attempt = 0; attempt < 12 && value == name.text; attempt++)
                value = PilotRandomizer.Name(random, background, faction, draft.Year);
            name.SetTextWithoutNotify(value);
            RefreshIdentity();
        }

        private void ShuffleCallsign(System.Random random)
        {
            string value;
            do { value = PilotRandomizer.Callsign(random); }
            while (value == callsign.text);
            callsign.SetTextWithoutNotify(value);
            RefreshIdentity();
        }

        private void SetRandomPortrait(System.Random random)
        {
            parts = ShuffledPortrait(random, Background(random));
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
            if (identityEdit != null)
            {
                parts = ShuffledPortrait(random, background);
                portraitEdited = true;
                Refresh();
                return;
            }
            var legal = Enumerable.Range(0, 8).Where(value => value != selectedSkill &&
                ValidateTraining(value, Array.Empty<AbilityTag>())).ToArray();
            if (legal.Length > 0) selectedSkill = legal[random.Next(legal.Length)];
            parts = ShuffledPortrait(random, background);
            portraitEdited = true;
            ShuffleTraining(random);
        }

        private PortraitLayerChoice[] ShuffledPortrait(System.Random random, PilotNameCatalog.Culture background)
        {
            var ears = PortraitCatalog.FindChoice(parts, PortraitCollection.AnimalEars).VariantId;
            return PilotRandomizer.Portrait(random, background, EditedOrigin(),
                rollAnimalEars: !string.IsNullOrEmpty(ears) && ears != PortraitCollection.None);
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

        private void PickPreset()
        {
            var entries = DatabaseOverrides.Current.EntriesFor(DatabaseOverrides.Kind.Pilots).Where(entry => !entry.Disabled)
                .ToDictionary(entry => entry.Id, entry => entry.Properties.ToObject<ArmyFilePilot>().ToPilot());
            Pick("Pilot presets", entries.Select(entry => (entry.Key, entry.Value.DisplayName)), null, key =>
            {
                var pilot = entries[key];
                name.SetTextWithoutNotify(pilot.Name);
                callsign.SetTextWithoutNotify(pilot.Callsign);
                origin.SetTextWithoutNotify(draft.OriginLabel(pilot.OriginFaction));
                selectedSkill = pilot.Skill;
                parts = catalog.Normalize(pilot.Portrait, factionBorn: pilot.FactionBorn);
                portraitEdited = true;
                abilities.Clear();
                abilities.AddRange(pilot.Abilities);
                RefreshIdentity();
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

        private PortraitLayerChoice Part(PortraitCatalog.Layer layer) => Array.Find(parts, part => part.LayerId == layer.id);

        private void Cycle(AppearanceRow row, int direction)
        {
            int count = row.Options.Length;
            if (count < 2) return;
            int current = Array.FindIndex(row.Options, option => option.Key == row.Current);
            int next = current < 0 ? 0 : (current + direction + count) % count;
            SetSelection(row, row.Options[next].Key);
            Refresh();
        }

        private void SetSelection(AppearanceRow row, string key)
        {
            var current = Part(row.Layer);
            var change = row.Tab == Tab.Colors
                ? new PortraitLayerChoice(row.Layer.id, current.VariantId, key)
                : new PortraitLayerChoice(row.Layer.id, key, current.ColorId);
            parts = catalog.Normalize(parts.Where(choice => choice.LayerId != row.Layer.id).Append(change).ToArray(),
                factionBorn: EditedOrigin());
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
            string birthplace = EditedOrigin();
            preview.Bind(parts, factionBorn: birthplace);
            shuffleAppearance.interactable = catalog.Collection != null;
            var (maxAbilities, points) = PilotRules.TrainingLimits(selectedSkill);
            int totalSkill = draft.Slots.Sum(item => item.Skill) - slot.Skill + selectedSkill;
            int allowance = BattleTurn.CommandSlots(totalSkill, draft.Slots.Count, commands.Count == 1 ? commands.First() : null);
            int spent = abilities.Sum(tag => PilotRules.TrainingCost(tag.Code));
            RefreshIdentity();
            summaryTraining.text = identityEdit != null ? $"Skill {selectedSkill} · Campaign personnel" :
                $"Skill {selectedSkill} · {AdjustedPv(selectedSkill)} · SPA {spent}/{points} pts";
            skill.text = selectedSkill.ToString();
            lessSkill.interactable = selectedSkill > 0;
            moreSkill.interactable = selectedSkill < 7;
            shuffleSpa.interactable = rules().Pilots && slot.Definition != null;
            SetCaption(spa, $"Pilot abilities · {abilities.Count}/{maxAbilities}");
            SetCaption(role, "Officer · " + officer);
            SetCaption(command, officer == ArmyOfficer.Commander ? $"Command abilities · {commands.Count}/{allowance}" : "Command abilities");
            spa.interactable = rules().Pilots && slot.Definition != null || abilities.Count > 0;
            command.interactable = officer == ArmyOfficer.Commander && (rules().Commands || commands.Count > 0);
            var assignments = new List<string>();
            if (abilities.Count > 0) assignments.Add(string.Join(", ", abilities.Select(tag => tag.Code)));
            if (commands.Count > 0 && officer == ArmyOfficer.Commander)
                assignments.Add(string.Join(", ", commands.OrderBy(value => value).Select(value => ArmyBuilderView.Readable(value.ToString()))));
            if (catalog.Collection == null) assignments.Add("Modular portrait collection unavailable.");
            training.text = string.Join("\n", assignments);
            if (identityEdit == null) SizeTrainingSummary();
            foreach (var row in layerRows)
            {
                var part = Part(row.Layer);
                bool tint = row.Tab == Tab.Colors;
                row.Current = tint ? part.ColorId : part.VariantId;
                row.Options = tint
                    ? row.Layer.palette.Select(id => (id, catalog.ColorLabel(id) ?? id)).ToArray()
                    : catalog.Choices(row.Layer.id, parts, birthplace).Select(variant => (variant.id, variant.label)).ToArray();
                string caption = row.Options.FirstOrDefault(option => option.Key == row.Current).Label;
                if (row.Layer.id == PortraitCollection.AnimalEars && !PortraitCollection.CanUseAnimalEars(birthplace))
                    caption = row.Current == PortraitCollection.None ? "Canopus birth required" : "Ineligible · choose None";
                else if (row.Current == "cyber_jaw_001")
                    caption = "Legacy jaw plating";
                SetCaption(row.Value, caption ?? "Unavailable");
                row.Value.interactable = row.Options.Length > 0;
                row.Previous.interactable = row.Next.interactable = row.Options.Length > 1;
                if (tint) row.Swatch.color = catalog.Tint(part.ColorId);
            }
            TrackPilot();
        }

        private void RefreshIdentity()
        {
            summaryName.text = name.text.Trim();
            summaryCallsign.text = callsign.text.Trim();
        }

        private void SizeTrainingSummary()
        {
            var rect = training.rectTransform;
            float height = training.text.Length == 0 ? 0 : training.GetPreferredValues(training.text, rect.rect.width, 0).y;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            pages[(int)Tab.Pilot].Content.sizeDelta = new Vector2(0, -rect.anchoredPosition.y + height);
        }

        private string AdjustedPv(int rating) => slot.Definition != null
            ? $"{CombatPointValue.Adjust(slot.Definition.Profile.Pv, rating)} PV" : "PV unavailable";

        private void Put(Button button, float x, float y, float w) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, touch);

        private static HudText Caption(Button button) => button.GetComponentInChildren<HudText>(true);

        private static void SetCaption(Button button, string caption) => Caption(button).text = caption;
    }
}
