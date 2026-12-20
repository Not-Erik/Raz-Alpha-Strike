using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    public sealed class MechPaintCatalog
    {
        public const string FileName = "PaintingChassis";

        [Serializable]
        public sealed class Entry
        {
            public string chassis;
            public string chassisId;
            public string modelPath;
            public string assetId;
            public int textureSize;
            public float spanMm;
            public int objectHexes;
            public string motive;
            internal int Resolution => textureSize > 0 ? textureSize : MechPaintSurface.Size;
            // Prepared artwork uses +Z as forward except for these audited sculpts.
            // The asset chassis ID keeps the same correction across gameplay mappings and the painter.
            internal float VisualYaw => DatabaseOverrides.Yaw(assetId, AutomaticYaw);
            // This FBX path imports STL +Y noses as Unity -Z. Keep the correction on the visual child.
            public float AutomaticYaw => spanMm > 0 ? 180f : chassisId switch
            {
                "anh-1x4-6994a547850c" or "anv-3m-bn-edition-29c48d63eb08" or
                "bkp-prime-4-1-e9e83dba2cc3" or "bl6-knt2-50abf8bcf311" or
                "cda-1a4-bcb93353118f" or "cts-6y-bn-6e8b20a37f1e" or
                "whm-iic1-4-6d0119478b08" => 180f,
                _ => 0f
            };
            public string AssetFolder => modelPath.Substring(0, modelPath.LastIndexOf('/'));
            public float FitVehicleScale(Vector3 size)
            {
                float scale = spanMm * MechGameplayVisuals.UnityPerMm / Mathf.Max(size.x, size.z);
                if (objectHexes <= 1)
                    scale = Mathf.Min(scale, 2 * StreetTiles.Apothem * .96f / new Vector2(size.x, size.z).magnitude);
                return scale;
            }
            internal string DisplayName => chassis == chassisId &&
                modelPath.StartsWith(MechCelPreview.ResourceRoot + "/Collection/", StringComparison.Ordinal)
                ? modelPath[(modelPath.LastIndexOf('/') + 1)..] : chassis;
        }

        public Entry[] entries;

        internal static Entry[] Load()
        {
            string root = MechCelPreview.ResourceRoot;
            var catalog = Resources.Load<TextAsset>($"{root}/{FileName}");
            var entries = catalog != null ? JsonUtility.FromJson<MechPaintCatalog>(catalog.text)?.entries : null;
            // Existing pilot imports can still open before the catalog is first generated.
            entries ??= MechCelPreview.Pilot.Select(pilot =>
            {
                string folder = $"{root}/{pilot.Chassis}";
                string model = $"{folder}/{pilot.Model}";
                return Resources.Load<GameObject>(model) == null ? null : new Entry
                {
                    chassis = pilot.Chassis, chassisId = pilot.Chassis.ToLowerInvariant().Replace(' ', '-'),
                    modelPath = model, assetId = Resources.Load<TextAsset>($"{folder}/PaintAssetId")?.text.Trim()
                };
            }).ToArray();
            return entries.Where(item => item != null).OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.modelPath, StringComparer.Ordinal).ToArray();
        }
    }

    internal sealed class MechChassisPicker
    {
        private readonly RectTransform overlay;
        private readonly RectTransform content;
        private readonly TMP_InputField search;
        private readonly HudText empty;
        private readonly ScrollRect scroll;
        private readonly (MechPaintCatalog.Entry Entry, RectTransform Row)[] rows;
        internal bool IsOpen => overlay.gameObject.activeSelf;

        internal MechChassisPicker(Transform parent, MechPaintCatalog.Entry[] entries, Action<int> select)
        {
            overlay = HudWidgets.Rect(parent, "Chassis selection");
            HudWidgets.Fill(overlay);
            HudWidgets.Surface(overlay, new Color(0, 0, 0, .58f));
            var window = HudWidgets.Rect(overlay, "Chassis window");
            HudWidgets.Anchor(window, .5f, .5f);
            window.sizeDelta = new Vector2(378, 446);
            HudWidgets.Surface(window, HudWidgets.Graphite);
            var title = HudWidgets.Label(window, "Chassis title", "Change miniature", 22);
            HudWidgets.Place(title.rectTransform, 16, 12, 264, 32);
            var close = HudWidgets.Button(window, "Close chassis selection", "Close", Close);
            HudWidgets.Place((RectTransform)close.transform, 290, 14, 72, 29);
            search = HudWidgets.Input(window, "Search chassis", "Search chassis or model", Filter);
            HudWidgets.Place((RectTransform)search.transform, 16, 55, 346, 36);
            var list = HudWidgets.Scroll(window, "Chassis results", out content);
            HudWidgets.Place(list, 16, 103, 346, 327);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0, 1);
            scroll = list.GetComponent<ScrollRect>();
            empty = HudWidgets.Label(list, "No chassis", "No matching chassis", 15, HudWidgets.Secondary);
            HudWidgets.Place(empty.rectTransform, 8, 4, 320, 30);
            rows = new (MechPaintCatalog.Entry, RectTransform)[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                int index = i;
                var entry = entries[i];
                var button = HudWidgets.Button(content, entry.DisplayName, entry.DisplayName, () =>
                {
                    Close();
                    select(index);
                });
                rows[i] = (entry, (RectTransform)button.transform);
            }
            Close();
        }

        internal void Open()
        {
            overlay.gameObject.SetActive(true);
            search.SetTextWithoutNotify("");
            Filter("");
            search.Select();
            search.ActivateInputField();
        }

        internal void Close()
        {
            search.DeactivateInputField();
            overlay.gameObject.SetActive(false);
        }

        private void Filter(string text)
        {
            string query = text.Trim();
            int matches = 0;
            foreach (var (entry, row) in rows)
            {
                bool match = entry.chassis.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    entry.modelPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                row.gameObject.SetActive(match);
                if (match) HudWidgets.Place(row, 0, 32 * matches++, 346, 29);
            }
            content.sizeDelta = new Vector2(0, 32 * matches);
            content.anchoredPosition = Vector2.zero;
            scroll.StopMovement();
            empty.gameObject.SetActive(matches == 0);
        }
    }
}
