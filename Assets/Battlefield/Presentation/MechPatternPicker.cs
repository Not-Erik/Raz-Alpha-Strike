using System;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MechPatternPicker
    {
        private const int PageSize = 6;
        private static readonly string[] Slots = { "Primary", "Secondary", "Tertiary" };
        private readonly RectTransform overlay;
        private readonly TMP_InputField search;
        private readonly TMP_InputField[] numbers = new TMP_InputField[4];
        private readonly Button[] links = new Button[MechPattern.Count];
        private readonly Button[] tiles = new Button[PageSize];
        private readonly RawImage[] images = new RawImage[PageSize];
        private readonly string[] displayed = new string[PageSize];
        private readonly HudText status, heading, pages;
        private readonly Button previous, next, credits;
        private readonly Func<MechRegionDocument> document;
        private readonly Action<Func<bool>, string> edit;
        private readonly MechPatternLibrary library = MechPatternLibrary.Local;
        private string[] filtered = Array.Empty<string>();
        private int slot, page;
        internal bool IsOpen => overlay.gameObject.activeSelf;

        internal MechPatternPicker(Transform canvas, Func<MechRegionDocument> document, Action<Func<bool>, string> edit)
        {
            this.document = document;
            this.edit = edit;
            overlay = HudWidgets.Rect(canvas, "Pattern overlay");
            HudWidgets.Fill(overlay);
            HudWidgets.Surface(overlay, new Color(0, 0, 0, .26f));
            var window = HudWidgets.Rect(overlay, "Armor pattern picker");
            HudWidgets.Place(window, 20, 105, 361, 360);
            HudWidgets.Surface(window, HudWidgets.Graphite);
            var title = HudWidgets.Rect(window, "Pattern header");
            HudWidgets.Place(title, 0, 0, 361, 36);
            HudWidgets.Surface(title, HudWidgets.Title);
            heading = Label(title, "Armor pattern", 9, 4, 272, 28);
            MakeButton(title, "Close Patterns", "Close", 282, 5, 70, 26, Close);
            search = HudWidgets.Input(window, "Search patterns", "Search names or factions", Filter);
            Fit(search);
            HudWidgets.Place((RectTransform)search.transform, 9, 43, 343, 27);

            for (int i = 0; i < PageSize; i++)
            {
                int index = i;
                int x = 9 + i % 3 * 116, y = 78 + i / 3 * 68;
                var tile = MakeButton(window, $"Pattern swatch {i + 1}", "", x, y, 111, 64,
                    () => Choose(displayed[index]));
                tiles[i] = tile;
                var caption = tile.GetComponentInChildren<HudText>();
                HudWidgets.Anchor(caption.rectTransform, 0, 1);
                HudWidgets.Place(caption.rectTransform, 3, 42, 105, 20);
                caption.fontSize = 11;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
                caption.overflowMode = TextOverflowModes.Ellipsis;
                var rect = HudWidgets.Rect(tile.transform, "Pattern preview");
                HudWidgets.Place(rect, 4, 3, 103, 38);
                images[i] = rect.gameObject.AddComponent<RawImage>();
                images[i].raycastTarget = false;
            }
            previous = MakeButton(window, "Previous pattern page", "<", 9, 215, 32, 24, () => { page--; ShowPage(); });
            next = MakeButton(window, "Next pattern page", ">", 44, 215, 32, 24, () => { page++; ShowPage(); });
            pages = Label(window, "", 82, 215, 112, 24);
            MakeButton(window, "Solid pattern", "Solid / None", 196, 215, 91, 24, () => Choose(null));
            credits = MakeButton(window, "Pattern attribution", "Credits", 291, 215, 61, 24, () =>
                Application.OpenURL(new Uri(CreditPath).AbsoluteUri));

            string[] labels = { "Scale", "Angle °", "Offset X", "Offset Y" };
            for (int i = 0; i < numbers.Length; i++)
            {
                int index = i;
                int x = 9 + i * 87;
                Label(window, labels[i], x, 245, 82, 19);
                var field = HudWidgets.Input(window, "Pattern " + labels[i], labels[i]);
                Fit(field);
                HudWidgets.Place((RectTransform)field.transform, x, 267, 81, 25);
                field.characterLimit = 9;
                field.onEndEdit.AddListener(text => SetNumber(index, text));
                numbers[i] = field;
            }
            for (int i = 0; i < links.Length; i++)
            {
                int index = i;
                links[i] = MakeButton(window, "Link pattern " + Slots[i], "", 9 + i * 115, 297, 112, 25, () =>
                {
                    if (!IsOpen) return;
                    edit(() => document().TogglePatternLink(slot, index), "Armor pattern links updated.");
                    Refresh();
                });
            }
            status = Label(window, "", 9, 328, 343, 24);
            Close();
        }

        private static string CreditPath => Path.Combine(MechPatternLibrary.Root, MechPatternLibrary.Collection, "ATTRIBUTION.txt");

        internal void Open(int value)
        {
            slot = value;
            search.SetTextWithoutNotify("");
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
            credits.interactable = File.Exists(CreditPath);
            Filter("");
            Refresh();
        }

        internal void Close()
        {
            if (!IsOpen) return;
            foreach (var input in numbers)
                if (input != null && input.isFocused) input.DeactivateInputField();
            search.DeactivateInputField();
            overlay.gameObject.SetActive(false);
            ClearTiles();
        }

        internal void Refresh()
        {
            if (!IsOpen) return;
            var settings = document().Patterns;
            var current = settings[slot];
            heading.text = Slots[slot] + " pattern";
            float[] values = { current.Scale, current.rotation, current.x, current.y };
            for (int i = 0; i < numbers.Length; i++)
            {
                if (!numbers[i].isFocused) numbers[i].SetTextWithoutNotify(values[i].ToString("0.###", CultureInfo.InvariantCulture));
                numbers[i].interactable = current.id != null;
            }
            for (int i = 0; i < links.Length; i++)
            {
                bool pair = current.linked && settings[i].linked;
                links[i].interactable = i != slot;
                var caption = links[i].GetComponentInChildren<HudText>();
                caption.text = i == slot ? Slots[i] : (pair ? "Unlink " : "Link ") + Slots[i];
                caption.color = pair ? HudWidgets.Amber : HudWidgets.Ink;
            }
            status.text = current.id == null && library.Entries.Count == 0 ? "Local pattern library is empty." :
                MechPatternLibrary.Name(current.id) + (current.id != null && !library.Entries.Contains(current.id) ? "  ·  missing locally" : "");
            for (int i = 0; i < tiles.Length; i++)
                tiles[i].GetComponentInChildren<HudText>().color =
                    displayed[i] != null && displayed[i] == current.id ? HudWidgets.Amber : HudWidgets.Ink;
        }

        private void Filter(string query)
        {
            filtered = library.Entries.Where(id => id.Substring(MechPatternLibrary.Collection.Length + 1)
                .IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            page = 0;
            ShowPage();
        }

        private void ShowPage()
        {
            ClearTiles();
            int start = page * PageSize;
            for (int i = 0; i < tiles.Length; i++)
            {
                string id = start + i < filtered.Length ? filtered[start + i] : null;
                tiles[i].gameObject.SetActive(id != null);
                if (id == null) continue;
                displayed[i] = id;
                images[i].texture = library.Acquire(id);
                if (images[i].texture == null) displayed[i] = null;
                else
                {
                    int width = Mathf.Min(103, Mathf.RoundToInt(38f * images[i].texture.width / images[i].texture.height));
                    HudWidgets.Place(images[i].rectTransform, (111 - width) / 2f, 3, width, 38);
                }
                tiles[i].interactable = images[i].texture != null;
                tiles[i].GetComponentInChildren<HudText>().text = MechPatternLibrary.Name(id);
            }
            previous.interactable = page > 0;
            next.interactable = start + PageSize < filtered.Length;
            pages.text = filtered.Length == 0 ? "No results" :
                $"{start + 1}–{Math.Min(start + PageSize, filtered.Length)} / {filtered.Length}";
            Refresh();
        }

        private void ClearTiles()
        {
            for (int i = 0; i < displayed.Length; i++)
            {
                library.Release(displayed[i]);
                displayed[i] = null;
                images[i].texture = null;
            }
        }

        private void Choose(string id)
        {
            var value = document().Patterns[slot];
            value.id = id;
            edit(() => document().SetPattern(slot, value), "Armor pattern updated.");
            Refresh();
        }

        private void SetNumber(int index, string text)
        {
            if (!IsOpen) return;
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) && float.IsFinite(number))
            {
                var value = document().Patterns[slot];
                switch (index)
                {
                    case 0: value.scale = Mathf.Clamp(number, .1f, 20); break;
                    case 1: value.rotation = Mathf.Repeat(number % 360 + 180, 360) - 180; break;
                    case 2: value.x = Mathf.Clamp(number, -1, 1); break;
                    case 3: value.y = Mathf.Clamp(number, -1, 1); break;
                }
                edit(() => document().SetPattern(slot, value), "Armor pattern placement updated.");
            }
            Refresh();
        }

        private static Button MakeButton(Transform parent, string name, string text, int x, int y, int w, int h, Action action)
        {
            var button = HudWidgets.Button(parent, name, text, action);
            HudWidgets.Place((RectTransform)button.transform, x, y, w, h);
            return button;
        }

        private static void Fit(TMP_InputField field)
        {
            field.textViewport.offsetMin = new Vector2(6, 2);
            field.textViewport.offsetMax = new Vector2(-6, -2);
        }

        private static HudText Label(Transform parent, string text, int x, int y, int w, int h)
        {
            var label = HudWidgets.Label(parent, text, text, 13);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            HudWidgets.Place(label.rectTransform, x, y, w, h);
            return label;
        }
    }
}
