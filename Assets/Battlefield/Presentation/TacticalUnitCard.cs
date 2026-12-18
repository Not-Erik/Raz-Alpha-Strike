using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.HudIcons;

namespace AlphaStrike.Battlefield
{
    internal sealed class TacticalUnitCard
    {
        private readonly RectTransform root, body, content, abilities, abilityContent;
        private readonly ScrollRect abilityScroll;
        private const float AbilityRow = 23 * PrototypeHud.ButtonScale;
        private const float AbilityRowGap = 2;
        private const float AbilityViewportHeight = 3 * AbilityRow + 2 * AbilityRowGap;
        internal const float Height = 216;
        private readonly Button identity;
        private readonly UnitNameHover nameHover;
        private readonly RectTransform portrait;
        private readonly HudText title, pilot, stats, damageStats;
        private readonly (HudIconGraphic Label, HudText Counter, SegmentTrack Track) armor, structure, heat;
        private readonly Button[] criticalButtons = new Button[4];
        private readonly CriticalIcon[] criticalIcons = new CriticalIcon[4];
        private readonly HudText[] criticalCounts = new HudText[4];
        private readonly List<(RectTransform Rect, float Width, bool Button)> tags = new();
        private static readonly Color32[] heatColors =
        {
            new(0xF0, 0xA4, 0x44, 255), new(0xEC, 0x78, 0x3B, 255),
            new(0xDF, 0x54, 0x37, 255), new(0xC8, 0x32, 0x39, 255)
        };
        private readonly Action<string> showHint, showExplanation;

        internal static Color HeatColor(HeatStage heat) => heat == HeatStage.Cool
            ? new Color32(0x99, 0x99, 0x99, 255) : heatColors[(int)heat - 1];

        internal RectTransform Root => root;
        internal UnitState State { get; private set; }

