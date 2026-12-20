using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPaintPalette
    {
        internal const string CustomColorsKey = "AlphaStrike.MiniaturePaint.CustomColors";
        private const int Columns = 16;
        private const int CustomSlots = Columns * 2;
        internal static readonly Color32[] Presets = BuildPresets();

        private static Color32[] BuildPresets()
        {
            var presets = Array.ConvertAll(
                ("E5E5E5 F9E1D2 F9EFD2 F4F9D2 E5F9D2 D7F9D2 D2F9DC D2F9EA D2F9F9 D2EAF9 D2DCF9 D7D2F9 E5D2F9 F4D2F9 F9D2EF F9D2E1 " +
                 "B8B8B8 EDAA82 EDD282 E0ED82 B8ED82 8FED82 82ED9D 82EDC5 82EDED 82C5ED 829DED 8F82ED B882ED E082ED ED82D2 ED82AA " +
                 "8A8A8A E27432 E2B632 CCE232 8AE232 48E232 32E25E 32E2A0 32E2E2 32A0E2 325EE2 4832E2 8A32E2 CC32E2 E232B6 E23274 " +
                 "5C5C5C A14B17 A17E17 8FA117 5CA117 28A117 17A139 17A16D 17A1A1 176DA1 1739A1 2817A1 5C17A1 8F17A1 A1177E A1174B " +
                 "2E2E2E 50250B 503F0B 48500B 2E500B 14500B 0B501D 0B5037 0B5050 0B3750 0B1D50 140B50 2E0B50 480B50 500B3F 500B25")
                    .Split(' '), value => new Color32(Convert.ToByte(value[..2], 16), Convert.ToByte(value[2..4], 16),
                    Convert.ToByte(value[4..], 16), 255));
            Array.Resize(ref presets, Columns * 8);
            // At HSL saturation 100%, L50, L75 and L25 map to these HSV pairs.
            for (int column = 0; column < Columns; column++)
            {
                float hue = column / (float)Columns;
                presets[80 + column] = column == 0 ? new Color32(128, 128, 128, 255) : Color.HSVToRGB(hue, 1f, 1f);
                presets[96 + column] = column == 0 ? new Color32(191, 191, 191, 255) : Color.HSVToRGB(hue, .5f, 1f);
                presets[112 + column] = column == 0 ? new Color32(64, 64, 64, 255) : Color.HSVToRGB(hue, 1f, .5f);
            }
            return presets;
        }

        private readonly RectTransform overlay;
        private readonly CanvasGroup sidebar;
        private readonly View compact;
        private readonly View expanded;
        private readonly Action<Action, Action> recordEdit;
        private readonly Color32?[] slots = new Color32?[CustomSlots];

        internal Color32 Selected { get; private set; } = new(113, 162, 184, 255);
        internal bool IsOpen => overlay.gameObject.activeSelf;

        internal MechPaintPalette(RectTransform panel, CanvasGroup sidebar, Transform canvas, Action onOpen, Action<Action, Action> recordEdit)
        {
            string[] saved = PlayerPrefs.GetString(CustomColorsKey, "").Split(',');
            for (int i = 0; i < slots.Length && i < saved.Length; i++)
                if (TryHex(saved[i], out var color)) slots[i] = color;

            this.sidebar = sidebar;
            this.recordEdit = recordEdit;
            overlay = HudWidgets.Rect(canvas, "Expanded palette");
            HudWidgets.Fill(overlay);
            HudWidgets.Surface(overlay, new Color(0, 0, 0, .58f));
            var window = HudWidgets.Rect(overlay, "Palette window");
            HudWidgets.Anchor(window, .5f, .5f);
            window.sizeDelta = new Vector2(640, 602);
            HudWidgets.Surface(window, HudWidgets.Graphite);
            Label(window, "Paint palette", 16, 12, 280, 32, 22);
            Button(window, "Close palette", "Close", 536, 13, 88, 28, Close);
            compact = new View(this, panel, false);
            expanded = new View(this, window, true);
            Button(panel, "Expand Palette", "Expand Palette", 10, 282, 145, 24, () =>
            {
                onOpen();
                compact.CancelSlotEdit();
                sidebar.interactable = false;
                overlay.SetAsLastSibling();
                overlay.gameObject.SetActive(true);
            });
            Select(Selected);
            Close();
        }

        internal void Close()
        {
            expanded.CancelSlotEdit();
            expanded.FinishEditing();
            overlay.gameObject.SetActive(false);
            sidebar.interactable = true;
        }

        internal void Select(Color32 color) => Select(color, null);

        private void Select(Color32 color, TMP_InputField editing)
        {
            color.a = 255;
            Selected = color;
            compact.Refresh(editing);
            expanded.Refresh(editing);
        }

        private void Save()
        {
            int index = Array.IndexOf(slots, null);
            if (index >= 0) Store(index, Selected);
            else Message("Slots full. Right-click a slot to replace it.");
        }

        private void Store(int index, Color32? color)
        {
            var previous = slots[index];
            if (Nullable.Equals(previous, color)) return;
            ApplySlot(index, color);
            recordEdit(() => ApplySlot(index, previous), () => ApplySlot(index, color));
        }

        private void ApplySlot(int index, Color32? color)
        {
            slots[index] = color;
            PlayerPrefs.SetString(CustomColorsKey, string.Join(",", Array.ConvertAll(slots,
                value => value.HasValue ? ColorUtility.ToHtmlStringRGB(value.Value) : "")));
            PlayerPrefs.Save();
            compact.CancelSlotEdit();
            expanded.CancelSlotEdit();
            Select(Selected);
            Message(color.HasValue ? $"Color saved in slot {index + 1}." : $"Color removed from slot {index + 1}.");
        }

        private void Message(string text)
        {
            compact.Help.text = text;
            expanded.Help.text = text;
        }

        private static bool TryHex(string value, out Color color)
        {
            string text = value.StartsWith("#", StringComparison.Ordinal) ? value : "#" + value;
            color = default;
            return text.Length == 7 && ColorUtility.TryParseHtmlString(text, out color);
        }

        private sealed class View
        {
            private readonly MechPaintPalette palette;
            private readonly TMP_InputField[] channels = new TMP_InputField[3];
            private readonly Image[] custom = new Image[CustomSlots];
            private readonly RectTransform presetMarker;
            private readonly RectTransform customMarker;
            private readonly RectTransform slotActions;
            private readonly Button delete;
            private readonly Image preview;
            private readonly int pitch;
            private int editSlot;

            internal TMP_InputField Hex { get; }
            internal HudText Help { get; }

            internal View(MechPaintPalette palette, RectTransform root, bool large)
            {
                this.palette = palette;
                pitch = large ? 34 : 18;
                int x = large ? 16 : 10;
                int y = large ? 50 : 78;
                var grid = Grid("Preset colors", x, y, 8);
                for (int i = 0; i < Presets.Length; i++)
                {
                    Color32 color = Presets[i];
                    Swatch(grid, "Palette " + i, i, color, () => palette.Select(color));
                }
                presetMarker = Marker(grid);

                int customY = large ? 347 : 242;
                Label(root, "Custom colors", x, customY - 24, 165, 22);
                grid = Grid("Custom slots", x, customY, 2);
                for (int i = 0; i < custom.Length; i++)
                {
                    int slot = i;
                    var swatch = Swatch(grid, "Custom color " + (i + 1), i, HudWidgets.Background, () =>
                    {
                        CancelSlotEdit();
                        if (palette.slots[slot] is Color32 color) palette.Select(color);
                    });
                    custom[i] = swatch.image;
                    var trigger = swatch.gameObject.AddComponent<EventTrigger>();
                    var rightClick = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                    rightClick.callback.AddListener(data =>
                    {
                        if (((PointerEventData)data).button != PointerEventData.InputButton.Right) return;
                        editSlot = slot;
                        delete.interactable = palette.slots[slot].HasValue;
                        Help.text = $"Custom slot {slot + 1}";
                        slotActions.gameObject.SetActive(true);
                    });
                    trigger.triggers.Add(rightClick);
                }
                customMarker = Marker(grid);

                int controlY = large ? 428 : 0;
                int columnWidth = large ? 130 : 93;
                for (int i = 0; i < channels.Length; i++)
                {
                    int channel = i;
                    string name = "RGB"[i].ToString();
                    int left = x + i * (columnWidth + 8);
                    Label(root, name, left, controlY, 16, 28);
                    var input = channels[i] = ColorInput("Paint " + name, "0–255", left + 20, controlY, columnWidth - 20);
                    input.contentType = TMP_InputField.ContentType.IntegerNumber;
                    // Allow out-of-range numbers to be entered or pasted, then clamp them as a whole.
                    input.characterLimit = 12;
                    input.onValueChanged.AddListener(value => ReadChannel(channel, value, input));
                    input.onEndEdit.AddListener(value => ReadChannel(channel, value, null));
                }
                int hexY = controlY + 35;
                var swatchFrame = HudWidgets.Rect(root, "Selected color");
                HudWidgets.Place(swatchFrame, x + (large ? 196 : 168), hexY, large ? 210 : 127, 30);
                HudWidgets.Surface(swatchFrame, HudWidgets.Background).raycastTarget = false;
                var swatchRect = HudWidgets.Rect(swatchFrame, "Color preview");
                HudWidgets.Fill(swatchRect, 2);
                preview = HudWidgets.Surface(swatchRect, Color.white);
                preview.raycastTarget = false;

                Hex = ColorInput("Paint hex", "#RRGGBB", x, hexY, large ? 188 : 160);
                Hex.characterLimit = 7;
                Hex.onValueChanged.AddListener(value =>
                {
                    if (TryHex(value, out var parsed)) palette.Select(parsed, Hex);
                });
                Hex.onEndEdit.AddListener(value =>
                {
                    if (TryHex(value, out var parsed)) palette.Select(parsed);
                    else
                    {
                        palette.Select(palette.Selected);
                        palette.Message("Use a six-digit RGB hex color.");
                    }
                });

                Button(root, "Save Color", "Save Color", large ? 433 : 162, large ? 432 : 282, large ? 191 : 136,
                    large ? 32 : 24, palette.Save);
                Help = Label(root, "", 14, large ? 541 : 306, large ? 610 : 283, 22, 12);
                slotActions = HudWidgets.Rect(root, "Custom color actions");
                HudWidgets.Place(slotActions, 14, large ? 565 : 306, 250, 25);
                Button(slotActions, "Replace custom color", "Use selected", 0, 0, 92, 23,
                    () => palette.Store(editSlot, palette.Selected));
                delete = Button(slotActions, "Delete custom color", "Delete", 96, 0, 72, 23,
                    () => palette.Store(editSlot, null));
                Button(slotActions, "Cancel custom color", "Cancel", 172, 0, 78, 23, CancelSlotEdit);
                CancelSlotEdit();

                TMP_InputField ColorInput(string name, string hint, int left, int top, int width)
                {
                    var input = HudWidgets.Input(root, name, hint);
                    HudWidgets.Place((RectTransform)input.transform, left, top, width, 30);
                    input.textViewport.offsetMin = new Vector2(6, 3);
                    input.textViewport.offsetMax = new Vector2(-6, -3);
                    input.textComponent.fontSize = 18;
                    input.textComponent.alignment = TextAlignmentOptions.Midline;
                    input.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
                    var placeholder = (TMP_Text)input.placeholder;
                    placeholder.alignment = TextAlignmentOptions.Midline;
                    placeholder.fontSize = 13;
                    return input;
                }

                RectTransform Grid(string name, int left, int top, int rows)
                {
                    var rect = HudWidgets.Rect(root, name);
                    HudWidgets.Place(rect, left, top, Columns * pitch, rows * pitch);
                    return rect;
                }
            }

            internal void CancelSlotEdit()
            {
                slotActions.gameObject.SetActive(false);
                Help.text = "Right-click a custom slot to edit.";
            }

            internal void FinishEditing()
            {
                foreach (var channel in channels) channel.DeactivateInputField();
                Hex.DeactivateInputField();
            }

            private void ReadChannel(int channel, string text, TMP_InputField editing)
            {
                Color32 selected = palette.Selected;
                if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value))
                    selected[channel] = (byte)Math.Clamp(value, 0, 255);
                else if (editing != null)
                    return;
                palette.Select(selected, editing);
            }

            internal void Refresh(TMP_InputField editing)
            {
                Color32 selected = palette.Selected;
                for (int i = 0; i < channels.Length; i++)
                    if (channels[i] != editing)
                        channels[i].SetTextWithoutNotify(selected[i].ToString(CultureInfo.InvariantCulture));
                if (Hex != editing) Hex.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(selected));
                // uGUI receives sRGB vertex colors and handles conversion for the canvas color space.
                preview.color = selected;
                PlaceMarker(presetMarker, Array.IndexOf(Presets, selected));
                int match = -1;
                for (int i = 0; i < custom.Length; i++)
                {
                    custom[i].color = palette.slots[i] is Color32 value ? value : HudWidgets.Background;
                    if (match < 0 && palette.slots[i] is Color32 slot && slot.Equals(selected)) match = i;
                }
                PlaceMarker(customMarker, match);
            }

            private Button Swatch(Transform grid, string name, int index, Color color, Action click)
            {
                var button = HudWidgets.Button(grid, name, "", click, label: false);
                PlaceCell((RectTransform)button.transform, index);
                button.image.color = color;
                button.transition = Selectable.Transition.None;
                return button;
            }

            private RectTransform Marker(Transform parent)
            {
                var marker = HudWidgets.Rect(parent, "Selected swatch");
                int size = pitch - 2;
                Edge(0, 0, size, 1);
                Edge(0, size - 1, size, 1);
                Edge(0, 1, 1, size - 2);
                Edge(size - 1, 1, 1, size - 2);
                return marker;

                void Edge(int x, int y, int width, int height)
                {
                    var edge = HudWidgets.Rect(marker, "Border");
                    HudWidgets.Place(edge, x, y, width, height);
                    HudWidgets.Surface(edge, HudWidgets.Amber).raycastTarget = false;
                }
            }

            private void PlaceMarker(RectTransform marker, int index)
            {
                marker.gameObject.SetActive(index >= 0);
                if (index >= 0) PlaceCell(marker, index);
            }

            private void PlaceCell(RectTransform rect, int index) =>
                HudWidgets.Place(rect, index % Columns * pitch, index / Columns * pitch, pitch - 2, pitch - 2);
        }

        private static Button Button(Transform parent, string name, string label, int x, int y, int width, int height, Action action)
        {
            var button = HudWidgets.Button(parent, name, label, action);
            HudWidgets.Place((RectTransform)button.transform, x, y, width, height);
            button.GetComponentInChildren<HudText>().fontSize = 13;
            return button;
        }

        private static HudText Label(Transform parent, string text, int x, int y, int width, int height, int font = 13)
        {
            var label = HudWidgets.Label(parent, text, text, font);
            HudWidgets.Place(label.rectTransform, x, y, width, height);
            return label;
        }

        internal const int SliderHeight = 18;
        internal const int SliderHandleWidth = 12;
        internal const int SliderHandleHeight = 14;

        internal static Slider Slider(Transform parent, string name, float x, float y, float width, int max, Action<float> update)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Place(rect, x, y, width, SliderHeight);
            HudWidgets.Surface(rect, Color.clear);
            var track = Band(rect, "Track", 6, 0);
            HudWidgets.Surface(track, HudWidgets.Background).raycastTarget = false;
            var fillArea = Band(rect, "Fill area", 6, SliderHandleWidth / 2);
            var fill = HudWidgets.Rect(fillArea, "Fill");
            HudWidgets.Fill(fill);
            HudWidgets.Surface(fill, Color.Lerp(HudWidgets.Title, HudWidgets.Amber, .42f)).raycastTarget = false;
            var travel = Band(rect, "Handle travel", SliderHandleHeight, SliderHandleWidth / 2);
            var handle = HudWidgets.Rect(travel, "Handle");
            handle.pivot = new Vector2(.5f, .5f);
            handle.sizeDelta = new Vector2(SliderHandleWidth, 0);
            var swatch = HudWidgets.Surface(handle, HudWidgets.Amber);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = swatch;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.onValueChanged.AddListener(value => update(value));
            return slider;

            static RectTransform Band(RectTransform parent, string label, float height, float inset)
            {
                var band = HudWidgets.Rect(parent, label);
                band.anchorMin = new Vector2(0, .5f);
                band.anchorMax = new Vector2(1, .5f);
                band.offsetMin = new Vector2(inset, -height / 2);
                band.offsetMax = new Vector2(-inset, height / 2);
                return band;
            }
        }
    }
}
