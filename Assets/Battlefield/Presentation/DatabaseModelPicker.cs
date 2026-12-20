using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class DatabaseModelPicker
    {
        private readonly RectTransform root;
        private readonly BrowserList list;
        private readonly CatalogModelPreview preview;
        private readonly MechPaintCatalog.Entry[] models = MechPaintCatalog.Load()
            .Where(entry => DatabaseOverrides.ValidAssetId(entry.assetId)).ToArray();
        private readonly TMP_InputField search;
        private readonly HudText caption;
        private MechPaintCatalog.Entry[] results;
        private string selected;
        private Action<string> assign;
        internal bool IsOpen => root.gameObject.activeSelf;

        internal DatabaseModelPicker(RectTransform parent)
        {
            root = HudWidgets.Rect(parent, "Model picker");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(0, 0, 0, .65f));
            var window = HudWidgets.Rect(root, "Model picker window");
            window.anchorMin = new Vector2(.18f, .16f);
            window.anchorMax = new Vector2(.82f, .84f);
            window.offsetMin = window.offsetMax = Vector2.zero;
            HudWidgets.Surface(window, HudWidgets.Graphite);
            var left = Portion(window, "Searchable models", 0, .47f);
            var right = Portion(window, "Selected model", .47f, 1);
            search = HudWidgets.Input(left, "Search models", "Search registered models", Filter);
            Top((RectTransform)search.transform, 6, 36);
            list = new BrowserList(left, "Registered models", i =>
                (results[i].DisplayName, HudWidgets.Ink, results[i].assetId == selected), i => Select(results[i].assetId));
            Stretch(list.Root, 47, 8);
            caption = HudWidgets.Label(right, "Selected model name", "", 18);
            Top(caption.rectTransform, 6, 33);
            var frame = HudWidgets.Rect(right, "Model preview area");
            Stretch(frame, 47, 57);
            var image = HudWidgets.Rect(frame, "Live selected model").gameObject.AddComponent<RawImage>();
            HudWidgets.Fill(image.rectTransform);
            var aspect = image.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectRatio = 1;
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            preview = image.gameObject.AddComponent<CatalogModelPreview>();
            preview.Initialize(image, orbit: true);
            Bottom(right, "Use model", .02f, .34f, () => { if (selected != null) Apply(selected); });
            Bottom(right, "Automatic", .35f, .69f, () => Apply(null));
            Bottom(right, "Cancel", .70f, .98f, Close);
            root.gameObject.SetActive(false);
        }

        internal void Open(string asset, Action<string> choose)
        {
            assign = choose;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            search.SetTextWithoutNotify("");
            Filter("");
            Select(asset);
        }

        internal void Close()
        {
            assign = null;
            preview.Hide();
            root.gameObject.SetActive(false);
        }

        private void Apply(string id)
        {
            var callback = assign;
            Close();
            callback?.Invoke(id);
        }

        private void Filter(string value)
        {
            string query = value.Trim();
            results = models.Where(entry => entry.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                entry.assetId?.Contains(query, StringComparison.OrdinalIgnoreCase) == true).ToArray();
            list.SetCount(results.Length, true);
        }

        private void Select(string id)
        {
            var entry = models.FirstOrDefault(row => row.assetId == id);
            selected = entry?.assetId;
            caption.text = entry == null ? id == null ? "Select a model to preview" : "Assigned model unavailable" :
                $"{entry.DisplayName}  ?  Drag to orbit / Scroll to zoom";
            if (entry == null) preview.Hide();
            else preview.Show("BattleMech", null, assigned: entry.assetId);
            list.Refresh();
        }

        internal static RectTransform Portion(Transform parent, string name, float left, float right)
        {
            var panel = HudWidgets.Rect(parent, name);
            panel.anchorMin = new Vector2(left, 0);
            panel.anchorMax = new Vector2(right, 1);
            panel.offsetMin = new Vector2(4, 4);
            panel.offsetMax = new Vector2(-4, -4);
            return panel;
        }

        internal static void Top(RectTransform control, float y, float height)
        {
            control.anchorMin = new Vector2(0, 1);
            control.anchorMax = Vector2.one;
            control.offsetMin = new Vector2(5, -y - height);
            control.offsetMax = new Vector2(-5, -y);
        }

        internal static void Stretch(RectTransform control, float top, float bottom)
        {
            control.anchorMin = Vector2.zero;
            control.anchorMax = Vector2.one;
            control.offsetMin = new Vector2(5, bottom);
            control.offsetMax = new Vector2(-5, -top);
        }

        internal static Button Bottom(Transform parent, string label, float left, float right, Action action, int y = 6)
        {
            var button = HudWidgets.Button(parent, label, label, action);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(left, 0);
            rect.anchorMax = new Vector2(right, 0);
            rect.offsetMin = new Vector2(2, y);
            rect.offsetMax = new Vector2(-2, y + 34);
            return button;
        }
    }
}