        internal TacticalUnitCard(Transform parent, Action openInfo, Action<string> showHint, Action<string> showExplanation)
        {
            this.showHint = showHint;
            this.showExplanation = showExplanation;
            root = HudWidgets.Rect(parent, "Selected unit");
            HudWidgets.Anchor(root, 0, 0);
            HudWidgets.Surface(root, HudWidgets.Graphite);
            identity = HudWidgets.Button(root, "Unit identity", "", openInfo);
            MatchCardHitTarget(identity);
            identity.targetGraphic.color = HudWidgets.Title;
            HudIcons.Hint(identity.targetGraphic, "Open detailed unit information", showHint);
            title = identity.GetComponentInChildren<HudText>();
            title.alignment = TextAlignmentOptions.MidlineLeft;
            title.fontSize = 16;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Overflow;
            HudWidgets.Fill(title.rectTransform);
            title.rectTransform.offsetMin = new Vector2(2, 0);
            title.rectTransform.offsetMax = new Vector2(-2, 0);
            nameHover = identity.gameObject.AddComponent<UnitNameHover>();
            nameHover.Bind(title);
            pilot = HudWidgets.Label(root, "Pilot name", "", 13);
            portrait = HudWidgets.Rect(root, "Pilot portrait placeholder");
            HudWidgets.Surface(portrait, Color.white).raycastTarget = false;
            var silhouette = HudWidgets.Rect(portrait, "Portrait artwork").gameObject.AddComponent<ActionGlyph>();
            HudWidgets.Fill(silhouette.rectTransform);
            silhouette.raycastTarget = false;
            silhouette.Icon = BattleAction.Pilot;
            silhouette.color = HudWidgets.Graphite;
            body = HudWidgets.Scroll(root, "Unit stats scroll", out content);
            stats = StatLine(content, "Unit statistics", "Skill, target movement modifier, and movement allowance");
            damageStats = StatLine(content, "Unit damage statistics", "Short / medium / long damage and overheat");
            armor = Readout(HudIcon.Armor);
            structure = Readout(HudIcon.Structure);
            heat = Readout(HudIcon.Heat);

            for (int index = 0; index < criticalButtons.Length; index++)
            {
                var kind = (CriticalKind)index;
                var button = HudWidgets.Button(content, kind.ToString(), "", () => showExplanation(Explanation(kind, State?.Definition.Profile)), label: false);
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
            abilityScroll = abilities.GetComponent<ScrollRect>();
            abilityScroll.viewport.GetComponent<Image>().color = HudWidgets.Graphite;
            root.gameObject.SetActive(false);
        }

        internal void Bind(UnitState state)
        {
            bool tagsChanged = State?.Definition.Profile != state?.Definition.Profile ||
                State?.PilotAbilitiesEnabled != state?.PilotAbilitiesEnabled;
            if (State != state)
            {
                abilityScroll.StopMovement();
                abilityContent.anchoredPosition = Vector2.zero;
            }
            State = state;
            root.gameObject.SetActive(state != null);
            if (state == null) return;

            var definition = state.Definition;
            var profile = definition.Profile;
            var data = state.Readout;
            string condition = state.Routed ? "Routed" : state.Withdrawing ? "Withdrawing" : state.Bogged ? "Bogged" : "";
            pilot.text = string.IsNullOrEmpty(condition) ? state.PilotName :
                string.IsNullOrEmpty(state.PilotName) ? condition : $"{state.PilotName} · {condition}";
            portrait.gameObject.SetActive(!string.IsNullOrEmpty(state.PilotName));
            FitTitle();
            string move = MovementStats(state, compact: true);
            stats.text = profile == null ? move : $"{Mark(HudIcon.Skill)} {profile.Skill}  {TmmStats(state)}  {move}";
            damageStats.text = profile == null ? "" : DamageStats(state) + (state.TracksHeat ? $"  {Mark(HudIcon.Overheat)} {state.Overheat}" : "") +
                (state.WeaponAttackPenalty > 0 ? $"  {Mark(HudIcon.Critical)} {Changed($"+{state.WeaponAttackPenalty}", true)}" : "");

            BindReadout(armor, state.MaxArmor, data.Armor, HudWidgets.Secondary);
            armor.Label.gameObject.SetActive(state.MaxArmor > 0);
            armor.Counter.gameObject.SetActive(state.MaxArmor > 0);
            armor.Track.gameObject.SetActive(state.MaxArmor > 0);
            BindReadout(structure, state.MaxStructure, data.Structure, HudWidgets.Amber);
            BindReadout(heat, 4, (int)data.Heat, heatColors[0], heatColors);
            heat.Label.gameObject.SetActive(state.TracksHeat);
            heat.Counter.gameObject.SetActive(state.TracksHeat);
            heat.Track.gameObject.SetActive(state.TracksHeat);
            heat.Label.GetComponent<HudHint>().Explanation = data.Heat == HeatStage.Shutdown ? "Heat · shutdown" : "Heat";
            heat.Label.color = data.Heat == HeatStage.Shutdown ? HudWidgets.Damage : HudWidgets.Ink;
            for (int i = 0; i < criticalButtons.Length; i++)
            {
                var kind = (CriticalKind)i;
                bool applies = profile?.TracksCritical(kind) == true;
                criticalButtons[i].gameObject.SetActive(applies);
                if (!applies) continue;
                criticalButtons[i].GetComponent<HudHint>().Explanation = Explanation(kind, profile);
                int received = data.Received(kind);
                Color tint = received > 0 ? HudWidgets.Damage : HudWidgets.Secondary;
                criticalIcons[i].color = tint;
                criticalCounts[i].color = tint;
                criticalCounts[i].text = $"{received}/{profile.CriticalLimit(kind)?.ToString() ?? "—"}";
            }
            if (state.HullDown) damageStats.text += " · Hull down";
            if (state.DiggingIn) damageStats.text += " · Digging in";
            else if (state.InFieldworks) damageStats.text += " · Fieldworks";
            else if (state.HitTheDeck) damageStats.text += " · Hitting the deck";
            if (state.Passengers.Count > 0) damageStats.text += $" · {Mark(HudIcon.Transport)} {state.Passengers.Count}";
            if (profile?.IsVtol == true) damageStats.text += state.Altitude is { } level ? $" · {Mark(HudIcon.Altitude)} {level}" : " · Landed";
            if (profile?.IsVehicle == true)
            {
                if (state.CrewStunned) damageStats.text += "  Crew stunned";
                else if (state.GroundMove == 0) damageStats.text += "  Immobile";
                else if (state.MotiveHits > 0) damageStats.text += $"  Motive {state.MotiveHits}";
            }
            if (tagsChanged || tags.Count == 0) BuildTags(profile);
        }

        internal void Layout(float width, float target)
        {
            if (State == null) return;
            const float padding = 5, portraitMargin = 3, nameHeight = 22 * PrototypeHud.ButtonScale, pilotHeight = 16, statRowHeight = 15;
            bool hasPilot = portrait.gameObject.activeSelf;
            float header = portraitMargin + nameHeight + (hasPilot ? pilotHeight : 0);
            float portraitSize = hasPilot ? nameHeight + pilotHeight + statRowHeight : 0;
            float inner = width - 2 * padding;
            HudWidgets.Place(stats.rectTransform, 0, 0, inner - portraitSize + padding, statRowHeight);
            // The damage row starts below the portrait and follows the measured movement row.
            float firstRowHeight = stats.MeasureCompactHeight(statRowHeight);
            if (hasPilot) portraitSize = nameHeight + pilotHeight + firstRowHeight;
            HudWidgets.Place(stats.rectTransform, 0, 0, inner - portraitSize + padding, firstRowHeight);
            HudWidgets.Place(damageStats.rectTransform, 0, firstRowHeight, inner, statRowHeight);
            float damageHeight = damageStats.MeasureCompactHeight(statRowHeight);
            damageStats.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, damageHeight);
            float cursor = firstRowHeight + damageHeight;

            if (State.MaxArmor > 0) cursor = LayoutReadout(armor, inner, cursor);
            cursor = LayoutReadout(structure, inner, cursor);
            if (State.TracksHeat) cursor = LayoutReadout(heat, inner, cursor);

            float criticalHeight = Mathf.Clamp(target, 32, 36) * PrototypeHud.ButtonScale;
            if (State.Definition.Profile != null)
            {
                int visible = 0;
                foreach (var button in criticalButtons) if (button.gameObject.activeSelf) visible++;
                float cellWidth = inner / Mathf.Max(1, visible);
                int column = 0;
                for (int i = 0; i < criticalButtons.Length; i++)
                {
                    if (!criticalButtons[i].gameObject.activeSelf) continue;
                    HudWidgets.Place((RectTransform)criticalButtons[i].transform, column++ * cellWidth, cursor, cellWidth, criticalHeight);
                    var icon = criticalIcons[i].rectTransform;
                    HudWidgets.Anchor(icon, 0, 0.5f);
                    icon.pivot = new Vector2(0.5f, 0.5f);
                    icon.anchoredPosition = new Vector2(9, 0);
                    icon.sizeDelta = new Vector2(16, 16);
                    HudWidgets.Place(criticalCounts[i].rectTransform, 20, 0, cellWidth - 20, criticalHeight);
                }
                if (visible > 0) cursor += criticalHeight;
            }
            content.sizeDelta = new Vector2(0, cursor);

            LayoutTags(inner);
            const float footerGap = 2;
            float bodyViewport = Height - header - AbilityViewportHeight - footerGap - 2 * padding;
            root.sizeDelta = new Vector2(width, Height);
            root.anchoredPosition = new Vector2(10, 10);
            HudWidgets.Place((RectTransform)identity.transform, padding, portraitMargin, inner - portraitSize - padding, nameHeight);
            HudWidgets.Place(pilot.rectTransform, padding + 2, portraitMargin + nameHeight, inner - portraitSize - padding, pilotHeight);
            HudWidgets.Place(portrait, width - portraitMargin - portraitSize, portraitMargin, portraitSize, portraitSize);
            FitTitle();
            HudWidgets.Place(body, padding, header, inner, bodyViewport);
            HudWidgets.Place(abilities, padding, header + bodyViewport + footerGap, inner, AbilityViewportHeight);
        }

