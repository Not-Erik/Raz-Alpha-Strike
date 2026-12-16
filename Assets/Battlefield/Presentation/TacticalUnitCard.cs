using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class TacticalUnitCard
    {
        private readonly RectTransform root, body, content, abilities, abilityContent;
        private readonly Button identity;
        private readonly UnitNameHover nameHover;
        private readonly RectTransform portrait, movementSymbol;
        private string statsFirstLine;
        private readonly Text title, pilot, stats;
        private readonly (Text Label, Text Counter, SegmentTrack Track) armor, structure, heat;
        private readonly Button[] criticalButtons = new Button[4];
        private readonly CriticalIcon[] criticalIcons = new CriticalIcon[4];
        private readonly Text[] criticalCounts = new Text[4];
        private readonly List<(RectTransform Rect, float Width, bool Button)> tags = new();
        private readonly Color32[] heatColors =
        {
            new(0xF0, 0xA4, 0x44, 255), new(0xEC, 0x78, 0x3B, 255),
            new(0xDF, 0x54, 0x37, 255), new(0xC8, 0x32, 0x39, 255)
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
            identity = HudWidgets.Button(root, "Unit identity", "", openInfo, HudWidgets.Amber);
            MatchCardHitTarget(identity);
            title = identity.GetComponentInChildren<Text>();
            title.alignment = TextAnchor.MiddleLeft;
            title.fontSize = 16;
            nameHover = identity.gameObject.AddComponent<UnitNameHover>();
            nameHover.Bind(title);
            pilot = HudWidgets.Label(root, "Pilot name", "", 13);
            pilot.fontStyle = FontStyle.Bold;
            portrait = HudWidgets.Rect(root, "Pilot portrait placeholder");
            HudWidgets.Surface(portrait, Color.white).raycastTarget = false;
            var silhouette = HudWidgets.Rect(portrait, "Portrait artwork").gameObject.AddComponent<ActionGlyph>();
            HudWidgets.Fill(silhouette.rectTransform);
            silhouette.raycastTarget = false;
            silhouette.Icon = BattleAction.Pilot;
            silhouette.color = HudWidgets.Graphite;
            body = HudWidgets.Scroll(root, "Unit stats scroll", out content);
            stats = HudWidgets.Label(content, "Unit statistics", "", 13);
            var hex = HudWidgets.Rect(content, "Movement hex symbol").gameObject.AddComponent<ActionGlyph>();
            hex.Icon = BattleAction.Hex;
            hex.color = HudWidgets.Secondary;
            hex.raycastTarget = false;
            movementSymbol = hex.rectTransform;
            armor = Readout("Armor", HudWidgets.Ink);
            structure = Readout("Structure", HudWidgets.Amber);
            heat = Readout("Heat", HudWidgets.Ink);

            for (int index = 0; index < criticalButtons.Length; index++)
            {
                var kind = (CriticalKind)index;
                var button = HudWidgets.Button(content, kind.ToString(), "", () => showExplanation(Explanation(kind)), label: false);
                MatchCardHitTarget(button);
                criticalButtons[index] = button;
                var icon = HudWidgets.Rect(button.transform, "Icon").gameObject.AddComponent<CriticalIcon>();
                icon.Kind = kind;
                icon.raycastTarget = false;
                criticalIcons[index] = icon;
                var count = HudWidgets.Label(button.transform, "Received / max", "", 12);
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
            var data = state.Readout;
            title.text = definition.DisplayName;
            pilot.text = state.PilotName;
            portrait.gameObject.SetActive(!string.IsNullOrEmpty(state.PilotName));
            nameHover.Refresh();
            string mv = $"MV {definition.GroundMove / 2.0:0.#}" + (definition.JumpMove > 0 ? $" / {definition.JumpMove / 2.0:0.#}j" : "");
            statsFirstLine = profile == null ? mv : $"SK {profile.Skill}   TMM {profile.Tmm}   {mv}";
            stats.text = profile == null ? statsFirstLine : statsFirstLine +
                $"\nS/M/L {profile.ShortDamage}/{profile.MediumDamage}/{profile.LongDamage}   OV {profile.Overheat}";

            BindReadout(armor, profile?.Armor ?? 0, data.Armor, HudWidgets.Secondary);
            BindReadout(structure, profile?.Structure ?? 0, data.Structure, HudWidgets.Amber);
            BindReadout(heat, 4, (int)data.Heat, heatColors[0], heatColors);
            heat.Label.text = data.Heat == HeatStage.Shutdown ? "Shutdown" : "Heat";
            heat.Label.color = data.Heat == HeatStage.Shutdown ? HudWidgets.Damage : HudWidgets.Ink;
            for (int i = 0; i < criticalButtons.Length; i++)
            {
                criticalButtons[i].gameObject.SetActive(profile != null);
                if (profile == null) continue;
                var kind = (CriticalKind)i;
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
            const float padding = 5, header = 41, statsHeight = 28;
            float inner = width - 2 * padding;
            float cursor = statsHeight;
            HudWidgets.Place(stats.rectTransform, 0, 0, inner, statsHeight);
            var settings = stats.GetGenerationSettings(Vector2.zero);
            float textWidth = stats.cachedTextGeneratorForLayout.GetPreferredWidth(statsFirstLine, settings) / stats.pixelsPerUnit;
            HudWidgets.Place(movementSymbol, Mathf.Min(inner - 12, textWidth + 3), 2, 11, 11);

            cursor = LayoutReadout(armor, inner, cursor);
            cursor = LayoutReadout(structure, inner, cursor);
            cursor = LayoutReadout(heat, inner, cursor);

            float criticalHeight = Mathf.Clamp(target, 32, 36);
            if (State.Definition.Profile != null)
            {
                float cellWidth = inner / 4;
                for (int i = 0; i < criticalButtons.Length; i++)
                {
                    HudWidgets.Place((RectTransform)criticalButtons[i].transform, i * cellWidth, cursor, cellWidth, criticalHeight);
                    var icon = criticalIcons[i].rectTransform;
                    HudWidgets.Anchor(icon, 0, 0.5f);
                    icon.pivot = new Vector2(0.5f, 0.5f);
                    icon.anchoredPosition = new Vector2(9, 0);
                    icon.sizeDelta = new Vector2(16, 16);
                    HudWidgets.Place(criticalCounts[i].rectTransform, 20, 0, cellWidth - 20, criticalHeight);
                }
                cursor += criticalHeight;
            }
            content.sizeDelta = new Vector2(0, cursor);

            float tagHeight = LayoutTags(inner);
            float tagViewport = Mathf.Min(tagHeight, Mathf.Max(24, maxHeight * 0.27f));
            float footerGap = tagViewport > 0 ? 2 : 0;
            float bodyViewport = Mathf.Min(cursor, Mathf.Max(40, maxHeight - header - tagViewport - footerGap - 2 * padding));
            root.sizeDelta = new Vector2(width, header + bodyViewport + tagViewport + footerGap + 2 * padding);
            root.anchoredPosition = new Vector2(10, 10);
            HudWidgets.Place((RectTransform)identity.transform, padding, 0, inner - 36, 23);
            HudWidgets.Place(pilot.rectTransform, padding + 2, 23, inner - 36, 16);
            HudWidgets.Place(portrait, width - 36, 2, 30, 30);
            nameHover.Refresh();
            HudWidgets.Place(body, padding, header, inner, bodyViewport);
            HudWidgets.Place(abilities, padding, header + bodyViewport + footerGap, inner, tagViewport);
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
            abilities.gameObject.SetActive(tags.Count > 0);
        }

        private void AddTags(string group, IReadOnlyList<AbilityTag> abilitiesInGroup)
        {
            if (abilitiesInGroup == null || abilitiesInGroup.Count == 0) return;
            var label = HudWidgets.Label(abilityContent, group, group, 12, HudWidgets.Secondary);
            tags.Add((label.rectTransform, 27, false));
            foreach (var tag in abilitiesInGroup)
            {
                var button = HudWidgets.Button(abilityContent, tag.Code, tag.Code,
                    () => showExplanation(tag.Explanation), HudWidgets.Amber);
                button.GetComponentInChildren<Text>().fontSize = 12;
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = tag.Explanation;
                hint.Show = showHint;
                tags.Add(((RectTransform)button.transform, Mathf.Max(30, tag.Code.Length * 8 + 10), true));
            }
        }

        private float LayoutTags(float width)
        {
            if (tags.Count == 0) return 0;
            const float row = 23;
            float x = 0, y = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float w = Mathf.Min(width, tag.Width);
                float next = !tag.Button && i + 1 < tags.Count ? Mathf.Min(width, tags[i + 1].Width) + 3 : 0;
                if (x > 0 && x + w + next > width) { x = 0; y += row + 2; }
                HudWidgets.Place(tag.Rect, x, y, w, row);
                x += w + 3;
            }
            float height = y + row;
            abilityContent.sizeDelta = new Vector2(0, height);
            return height;
        }

        private (Text, Text, SegmentTrack) Readout(string name, Color color)
        {
            var label = HudWidgets.Label(content, name + " label", name, 12, color);
            var counter = HudWidgets.Label(content, name + " counter", "", 12, color);
            counter.alignment = TextAnchor.MiddleRight;
            var track = HudWidgets.Rect(content, name + " segments").gameObject.AddComponent<SegmentTrack>();
            track.raycastTarget = false;
            return (label, counter, track);
        }

        private static void BindReadout((Text Label, Text Counter, SegmentTrack Track) row, int capacity,
            int current, Color color, Color32[] gradient = null)
        {
            row.Counter.text = $"{current}/{capacity}";
            row.Track.Bind(capacity, current, color, gradient);
        }

        private static float LayoutReadout((Text Label, Text Counter, SegmentTrack Track) row, float width, float y)
        {
            const float labelWidth = 57, counterWidth = 40;
            float trackWidth = width - labelWidth - counterWidth - 5;
            float trackHeight = SegmentTrack.RequiredHeight(row.Track.Capacity, trackWidth);
            float height = Mathf.Max(15, trackHeight);
            HudWidgets.Place(row.Label.rectTransform, 0, y, labelWidth, height);
            HudWidgets.Place(row.Track.rectTransform, labelWidth + 2, y + (height - trackHeight) * 0.5f, trackWidth, trackHeight);
            HudWidgets.Place(row.Counter.rectTransform, width - counterWidth, y, counterWidth, height);
            return y + height;
        }

        private static void MatchCardHitTarget(Button button)
        {
            // A fully transparent Graphic can have no canvas depth and miss UI raycasts.
            // Match the uniform card surface so the hit area adds no visible box.
            button.transition = Selectable.Transition.None;
            button.targetGraphic.color = HudWidgets.Graphite;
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
