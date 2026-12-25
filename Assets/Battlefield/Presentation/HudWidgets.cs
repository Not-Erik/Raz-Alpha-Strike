using TMPro;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class HudAudioPointer : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public void OnPointerEnter(PointerEventData data)
        {
            if (TryGetComponent<Button>(out var button) && button.IsInteractable()) TacticalAudio.Ui("hover");
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && TryGetComponent<Button>(out var button) && !button.IsInteractable())
                TacticalAudio.Ui("error");
        }
    }

    internal static class HudWidgets
    {
        internal static readonly Color Amber = new Color32(0xD4, 0xA3, 0x4F, 255);
        internal static readonly Color Title = new Color32(0x63, 0x59, 0x3D, 255);
        internal static readonly Color Graphite = new Color32(0x30, 0x32, 0x37, 255);
        internal static readonly Color Background = new Color32(0x20, 0x21, 0x24, 255);
        internal static readonly Color Ink = new Color32(0xEB, 0xE9, 0xE4, 255);
        internal static readonly Color Secondary = new Color32(0x8C, 0x96, 0x9F, 255);
        internal static readonly Color Damage = new Color32(0xCF, 0x64, 0x64, 255);

        internal static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, 0, 1);
            return rect;
        }

        internal static void Anchor(RectTransform rect, float x, float y) =>
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(x, y);

        internal static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static void Fill(RectTransform rect, float padding = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * padding;
            rect.offsetMax = -Vector2.one * padding;
        }

        internal static Image Surface(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        internal static HudText Label(Transform parent, string name, string value, int size = 16, Color? color = null)
        {
            var text = Rect(parent, name).gameObject.AddComponent<HudText>();
            text.Initialize();
            text.fontSize = size;
            text.color = color ?? Ink;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        internal static Button Button(Transform parent, string name, string caption, Action action,
            Color? color = null, bool label = true)
        {
            var rect = Rect(parent, name);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = Surface(rect, Background);
            var palette = button.colors;
            palette.highlightedColor = new Color(1.23f, 1.23f, 1.23f);
            palette.pressedColor = new Color(0.72f, 0.72f, 0.72f);
            palette.colorMultiplier = 1.2f;
            button.colors = palette;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            if (label)
            {
                var text = Label(rect, "Caption", caption, 15, color);
                text.alignment = TextAlignmentOptions.Midline;
                Fill(text.rectTransform, 2);
            }
            button.onClick.AddListener(() =>
            {
                TacticalAudio.Ui(name.Contains("Cancel", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Return", StringComparison.OrdinalIgnoreCase) ? "cancel" :
                    name.Contains("Confirm", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Apply", StringComparison.OrdinalIgnoreCase) ? "confirm" : "select");
                action();
            });
            rect.gameObject.AddComponent<HudAudioPointer>();
            return button;
        }

        internal static TMP_InputField Input(RectTransform parent, string name, string hint, Action<string> changed = null)
        {
            var rect = Rect(parent, name);
            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = Surface(rect, Background);
            var viewport = Rect(rect, "Input viewport");
            Fill(viewport);
            viewport.offsetMin = new Vector2(8, 2);
            viewport.offsetMax = new Vector2(-8, -2);
            viewport.gameObject.AddComponent<RectMask2D>();
            var value = Label(viewport, "Value", "", 16);
            value.richText = false;
            Fill(value.rectTransform);
            var placeholder = Label(viewport, "Placeholder", hint, 15, Secondary);
            placeholder.textWrappingMode = TextWrappingModes.NoWrap;
            placeholder.overflowMode = TextOverflowModes.Ellipsis;
            Fill(placeholder.rectTransform);
            input.textViewport = viewport;
            input.textComponent = value;
            input.placeholder = placeholder;
            input.richText = false;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 96;
            if (changed != null) input.onValueChanged.AddListener(value => changed(value));
            return input;
        }

        internal static RawImage Lucide(Transform parent, string name)
        {
            var rect = Rect(parent, "Icon");
            Anchor(rect, 0.5f, 0.5f);
            rect.sizeDelta = new Vector2(22, 22);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("Lucide/" + name);
            image.raycastTarget = false;
            return image;
        }

        internal static RectTransform Scroll(RectTransform parent, string name, out RectTransform content)
        {
            var rect = Rect(parent, name);
            var scroll = rect.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 35;
            var viewport = Rect(rect, "Viewport");
            Fill(viewport);
            Surface(viewport, new Color(0, 0, 0, 0));
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Rect(viewport, "Content");
            content.anchorMax = Vector2.one;
            content.sizeDelta = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = content;
            return rect;
        }
    }

    internal sealed class HudHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private string explanation;
        private bool hovered;
        internal string Explanation
        {
            get => explanation;
            set
            {
                if (explanation == value) return;
                explanation = value;
                if (hovered) Show?.Invoke(explanation);
            }
        }
        internal Action<string> Show { get; set; }
        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            Show?.Invoke(explanation);
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            Show?.Invoke(null);
        }
        private void OnDisable() => hovered = false;
    }
}