        private void FitTitle()
        {
            const string ellipsis = "…";
            string fullName = State.Definition.DisplayName;
            float width = title.rectTransform.rect.width;
            string displayName = fullName;
            for (int length = fullName.Length; length > 0 &&
                title.GetPreferredValues(displayName).x > width; length--)
                displayName = fullName[..(length - 1)].TrimEnd() + ellipsis;
            title.text = displayName;
            identity.GetComponent<HudHint>().Explanation = displayName == fullName
                ? "Open detailed unit information"
                : $"{fullName} · Open detailed unit information";
            nameHover.Refresh();
        }

        private static string Changed<T>(T value, bool changed) =>
            changed ? $"<color=#F08080>{value}</color>" : value.ToString();

        internal const string MovementSymbol = HudText.Symbol;

        internal static string MovementStats(UnitState state, bool compact = false)
        {
            const string symbol = MovementSymbol;
            var definition = state.Definition;
            string ground = Changed($"{state.GroundMove / 2.0:0.#}", state.GroundMove != definition.GroundMove);
            if (definition.JumpMove == 0)
            {
                string motive = definition.Profile?.Motive switch
                {
                    GroundMotive.Tracked => "t",
                    GroundMotive.Wheeled => "w",
                    GroundMotive.Hover => "h",
                    GroundMotive.Vtol => "v",
                    GroundMotive.Foot => "f",
                    GroundMotive.Motorized => "m",
                    _ => ""
                };
                string swim = definition.SwimMove > 0
                    ? $"/{Changed($"{state.SwimMove / 2.0:0.#}", state.SwimMove != definition.SwimMove)}s" : "";
                return $"{Mark(HudIcon.Movement)} {ground}{symbol}{motive}{swim}";
            }
            if (compact && definition.SwimMove == 0 && state.JumpMove == state.GroundMove && definition.JumpMove == definition.GroundMove)
                return $"{Mark(HudIcon.Movement)} {ground}{symbol}j";
            string jump = Changed($"{state.JumpMove / 2.0:0.#}", state.JumpMove != definition.JumpMove);
            if (definition.SwimMove > 0)
                return $"{Mark(HudIcon.Movement)} {ground}{symbol}/{jump}j/{Changed($"{state.SwimMove / 2.0:0.#}", state.SwimMove != definition.SwimMove)}s";
            return definition.GroundMove == 0 ? $"{Mark(HudIcon.Movement)} {jump}{symbol}j" : $"{Mark(HudIcon.Movement)} {ground}{symbol}/{jump}j";
        }

        internal static string TmmStats(UnitState state, bool includeJump = false)
        {
            int printed = state.Definition.Profile.Tmm;
            bool swimming = state.Movement == MovementMode.Swim;
            int effective = state.HasStationaryDefense ? 0 : swimming ? state.SwimTmm : state.GroundTmm;
            string ground = Changed(effective, effective != printed);
            if (swimming) return $"{Mark(HudIcon.Tmm)} {ground}s";
            return includeJump && state.Definition.JumpMove > 0
                ? $"{Mark(HudIcon.Tmm)} {ground}/{Changed(state.JumpTmm, state.JumpTmm != printed)}j" : $"{Mark(HudIcon.Tmm)} {ground}";
        }

        internal static string DamageStats(UnitState state)
        {
            string At(WeaponRange range)
            {
                var value = state.WeaponDamage(range);
                var printed = state.Definition.PrintedWeaponDamage(range);
                return Changed(value, value.Points != printed.Points || value.Minimal != printed.Minimal);
            }
            return $"{Mark(HudIcon.Damage)} {At(WeaponRange.Short)}/{At(WeaponRange.Medium)}/{At(WeaponRange.Long)}";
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
            if (State.PilotAbilitiesEnabled)
                AddTags("SPA", profile?.Spa, profile?.PilotTraining.Restriction);

        }

        private void AddTags(string group, IReadOnlyList<AbilityTag> abilitiesInGroup, string inactiveReason = null)
        {
            if (abilitiesInGroup == null || abilitiesInGroup.Count == 0) return;
            var label = HudWidgets.Label(abilityContent, group, group, 12, HudWidgets.Secondary);
            tags.Add((label.rectTransform, 27, false));
            foreach (var tag in abilitiesInGroup)
            {
                if (string.IsNullOrWhiteSpace(tag.Code)) continue;
                string explanation = inactiveReason == null ? tag.Explanation : $"{tag.Explanation}\nInactive: {inactiveReason}";
                var button = HudWidgets.Button(abilityContent, tag.Code, tag.Code,
                    () => showExplanation(explanation), inactiveReason == null ? HudWidgets.Amber : HudWidgets.Secondary);
                button.GetComponentInChildren<HudText>().fontSize = 12;
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = explanation;
                hint.Show = showHint;
                tags.Add(((RectTransform)button.transform, Mathf.Max(30, tag.Code.Length * 8 + 10), true));
            }
        }

        private void LayoutTags(float width)
        {
            float x = 0, y = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float w = Mathf.Min(width, tag.Width);
                float next = !tag.Button && i + 1 < tags.Count ? Mathf.Min(width, tags[i + 1].Width) + 3 : 0;
                if (x > 0 && x + w + next > width) { x = 0; y += AbilityRow + AbilityRowGap; }
                HudWidgets.Place(tag.Rect, x, y, w, AbilityRow);
                x += w + 3;
            }
            abilityContent.sizeDelta = new Vector2(0, tags.Count == 0 ? 0 : y + AbilityRow);
        }

        private HudText StatLine(Transform parent, string name, string explanation)
        {
            var label = HudWidgets.Label(parent, name, "", 13);
            // Let the card's viewport clip scrolling content, not the text generator's rounded line height.
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = true;
            label.ShowHint = showHint;
            label.DefaultHint = explanation;
            return label;
        }

        private (HudIconGraphic, HudText, SegmentTrack) Readout(HudIcon icon)
        {
            string name = icon.ToString();
            Color color = icon == HudIcon.Structure ? HudWidgets.Amber : HudWidgets.Ink;
            var slot = HudWidgets.Rect(content, name + " label");
            var label = HudIconGraphic.Create(slot, icon, 14);
            label.color = color;
            HudIcons.Hint(label, name, showHint);
            var counter = HudWidgets.Label(content, name + " counter", "", 12, color);
            HudIcons.Hint(counter, $"{name} remaining / maximum", showHint);
            counter.alignment = TextAlignmentOptions.MidlineRight;
            var track = HudWidgets.Rect(content, name + " segments").gameObject.AddComponent<SegmentTrack>();
            track.raycastTarget = false;
            return (label, counter, track);
        }

        private static void BindReadout((HudIconGraphic Label, HudText Counter, SegmentTrack Track) row, int capacity,
            int current, Color color, Color32[] gradient = null)
        {
            row.Counter.text = $"{current}/{capacity}";
            row.Track.Bind(capacity, current, color, gradient);
        }

        private static float LayoutReadout((HudIconGraphic Label, HudText Counter, SegmentTrack Track) row, float width, float y)
        {
            const float labelWidth = 21, counterWidth = 40;
            float trackWidth = width - labelWidth - counterWidth - 5;
            float trackHeight = SegmentTrack.RequiredHeight(row.Track.Capacity, trackWidth);
            float height = Mathf.Max(15, trackHeight);
            HudWidgets.Place((RectTransform)row.Label.transform.parent, 0, y, labelWidth, height);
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

        internal static string UnitType(UnitProfile profile) => profile.Kind switch
        {
            UnitKind.IndustrialMech => "IndustrialMech",
            UnitKind.Vtol => "VTOL vehicle",
            UnitKind.ConventionalInfantry => "Conventional Infantry",
            UnitKind.BattleArmor => "Battle Armor",
            UnitKind.CombatVehicle => $"{profile.Motive} combat vehicle",
            UnitKind.SupportVehicle => $"{profile.Motive} support vehicle",
            _ => "BattleMech"
        };

        internal static string Explanation(CriticalKind kind, UnitProfile profile = null) => kind switch
        {
            CriticalKind.Engine when profile?.IsVehicle == true => "Engine. First hit halves MV, TMM and weapon damage. The second hit destroys the vehicle.",
            CriticalKind.Engine => "Engine. A ’Mech generates heat when it fires after an engine hit. The second hit destroys it.",
            CriticalKind.FireControl => "Fire control. Each hit adds +2 to weapon attack TN. There is no fixed hit cap.",
            CriticalKind.Movement => "Movement. Halve each MV and TMM, rounding down. Minimum loss is 2 inches of MV and 1 TMM, down to zero.",
            CriticalKind.Weapon => "Weapons. Each hit steps damage down, including 1 to 0* to 0. An inapplicable critical deals 1 damage without another critical check.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
