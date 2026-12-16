using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class TacticalUnitCard
    {
        private readonly RectTransform root, body, content, abilities, abilityContent;
        private readonly Text title, stats, armorText, structureText, heatText;
        private readonly Button info;
        private readonly SegmentTrack armor, structure;
        private readonly Image[] heatStages = new Image[4];
        private readonly Button[] criticalButtons = new Button[4];
        private readonly CriticalIcon[] criticalIcons = new CriticalIcon[4];
        private readonly Text[] criticalCounts = new Text[4];
        private readonly List<(RectTransform Rect, float Width, bool Button)> tags = new();
        private readonly Color[] heatColors =
        {
            new Color32(0xE9,0xA1,0x47,255), new Color32(0xE6,0x7B,0x43,255),
            new Color32(0xD5,0x59,0x41,255), new Color32(0xC2,0x37,0x39,255)
        };
        private readonly Action<string> showHint, showExplanation;

        internal RectTransform Root => root;
        internal UnitState State { get; private set; }

        internal TacticalUnitCard(Transform parent, Action openInfo, Action<string> showHint, Action<string> showExplanation)
        {
            this.showHint = showHint;
            this.showExplanation = showExplanation;
            root = HudWidgets.Rect(parent, "Selected unit");
            HudWidgets.Anchor(root, 0, 0);
            HudWidgets.Surface(root, HudWidgets.Graphite);
            title = HudWidgets.Label(root, "Unit identity", "", 17, HudWidgets.Amber);
            info = HudWidgets.Button(root, "Information", "Info", openInfo, HudWidgets.Amber);
            body = HudWidgets.Scroll(root, "Unit stats scroll", out content);
            stats = HudWidgets.Label(content, "Unit statistics", "", 15);
            armorText = HudWidgets.Label(content, "Armor counter", "", 14);
            structureText = HudWidgets.Label(content, "Structure counter", "", 14, HudWidgets.Amber);
            armor = Track("Armor segments");
            structure = Track("Structure segments");
            heatText = HudWidgets.Label(content, "Heat counter", "", 14);
            for (int index = 0; index < heatStages.Length; index++)
            {
                var stage = HudWidgets.Rect(content, $"Heat stage {index + 1}");
                heatStages[index] = HudWidgets.Surface(stage, HudWidgets.Background);
                var number = HudWidgets.Label(stage, "Stage", index == 3 ? "S" : (index + 1).ToString(), 13);
                number.alignment = TextAnchor.MiddleCenter;
                HudWidgets.Fill(number.rectTransform);
            }
            for (int index = 0; index < criticalButtons.Length; index++)
            {
                var kind = (CriticalKind)index;
                var button = HudWidgets.Button(content, kind.ToString(), "", () => showExplanation(Explanation(kind)), label: false);
                criticalButtons[index] = button;
                var icon = HudWidgets.Rect(button.transform, "Icon").gameObject.AddComponent<CriticalIcon>();
                icon.Kind = kind;
                icon.raycastTarget = false;
                criticalIcons[index] = icon;
                var count = HudWidgets.Label(button.transform, "Received / max", "", 14);
                count.alignment = TextAnchor.MiddleCenter;
                criticalCounts[index] = count;
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = Explanation(kind);
                hint.Show = showHint;
            }
            abilities = HudWidgets.Scroll(root, "Ability tags", out abilityContent);
            root.gameObject.SetActive(false);
        }

        internal void Bind(UnitState state)
        {
            bool tagsChanged = State?.Definition.Profile != state?.Definition.Profile;
            State = state;
            root.gameObject.SetActive(state != null);
            if (state == null) return;

            var definition = state.Definition;
            var profile = definition.Profile;
            if (profile == null)
            {
                title.text = $"{definition.DisplayName} / {state.Team}";
                stats.text = $"MV {definition.GroundMove}″\nStatistics unavailable";
                armorText.text = structureText.text = heatText.text = "";
                armor.Bind(0, 0, HudWidgets.Secondary);
                structure.Bind(0, 0, HudWidgets.Amber);
                foreach (var stage in heatStages) stage.gameObject.SetActive(false);
                foreach (var button in criticalButtons) button.gameObject.SetActive(false);
                BuildTags(null);
                return;
            }

            var data = state.Readout;
            string status = profile.IsPrototype ? "   PROTOTYPE" : "";
            title.text = $"{definition.DisplayName} · {profile.Variant}\nPV {profile.Pv}   {state.Team}{status}";
            stats.text = $"SK {profile.Skill}     SZ {profile.Size}     MV {definition.GroundMove}″     TMM {profile.Tmm}\n" +
                $"S/M/L {profile.ShortDamage}/{profile.MediumDamage}/{profile.LongDamage}     OV {profile.Overheat}";
            armorText.text = $"Armor   {data.Armor}/{profile.Armor}";
            armor.Bind(profile.Armor, data.Armor, HudWidgets.Secondary);
            structureText.text = $"Structure   {data.Structure}/{profile.Structure}";
            structure.Bind(profile.Structure, data.Structure, HudWidgets.Amber);
            heatText.text = data.Heat == HeatStage.Shutdown ? "Heat   SHUTDOWN" : $"Heat   {(int)data.Heat}";
            heatText.color = data.Heat == HeatStage.Shutdown ? HudWidgets.Damage : HudWidgets.Ink;
            for (int i = 0; i < heatStages.Length; i++)
            {
                var stage = heatStages[i];
                stage.gameObject.SetActive(true);
                bool reached = i < (int)data.Heat;
                stage.color = reached ? heatColors[i] : Color.Lerp(HudWidgets.Background, heatColors[i], 0.22f);
            }
            for (int i = 0; i < criticalButtons.Length; i++)
            {
                var kind = (CriticalKind)i;
                criticalButtons[i].gameObject.SetActive(true);
                int received = data.Received(kind);
                Color tint = received > 0 ? HudWidgets.Damage : HudWidgets.Secondary;
                criticalIcons[i].color = tint;
                criticalCounts[i].color = tint;
                criticalCounts[i].text = $"{received}/{profile.CriticalLimit(kind)?.ToString() ?? "—"}";
            }
            if (tagsChanged || tags.Count == 0) BuildTags(profile);
        }

        internal void Layout(float width, float maxHeight, float target)
        {
            if (State == null) return;
            const float padding = 8;
            float inner = width - 2 * padding;
            float header = Mathf.Max(52, target);
            float cursor = 0;

            HudWidgets.Place(stats.rectTransform, 0, cursor, inner, 42);
            cursor += 43;
            cursor = Health(armorText, armor, inner, cursor);
            cursor = Health(structureText, structure, inner, cursor);
            HudWidgets.Place(heatText.rectTransform, 0, cursor, inner, 19);
            cursor += 20;
            for (int i = 0; i < heatStages.Length; i++)
                HudWidgets.Place(heatStages[i].rectTransform, i * inner / 4, cursor, inner / 4 - 3, 21);
            cursor += 26;
            float criticalWidth = Mathf.Max(target, inner / 4 - 4);
            int columns = Mathf.Clamp(Mathf.FloorToInt((inner + 4) / (criticalWidth + 4)), 1, 4);
            for (int i = 0; i < criticalButtons.Length; i++)
            {
                HudWidgets.Place((RectTransform)criticalButtons[i].transform,
                    i % columns * (criticalWidth + 4), cursor + i / columns * (target + 3), criticalWidth, target);
                // The icon graphic is centered horizontally and occupies the upper half of the button.
                var icon = criticalIcons[i].rectTransform;
                HudWidgets.Anchor(icon, 0.5f, 0.5f);
                icon.anchoredPosition = new Vector2(0, 9);
                HudWidgets.Place(criticalCounts[i].rectTransform, 0, target - 20, criticalWidth, 18);
            }
            cursor += Mathf.CeilToInt(4f / columns) * (target + 3);
            content.sizeDelta = new Vector2(0, cursor);

            float tagHeight = LayoutTags(inner, target);
            float tagViewport = Mathf.Min(tagHeight, Mathf.Max(target, maxHeight * 0.32f));
            float bodyViewport = Mathf.Min(cursor, Mathf.Max(40, maxHeight - header - tagViewport - 3 * padding));
            float height = header + bodyViewport + tagViewport + 3 * padding;
            root.sizeDelta = new Vector2(width, height);
            root.anchoredPosition = new Vector2(10, 10);
            HudWidgets.Place(title.rectTransform, padding, 3, inner - target - 4, header);
            HudWidgets.Place((RectTransform)info.transform, width - target - padding, padding / 2, target, target);
            HudWidgets.Place(body, padding, header + padding, inner, bodyViewport);
            HudWidgets.Place(abilities, padding, header + bodyViewport + 2 * padding, inner, tagViewport);
        }

        private void BuildTags(UnitProfile profile)
        {
            foreach (var old in tags)
            {
                old.Rect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(old.Rect.gameObject);
            }
            tags.Clear();
            AddTags("SUA", profile?.Sua);
            AddTags("SPA", profile?.Spa);
        }

        private void AddTags(string group, IReadOnlyList<AbilityTag> abilitiesInGroup)
        {
            var label = HudWidgets.Label(abilityContent, group, group, 13, HudWidgets.Secondary);
            tags.Add((label.rectTransform, 31, false));
            if (abilitiesInGroup == null || abilitiesInGroup.Count == 0)
            {
                var empty = HudWidgets.Label(abilityContent, "None assigned", "—", 14);
                tags.Add((empty.rectTransform, 23, false));
                return;
            }
            foreach (var tag in abilitiesInGroup)
            {
                var button = HudWidgets.Button(abilityContent, tag.Code, tag.Code,
                    () => showExplanation(tag.Explanation), HudWidgets.Amber);
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = tag.Explanation;
                hint.Show = showHint;
                tags.Add(((RectTransform)button.transform, tag.Code.Length * 9 + 16, true));
            }
        }

        private float LayoutTags(float width, float target)
        {
            float x = 0, y = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float w = Mathf.Min(width, tag.Button ? Mathf.Max(tag.Width, target) : tag.Width);
                float next = !tag.Button && i + 1 < tags.Count ? Mathf.Min(width, tags[i + 1].Button
                    ? Mathf.Max(tags[i + 1].Width, target) : tags[i + 1].Width) + 4 : 0;
                if (x > 0 && x + w + next > width) { x = 0; y += target + 3; }
                HudWidgets.Place(tag.Rect, x, y, w, target);
                x += w + 4;
            }
            float height = y + target;
            abilityContent.sizeDelta = new Vector2(0, height);
            return height;
        }

        private SegmentTrack Track(string name)
        {
            var track = HudWidgets.Rect(content, name).gameObject.AddComponent<SegmentTrack>();
            track.raycastTarget = false;
            return track;
        }

        private static float Health(Text label, SegmentTrack track, float width, float y)
        {
            HudWidgets.Place(label.rectTransform, 0, y, width, 18);
            y += 19;
            float height = SegmentTrack.RequiredHeight(track.Capacity, width);
            HudWidgets.Place(track.rectTransform, 0, y, width, height);
            return y + height + 2;
        }

        internal static string Explanation(CriticalKind kind) => kind switch
        {
            CriticalKind.Engine => "Engine. A BattleMech generates heat when it fires after an engine hit. The second hit destroys it.",
            CriticalKind.FireControl => "Fire control. Each hit increases the attack target number. There is no fixed hit cap.",
            CriticalKind.Movement => "Movement. Hits reduce MV and TMM, with a floor of zero. There is no fixed hit cap.",
            CriticalKind.Weapon => "Weapons. Hits reduce damage, including applicable special damage, down to zero. There is no fixed hit cap.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
