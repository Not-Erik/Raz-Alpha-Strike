using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class AttackPreviewPanel
    {
        internal const float TopMargin = 10;
        private const float Padding = 8;
        private const float Gap = 4;

        private static readonly Color ProbabilityTint = new Color32(0xA7, 0xC6, 0xA0, 255);
        private static readonly Color Divider = new Color32(0x54, 0x55, 0x58, 255);
        private static readonly (HudIcon Icon, string Hint)[] Modifiers =
        {
            (HudIcon.Skill, "Skill (SK)"), (HudIcon.Combat, "Attacker modifier"),
            (HudIcon.Target, "Target modifier"), (HudIcon.Range, "Range modifier"),
            (HudIcon.Woods, "Woods"), (HudIcon.Cover, "Cover"), (HudIcon.Water, "Water")
        };

        private readonly HudText target, range, dice, chance, damage, notes, overheatValue, modeName;
        private readonly RectTransform header, firstDivider, secondDivider, controls, overheat, mode, confirmation;
        private readonly RectTransform additional, additionalContent;
        private readonly ScrollRect detailsScroll;
        private readonly HudText[] values = new HudText[Modifiers.Length];
        private readonly RectTransform[] cells = new RectTransform[Modifiers.Length];
        private readonly Button decrement, increment, previous, next, modeButton, confirm, cancel, heat, flak, pilot;
        private readonly HudText pilotLabel;
        private readonly Action<string> showHint;

        internal RectTransform Root { get; }
        internal bool Active => Root.gameObject.activeSelf;
        internal float Height => Root.rect.height;

        internal AttackPreviewPanel(RectTransform root, Action<string> hint, Action declare, Action cancelTarget,
            Action<int> changeOverheat, Action<int> cycleMode, Action cycleHeat, Action cycleFlak, Action togglePilot = null)
        {
            Root = root;
            showHint = hint;
            HudWidgets.Anchor(root, 0.5f, 1);
            root.anchoredPosition = new Vector2(0, -TopMargin);

            header = HudWidgets.Rect(root, "Attack title bar");
            HudWidgets.Surface(header, HudWidgets.Title).raycastTarget = false;
            target = Label(header, "Attack target", 15, TextAlignmentOptions.MidlineLeft, "Target model designation");
            range = Label(header, "Attack distance and range", 13, TextAlignmentOptions.MidlineRight, "Distance and range bracket");

            for (int i = 0; i < Modifiers.Length; i++)
            {
                var (icon, explanation) = Modifiers[i];
                var cell = cells[i] = HudWidgets.Rect(root, "Modifier " + icon);
                var graphic = HudIconGraphic.Create(cell, icon, 14);
                graphic.color = HudWidgets.Ink;
                graphic.rectTransform.anchoredPosition = new Vector2(0, 8);
                values[i] = Label(cell, "Value", 14, TextAlignmentOptions.Midline);
                var hitArea = HudWidgets.Surface(cell, Color.clear);
                HudIcons.Hint(hitArea, explanation, showHint);
            }

            firstDivider = Rule(root);
            dice = Label(root, "Required attack roll", 14, TextAlignmentOptions.MidlineLeft, "Required attack roll (TN)");
            chance = Label(root, "Attack probability", 17, TextAlignmentOptions.Midline, "Attack hit probability");
            chance.color = ProbabilityTint;
            damage = Label(root, "Predicted attack damage", 14, TextAlignmentOptions.MidlineRight, "Predicted target damage");
            secondDivider = Rule(root);

            controls = HudWidgets.Rect(root, "Attack controls");
            overheat = HudWidgets.Rect(controls, "Overheat");
            decrement = StatButton(overheat, "Decrease overheat", HudIcon.Minus, () => changeOverheat(-1));
            overheatValue = Label(overheat, "Overheat value", 13, TextAlignmentOptions.Midline, "Overheat selected / available");
            overheatValue.color = HudWidgets.Amber;
            increment = StatButton(overheat, "Increase overheat", HudIcon.Plus, () => changeOverheat(1));

            mode = HudWidgets.Rect(controls, "Firing mode selector");
            previous = IconButton(mode, "Previous firing mode", "chevron-right", Color.white,
                "Previous legal firing mode", () => cycleMode(-1));
            previous.transform.Find("Icon").localRotation = Quaternion.Euler(0, 0, 180);
            modeButton = HudWidgets.Button(mode, "Cycle weapon", "", () => cycleMode(1), label: false);
            modeButton.transition = Selectable.Transition.None;
            modeName = Label(modeButton.transform, "Firing mode", 14, TextAlignmentOptions.Midline);
            HudWidgets.Fill(modeName.rectTransform, 1);
            Hint(modeButton.gameObject, "Firing mode");
            next = IconButton(mode, "Next firing mode", "chevron-right", Color.white,
                "Next legal firing mode", () => cycleMode(1));

            confirmation = HudWidgets.Rect(controls, "Attack confirmation");
            confirm = IconButton(confirmation, "Declare shot", "check", HudWidgets.Amber, "Declare (Space)", declare);
            cancel = IconButton(confirmation, "Cancel target", "x", Color.white, "Cancel target selection", cancelTarget);

            additional = HudWidgets.Scroll(root, "Attack details scroll", out additionalContent);
            detailsScroll = additional.GetComponent<ScrollRect>();
            notes = Label(additionalContent, "Shot details", 13, TextAlignmentOptions.TopLeft);
            notes.textWrappingMode = TextWrappingModes.Normal;
            notes.overflowMode = TextOverflowModes.Overflow;
            heat = AllocationButton("Assign heat rolls", cycleHeat);
            flak = AllocationButton("Assign flak rolls", cycleFlak);
            pilot = AllocationButton("Pilot ability choice", () => togglePilot?.Invoke());
            pilotLabel = pilot.GetComponentInChildren<HudText>();
            pilot.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        internal void SetReadout(string designation, string distance, string roll, string probability,
            string prediction, string details, bool canConfirm, int?[] modifiers, string targetHint = null, string chanceHint = null)
        {
            target.text = designation;
            target.GetComponent<HudHint>().Explanation = designation;
            range.text = distance;
            dice.text = roll;
            chance.text = probability;
            chance.GetComponent<HudHint>().Explanation = chanceHint ?? "Attack hit probability";
            damage.text = prediction;
            damage.GetComponent<HudHint>().Explanation = "Predicted target damage " + prediction;
            for (int i = 0; i < values.Length; i++)
                values[i].text = modifiers?[i] is { } value
                    ? i == 0 ? value.ToString() : value.ToString("+0;-0;0")
                    : "—";
            cells[2].GetComponent<HudHint>().Explanation = targetHint ?? Modifiers[2].Hint;
            if (notes.text != details)
            {
                notes.text = details;
                detailsScroll.verticalNormalizedPosition = 1;
            }
            confirm.interactable = canConfirm;
            Root.gameObject.SetActive(true);
        }

        internal void SetConfirmation(bool allowed) => confirm.interactable = allowed;

        internal void SetOverheat(int value, int maximum)
        {
            overheat.gameObject.SetActive(maximum > 0);
            decrement.interactable = value > 0;
            increment.interactable = value < maximum;
            decrement.GetComponentInChildren<HudIconGraphic>().color = decrement.interactable ? HudWidgets.Ink : HudWidgets.Secondary;
            increment.GetComponentInChildren<HudIconGraphic>().color = increment.interactable ? HudWidgets.Ink : HudWidgets.Secondary;
            overheatValue.text = $"{HudIcons.Mark(HudIcon.Overheat)} {value}/{maximum}";
        }

        internal void SetMode(string label, int legalModes = 0, bool canCycle = false)
        {
            modeName.text = label;
            modeButton.interactable = canCycle;
            modeButton.targetGraphic.color = canCycle ? HudWidgets.Background : Color.clear;
            modeButton.GetComponent<HudHint>().Explanation = canCycle ? $"{label} · Cycle legal firing modes" : label;
            previous.gameObject.SetActive(legalModes > 1);
            next.gameObject.SetActive(legalModes > 1);
        }

        internal void SetAllocations(bool useHeat, int heatRolls, bool useFlak, int flakRolls, bool inferno = false)
        {
            heat.gameObject.SetActive(useHeat);
            flak.gameObject.SetActive(useFlak);
            if (useHeat)
            {
                heat.GetComponentInChildren<HudText>().text = $"{HudIcons.Mark(HudIcon.Heat)} {heatRolls}";
                heat.GetComponent<HudHint>().Explanation = inferno ? "Convert SRM damage to Inferno heat" : "Assign heat rolls";
            }
            if (useFlak) flak.GetComponentInChildren<HudText>().text = $"{HudIcons.Mark(HudIcon.Target)} {flakRolls}";
        }

        internal void SetPilotChoice(string caption, bool selected = false, string tooltip = null)
        {
            pilot.gameObject.SetActive(caption != null);
            if (caption == null) return;
            pilotLabel.text = caption;
            pilotLabel.color = selected ? HudWidgets.Amber : HudWidgets.Ink;
            pilot.GetComponent<HudHint>().Explanation = tooltip;
        }

        internal void Layout(float viewportWidth, float viewportHeight, float menuSize, bool useTouch)
        {
            const float headerHeight = 24, modifierHeight = 36, predictionHeight = 26;
            float buttonSize = useTouch ? menuSize : 24;
            float heatWidth = overheat.gameObject.activeSelf ? 2 * (buttonSize + Gap) + overheatValue.preferredWidth + 4 : 0;
            float confirmationWidth = 2 * buttonSize + Gap;
            float flank = Mathf.Max(heatWidth, confirmationWidth);
            float arrowsWidth = previous.gameObject.activeSelf ? 2 * (buttonSize + Gap) : 0;
            float modeWidth = Mathf.Max(46, Mathf.Ceil(modeName.preferredWidth) + 12) + arrowsWidth;
            float allocationWidth = 2 * buttonSize;
            float allocationArea = (heat.gameObject.activeSelf ? allocationWidth + Gap : 0) +
                (flak.gameObject.activeSelf ? allocationWidth + Gap : 0);
            float pilotWidth = pilot.gameObject.activeSelf ? Mathf.Ceil(pilotLabel.preferredWidth) + 12 : 0;

            float widestModifier = 0;
            foreach (var value in values) widestModifier = Mathf.Max(widestModifier, value.preferredWidth);
            float sidePrediction = Mathf.Max(dice.preferredWidth, damage.preferredWidth);
            float preferred = Mathf.Max(target.preferredWidth + range.preferredWidth + 2 * Gap,
                values.Length * Mathf.Max(24, widestModifier + 2 * Gap),
                chance.preferredWidth + 2 * (sidePrediction + Gap),
                2 * (flank + Gap) + modeWidth, allocationArea + pilotWidth);
            float panelWidth = Mathf.Min(Mathf.Ceil(preferred) + 2 * Padding, viewportWidth - 2 * (menuSize + 16));
            float inner = panelWidth - 2 * Padding;
            modeWidth = Mathf.Min(modeWidth, inner - 2 * (flank + Gap));

            HudWidgets.Place(header, 0, 0, panelWidth, headerHeight);
            float rangeWidth = Mathf.Min(range.preferredWidth + 2, inner * 0.55f);
            HudWidgets.Place(target.rectTransform, Padding, 0, inner - rangeWidth - Gap, headerHeight);
            HudWidgets.Place(range.rectTransform, panelWidth - Padding - rangeWidth, 0, rangeWidth, headerHeight);
            for (int i = 0; i < cells.Length; i++)
            {
                float cellWidth = inner / cells.Length;
                HudWidgets.Place(cells[i], Padding + i * cellWidth, headerHeight + 1, cellWidth, modifierHeight);
                HudWidgets.Place(values[i].rectTransform, 0, 16, cellWidth, 20);
            }

            float y = headerHeight + modifierHeight + 3;
            HudWidgets.Place(firstDivider, Padding, y++, inner, 1);
            float centerWidth = Mathf.Ceil(chance.preferredWidth) + 4;
            float sideWidth = (inner - centerWidth) / 2 - Gap;
            HudWidgets.Place(dice.rectTransform, Padding, y, sideWidth, predictionHeight);
            HudWidgets.Place(chance.rectTransform, (panelWidth - centerWidth) / 2, y, centerWidth, predictionHeight);
            HudWidgets.Place(damage.rectTransform, panelWidth - Padding - sideWidth, y, sideWidth, predictionHeight);
            y += predictionHeight;
            HudWidgets.Place(secondDivider, Padding, y++, inner, 1);

            y += Gap;
            HudWidgets.Place(controls, Padding, y, inner, buttonSize);
            if (overheat.gameObject.activeSelf)
            {
                HudWidgets.Place(overheat, 0, 0, heatWidth, buttonSize);
                Place(decrement, 0, buttonSize);
                HudWidgets.Place(overheatValue.rectTransform, buttonSize + Gap, 0, heatWidth - 2 * (buttonSize + Gap), buttonSize);
                Place(increment, heatWidth - buttonSize, buttonSize);
            }
            HudWidgets.Place(mode, (inner - modeWidth) / 2, 0, modeWidth, buttonSize);
            Place(previous, 0, buttonSize);
            Place(next, modeWidth - buttonSize, buttonSize);
            HudWidgets.Place((RectTransform)modeButton.transform, arrowsWidth / 2, 0, modeWidth - arrowsWidth, buttonSize);
            HudWidgets.Place(confirmation, inner - confirmationWidth, 0, confirmationWidth, buttonSize);
            Place(confirm, 0, buttonSize);
            Place(cancel, buttonSize + Gap, buttonSize);

            y += buttonSize + Gap;
            bool hasNotes = notes.text.Length > 0;
            bool hasAllocation = allocationArea > 0 || pilotWidth > 0;
            additional.gameObject.SetActive(hasNotes || hasAllocation);
            if (additional.gameObject.activeSelf)
            {
                HudWidgets.Place(notes.rectTransform, 0, 0, inner, 0);
                float noteHeight = hasNotes ? Mathf.Ceil(notes.preferredHeight) + 3 : 0;
                HudWidgets.Place(notes.rectTransform, 0, 0, inner, noteHeight);
                bool separatePilot = pilotWidth > 0 && allocationArea > 0 && allocationArea + pilotWidth > inner;
                float allocationHeight = hasAllocation ? buttonSize + Gap : 0;
                float detailHeight = noteHeight + allocationHeight + (separatePilot ? allocationHeight : 0);
                HudWidgets.Place((RectTransform)heat.transform, 0, noteHeight, allocationWidth, buttonSize);
                HudWidgets.Place((RectTransform)flak.transform, heat.gameObject.activeSelf ? allocationWidth + Gap : 0,
                    noteHeight, allocationWidth, buttonSize);
                if (pilotWidth > 0)
                    HudWidgets.Place((RectTransform)pilot.transform, separatePilot ? 0 : allocationArea,
                        noteHeight + (separatePilot ? allocationHeight : 0), Mathf.Min(inner, pilotWidth), buttonSize);
                additionalContent.sizeDelta = new Vector2(0, detailHeight);
                float visible = Mathf.Min(detailHeight, Mathf.Max(buttonSize, viewportHeight * 0.5f - y - TopMargin));
                detailsScroll.vertical = detailHeight > visible;
                HudWidgets.Place(additional, Padding, y, inner, visible);
                y += visible;
            }
            Root.sizeDelta = new Vector2(panelWidth, y);
        }

        private static void Place(Button button, float x, float size) =>
            HudWidgets.Place((RectTransform)button.transform, x, 0, size, size);

        private static RectTransform Rule(Transform parent)
        {
            var line = HudWidgets.Rect(parent, "Separator");
            HudWidgets.Surface(line, Divider).raycastTarget = false;
            return line;
        }

        private HudText Label(Transform parent, string name, int size, TextAlignmentOptions alignment, string tooltip = null)
        {
            var label = HudWidgets.Label(parent, name, "", size);
            label.alignment = alignment;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            if (tooltip != null)
            {
                label.raycastTarget = true;
                Hint(label.gameObject, tooltip);
            }
            return label;
        }

        private void Hint(GameObject obj, string explanation)
        {
            var hint = obj.AddComponent<HudHint>();
            hint.Explanation = explanation;
            hint.Show = showHint;
        }

        private Button IconButton(Transform parent, string name, string icon, Color color, string tooltip, Action click)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            var image = HudWidgets.Lucide(button.transform, icon);
            image.rectTransform.sizeDelta = Vector2.one * 16;
            image.color = color;
            Hint(button.gameObject, tooltip);
            return button;
        }

        private Button StatButton(Transform parent, string name, HudIcon icon, Action click)
        {
            var button = HudWidgets.Button(parent, name, "", click, label: false);
            HudIconGraphic.Create(button.transform, icon, 14).color = HudWidgets.Ink;
            Hint(button.gameObject, name);
            return button;
        }

        private Button AllocationButton(string name, Action click)
        {
            var button = HudWidgets.Button(additionalContent, name, "", click, label: false);
            var label = Label(button.transform, "Value", 13, TextAlignmentOptions.Midline);
            HudWidgets.Fill(label.rectTransform, 2);
            Hint(button.gameObject, name);
            return button;
        }
    }
}
