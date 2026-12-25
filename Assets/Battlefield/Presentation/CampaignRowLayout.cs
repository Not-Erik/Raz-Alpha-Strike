using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    // The user can rescale a window after the rows have been populated. Reflow only on a width change.
    internal sealed class CampaignRowLayout : MonoBehaviour
    {
        private readonly List<(RectTransform Row, HudText Text, float Minimum, float Padding)> rows = new();
        private float width;

        internal static float Fit(RectTransform row, HudText label, float minimum, float padding)
        {
            var parent = (RectTransform)row.parent;
            var layout = parent.GetComponent<CampaignRowLayout>() ?? parent.gameObject.AddComponent<CampaignRowLayout>();
            layout.width = parent.rect.width;
            layout.rows.Add((row, label, minimum, padding));
            return Measure(row, label, minimum, padding, layout.width);
        }

        private static float Measure(RectTransform row, HudText label, float minimum, float padding, float width)
        {
            var rect = label.rectTransform;
            float available = Mathf.Max(1, width + rect.offsetMax.x - rect.offsetMin.x);
            float height = Mathf.Max(minimum, Mathf.Ceil(label.GetPreferredValues(label.text, available, 0).y) + padding);
            row.sizeDelta = new Vector2(0, height);
            return height;
        }

        internal void OnRectTransformDimensionsChange()
        {
            var parent = (RectTransform)transform;
            if (width == parent.rect.width || parent.rect.width <= 0 || rows.Count == 0) return;
            width = parent.rect.width;
            float delta = 0;
            int index = 0;
            foreach (RectTransform row in parent)
            {
                if (!row.gameObject.activeSelf) continue;
                row.anchoredPosition -= new Vector2(0, delta);
                if (index >= rows.Count || rows[index].Row != row) continue;
                var entry = rows[index++];
                float oldHeight = row.rect.height;
                delta += Measure(row, entry.Text, entry.Minimum, entry.Padding, width) - oldHeight;
            }
            parent.sizeDelta += new Vector2(0, delta);
        }

        internal void Clear() => rows.Clear();
    }
}
