using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyRandomForceView
    {
        private static readonly (string Key, string Label)[] Types =
        {
            ("BattleMech", "BattleMech"), ("IndustrialMech", "IndustrialMech"), ("CombatVehicle", "Combat vehicles"),
            ("SupportVehicle", "Support vehicles"), ("Vtol", "VTOL"), ("BattleArmor", "Battle armor")
        };

        private readonly RectTransform root, panel, header;
        private readonly HudText title, summary;
        private readonly TMP_InputField target, count, skill;
        private readonly TMP_InputField[] weights = new TMP_InputField[5];
        private readonly Button[] types = new Button[Types.Length];
        private readonly bool[] selected = new bool[Types.Length];
        private readonly Button randomPilots, training, preview, apply, cancel;
        private readonly BrowserList list;
        private ArmySlot[] roster;
        private ArmyDraft draft;
        private Func<ArmySetupRules> rules;
        private Action<ArmySlot[]> commit;
        private Action<ArmyDraft.RandomSettings> remember;
        private bool pilots, spas, confirmReplace;

        internal bool IsOpen => root.gameObject.activeSelf;

        internal ArmyRandomForceView(Transform parent)
        {
            root = HudWidgets.Rect(parent, "Random force overlay");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(0, 0, 0, .65f));
            panel = HudWidgets.Rect(root, "Random force");
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            header = HudWidgets.Rect(panel, "Random force title bar");
            HudWidgets.Surface(header, HudWidgets.Title);
            title = HudWidgets.Label(header, "Random force title", "", 20);
            target = Field("PV target");
            count = Field("Unit count");
            skill = Field("Pilot skill");
            for (int i = 0; i < weights.Length; i++) weights[i] = Field(i == 4 ? "Size 5+" : "Size " + (i + 1));
            for (int i = 0; i < Types.Length; i++)
            {
                int choice = i;
                types[i] = HudWidgets.Button(panel, Types[i].Key + " type", Types[i].Label, () =>
                {
                    selected[choice] = !selected[choice];
                    Accent(types[choice], selected[choice]);
                    Invalidate();
                });
            }
            randomPilots = HudWidgets.Button(panel, "Randomize force pilots", "", () => { pilots = !pilots; Invalidate(); });
            training = HudWidgets.Button(panel, "Randomize force SPAs", "", () => { spas = !spas; Invalidate(); });
            preview = HudWidgets.Button(panel, "Preview random force", "Generate preview", Generate, HudWidgets.Amber);
            apply = HudWidgets.Button(panel, "Apply random force", "Use force", Apply);
            cancel = HudWidgets.Button(panel, "Cancel random force", "Cancel", Back);
            summary = HudWidgets.Label(panel, "Random force summary", "", 15);
            summary.richText = false;
            list = new BrowserList(panel, "Generated units", Describe, _ => { });
            root.gameObject.SetActive(false);
        }

        private TMP_InputField Field(string label)
        {
            var row = HudWidgets.Rect(panel, label + " field");
            var text = HudWidgets.Label(row, label + " label", label, 14);
            HudWidgets.Fill(text.rectTransform, 4);
            text.rectTransform.anchorMax = new Vector2(.63f, 1);
            var input = HudWidgets.Input(row, label, "", _ => Invalidate());
            input.characterLimit = 7;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            var rect = (RectTransform)input.transform;
            HudWidgets.Fill(rect, 2);
            rect.anchorMin = new Vector2(.63f, 0);
            return input;
        }

        internal static ArmyDraft.RandomSettings DefaultSettings(ArmyDraft draft) =>
            new(draft.Budget ?? 200, draft.Slots.Count > 0 ? draft.Slots.Count : 4, 4,
                new[] { Types[0].Key }, new[] { 1, 1, 1, 1, 0 }, true, false);

        internal void Open(string side, ArmyDraft source, Func<ArmySetupRules> options, ArmyDraft.RandomSettings settings,
            Action<ArmyDraft.RandomSettings> remember, Action<ArmySlot[]> accepted, float width, float height, float touch)
        {
            draft = source;
            rules = options;
            commit = accepted;
            this.remember = remember;
            pilots = settings.Pilots;
            spas = settings.Training;
            title.text = "Random force · " + side;
            target.SetTextWithoutNotify(settings.Target.ToString());
            count.SetTextWithoutNotify(settings.Count.ToString());
            skill.SetTextWithoutNotify(settings.Skill.ToString());
            for (int i = 0; i < weights.Length; i++) weights[i].SetTextWithoutNotify(settings.SizeWeights[i].ToString());
            for (int i = 0; i < types.Length; i++)
            {
                selected[i] = settings.Classes.Contains(Types[i].Key);
                Accent(types[i], selected[i]);
            }
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Layout(width, height, touch);
            Invalidate();
        }

        internal void Layout(float width, float height, float touch)
        {
            if (!IsOpen) return;
            float w = Mathf.Min(625, width - 24), h = Mathf.Min(560, height - 24), row = Mathf.Clamp(touch, 30, 40);
            HudWidgets.Place(panel, (width - w) / 2, (height - h) / 2, w, h);
            HudWidgets.Place(header, 0, 0, w, row + 7);
            HudWidgets.Place(title.rectTransform, 8, 0, w - 16, row + 7);
            float y = row + 12, inner = w - 16, space = row + 5;
            PlaceRow(new[] { target.transform.parent, count.transform.parent, skill.transform.parent }, y);
            y += space;
            PlaceRow(types.Take(3).Select(button => button.transform).ToArray(), y);
            y += space;
            PlaceRow(types.Skip(3).Select(button => button.transform).ToArray(), y);
            y += space;
            PlaceRow(weights.Select(weight => weight.transform.parent).ToArray(), y);
            y += space;
            PlaceRow(new[] { randomPilots.transform, training.transform, preview.transform }, y);
            y += space;
            HudWidgets.Place(summary.rectTransform, 8, y, inner, 42);
            y += 45;
            HudWidgets.Place(list.Root, 8, y, inner, Mathf.Max(row, h - y - row - 12));
            HudWidgets.Place((RectTransform)apply.transform, w - 267, h - row - 6, 164, row);
            HudWidgets.Place((RectTransform)cancel.transform, w - 97, h - row - 6, 89, row);
            list.Refresh();

            void PlaceRow(Transform[] controls, float top)
            {
                float cell = (inner - 4 * (controls.Length - 1)) / controls.Length;
                for (int index = 0; index < controls.Length; index++)
                    HudWidgets.Place((RectTransform)controls[index], 8 + index * (cell + 4), top, cell, row);
            }
        }

        internal void Back()
        {
            if (confirmReplace) ShowPreview();
            else Close();
        }

        internal void Close()
        {
            root.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            roster = null;
        }

        private void Invalidate()
        {
            if (!IsOpen) return;
            roster = null;
            confirmReplace = false;
            list.SetCount(0, true);
            apply.interactable = false;
            SetCaption(apply, "Use force");
            SetCaption(randomPilots, pilots ? "Random pilots · On" : "Random pilots · Off");
            SetCaption(training, spas ? "Optional SPAs · On" : "Optional SPAs · Off");
            training.interactable = rules().Pilots;
            summary.text = "Size weights 1–5+ · 0 excludes a size. Generate to preview.";
        }

        private void Generate()
        {
            Invalidate();
            var sizes = new int[weights.Length];
            if (!int.TryParse(target.text, out int cap) || !int.TryParse(count.text, out int units) ||
                !int.TryParse(skill.text, out int rating))
            {
                summary.text = "Enter a PV target, unit count and pilot skill.";
                return;
            }
            for (int i = 0; i < sizes.Length; i++)
                if (!int.TryParse(weights[i].text, out sizes[i]) || sizes[i] is < 0 or > 100)
                {
                    summary.text = "Enter size weights from 0 to 100.";
                    return;
                }
            var classes = Types.Where((_, i) => selected[i]).Select(type => type.Key).ToArray();
            var settings = new ArmyDraft.RandomSettings(cap, units, rating, classes, sizes, pilots, spas);
            var error = draft.Generate(settings, rules(), PilotRandomizer.CreateRandom(), out roster);
            if (error != null) { summary.text = error; return; }
            remember(settings);
            list.SetCount(roster.Length, true);
            ShowPreview();
        }

        private void ShowPreview()
        {
            confirmReplace = false;
            SetCaption(apply, "Use force");
            apply.interactable = roster != null;
            if (roster != null) summary.text = $"{roster.Length} units · {roster.Sum(unit => unit.Pv.GetValueOrDefault())} PV";
        }

        private void Apply()
        {
            if (roster == null) return;
            if (draft.Slots.Count > 0 && !confirmReplace)
            {
                confirmReplace = true;
                summary.text = $"Replace all {draft.Slots.Count} units in this force with the preview?";
                SetCaption(apply, "Confirm replacement");
                return;
            }
            var result = roster;
            Close();
            commit(result);
        }

        private (string, Color, bool) Describe(int index)
        {
            var slot = roster[index];
            string crew = slot.Pilot.DisplayName;
            return ($"{slot.DisplayName} · {slot.Pv} PV · SK {slot.Skill}" +
                (string.IsNullOrEmpty(crew) ? "" : " · " + crew) +
                (slot.Training.Count == 0 ? "" : " · " + string.Join(", ", slot.Training.Select(tag => tag.Code))), HudWidgets.Ink, false);
        }

        private static void SetCaption(Button button, string value) => button.GetComponentInChildren<HudText>().text = value;
        private static void Accent(Button button, bool value) => button.targetGraphic.color = value ? HudWidgets.Title : HudWidgets.Background;
    }
}
