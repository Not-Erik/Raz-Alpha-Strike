using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.HudIcons;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyUnitCard
    {
        internal const float HeaderHeight = 36;
        private const float CardPadding = 6, BodyHeight = 144, ColumnGap = 8, DetailTop = 34;
        private const float PreviewBottom = BodyHeight - 8, StatRowHeight = 19;
        internal const float ExpandedHeight = HeaderHeight + BodyHeight;

        private readonly RectTransform body, abilityPanel;
        private readonly Button header, selectHeader, edit;
        private readonly RawImage chevron, check, picture;
        private readonly RectTransform selectionBox;
        private readonly HudText designation, pv, pilot, type, movement, damage, spa;
        private readonly UnitAbilityTags abilities;
        private readonly CatalogModelPreview preview;
        private readonly PilotPortraitView pilotPortrait;
        private readonly (RectTransform Icon, SegmentTrack Track, HudText Value) armor, structure;
        private readonly Action<string> hint;
        private readonly Action<ArmySlot> choose, toggle, editPilot;
        private Guid previewId;
        private UnitDefinition shownDefinition, previewDefinition;
        private bool previouslyExpanded;
        private float previousWidth;

        internal RectTransform Root { get; }
        internal ArmySlot Slot { get; private set; }

        internal ArmyUnitCard(Transform parent, Action<ArmySlot> choose, Action<ArmySlot> toggle,
            Action<ArmySlot> editPilot, Action<string> hint, Action<string> explain,
            ArmyDragSurface drag = null, Func<ArmySlot, UnityEngine.EventSystems.PointerEventData, bool> begin = null)
        {
            this.choose = choose;
            this.toggle = toggle;
            this.editPilot = editPilot;
            this.hint = hint;
            Root = HudWidgets.Rect(parent, "Army unit card");
            header = HudWidgets.Button(Root, "Toggle unit card", "", () => this.toggle(Slot), label: false);
            Hints(header.targetGraphic, "Click to expand or collapse. Drag to move this unit.");
            if (drag != null) header.gameObject.AddComponent<ArmyDragHandle>().Bind(drag, data => Slot != null && begin(Slot, data));
            designation = Label(header.transform, "Unit designation", 16);
            pv = Label(header.transform, "Unit PV", 14);
            pv.alignment = TextAlignmentOptions.MidlineRight;
            chevron = HudWidgets.Lucide(header.transform, "chevron-right");
            chevron.rectTransform.sizeDelta = new Vector2(14, 14);
            HudWidgets.Anchor(chevron.rectTransform, 1, 0.5f);
            chevron.rectTransform.anchoredPosition = new Vector2(-13, 0);

            selectHeader = HudWidgets.Button(Root, "Select army unit", "", () => this.choose(Slot), label: false);
            Hints(selectHeader.targetGraphic, "Select unit for roster changes");
            var border = HudWidgets.Rect(selectHeader.transform, "Select unit box");
            HudWidgets.Anchor(border, 0.5f, 0.5f);
            border.sizeDelta = Vector2.one * 13;
            selectionBox = border;
            HudWidgets.Surface(border, HudWidgets.Secondary).raycastTarget = false;
            var inset = HudWidgets.Rect(border, "Select unit box interior");
            HudWidgets.Fill(inset, 1);
            HudWidgets.Surface(inset, HudWidgets.Background).raycastTarget = false;
            check = HudWidgets.Lucide(selectHeader.transform, "check");
            check.rectTransform.sizeDelta = new Vector2(16, 16);

            var bodySelection = HudWidgets.Button(Root, "Unit card body", "", () => this.choose(Slot), label: false);
            body = (RectTransform)bodySelection.transform;
            bodySelection.transition = Selectable.Transition.None;
            bodySelection.targetGraphic.color = HudWidgets.Graphite;
            var imageRect = HudWidgets.Rect(body, "Army miniature");
            picture = imageRect.gameObject.AddComponent<RawImage>();
            preview = imageRect.gameObject.AddComponent<CatalogModelPreview>();
            preview.Initialize(picture, () => this.choose(Slot));
            Hints(picture, "Drag to rotate miniature. Click to select unit.");
            edit = ArmyUiIcon.Button(body, "Edit card pilot", ArmyGlyph.Pencil, () => this.editPilot(Slot), HudWidgets.Amber);
            Hints(edit.targetGraphic, "Edit pilot");
            var pencil = edit.transform.GetChild(0).GetComponent<RectTransform>();
            HudWidgets.Anchor(pencil, 1, .5f);
            pencil.anchoredPosition = new Vector2(-13, 0);
            var thumbnailCrop = new Rect(.055f, .15f, .89f, .85f);
            pilotPortrait = new PilotPortraitView(edit.transform, thumbnailCrop);
            HudWidgets.Place(pilotPortrait.Root, 2, 1, 24 * thumbnailCrop.width / thumbnailCrop.height, 24);
            pilot = Label(edit.transform, "Army pilot name", 15);
            type = Label(body, "Unit type and assignment", 13, HudWidgets.Secondary);
            movement = StatLine("Army movement statistics", "Skill, target movement modifier and movement allowance");
            damage = StatLine("Army damage statistics", "Size, short / medium / long damage and overheat");
            armor = Health(HudIcon.Armor, HudWidgets.Secondary);
            structure = Health(HudIcon.Structure, HudWidgets.Amber);
            abilityPanel = HudWidgets.Rect(body, "Army abilities panel");
            HudWidgets.Surface(abilityPanel, HudWidgets.Graphite).raycastTarget = false;
            spa = Label(abilityPanel, "Army pilot abilities", 13, HudWidgets.Amber);
            spa.textWrappingMode = TextWrappingModes.Normal;
            spa.alignment = TextAlignmentOptions.TopLeft;
            Hints(spa, "");
            abilities = new UnitAbilityTags(abilityPanel, "Army SUA scroll", hint, explain, showScrollbar: true);
        }

        internal void Bind(ArmySlot slot, bool selected, bool expanded, bool trained, string group, string blocked,
            LocalUnitDatabase catalog, float width)
        {
            Root.gameObject.SetActive(true);
            bool newCard = Slot != slot;
            bool resized = width != previousWidth;
            var definition = slot.Definition;
            bool newProfile = shownDefinition != definition || newCard;
            Slot = slot;
            shownDefinition = definition;
            designation.text = slot.DisplayName;
            designation.color = blocked == null ? HudWidgets.Ink : HudWidgets.Damage;
            header.targetGraphic.color = selected ? HudWidgets.Title : HudWidgets.Graphite;
            selectHeader.targetGraphic.color = selected ? HudWidgets.Title : HudWidgets.Background;
            selectionBox.gameObject.SetActive(!selected);
            check.enabled = selected;
            check.color = HudWidgets.Amber;
            header.GetComponent<HudHint>().Explanation = blocked == null ? slot.DisplayName + "\nDrag to move this unit." : slot.DisplayName + "\n" + blocked;
            pv.text = slot.Pv is long value ? $"{value} PV" : "— PV";
            chevron.rectTransform.localRotation = Quaternion.Euler(0, 0, expanded ? 90 : -90);
            body.gameObject.SetActive(expanded);
            if (!expanded)
            {
                preview.Hide();
            }
            else
            {
                string pilotName = slot.Pilot.DisplayName;
                pilot.text = string.IsNullOrEmpty(pilotName) ? "Unnamed pilot" : pilotName;
                pilotPortrait.Bind(slot.Pilot.Portrait, pilotName);
                var profile = definition?.Profile;
                string officer = slot.Officer == ArmyOfficer.None ? null : slot.Officer.ToString();
                type.text = string.Join(" · ", new[] { profile == null ? "Profile unavailable" : TacticalUnitCard.UnitType(profile), group, officer }
                    .Where(value => !string.IsNullOrEmpty(value)));
                movement.text = $"{Mark(HudIcon.Skill)} {slot.Skill}";
                damage.text = "";
                if (profile != null)
                {
                    movement.text += $"  {Mark(HudIcon.Tmm)} {profile.Tmm}  {TacticalUnitCard.MovementStats(definition)}";
                    damage.text = $"{Mark(HudIcon.Size)} {profile.Size}  {TacticalUnitCard.DamageStats(definition)}" +
                        (profile.TracksHeat ? $"  {Mark(HudIcon.Overheat)} {profile.Overheat}" : "");
                }
                spa.text = slot.Training.Count == 0 ? "" : "SPA  " + string.Join(" · ", slot.Training.Select(tag => tag.Code));
                spa.color = trained && profile?.PilotTraining.Restriction == null ? HudWidgets.Amber : HudWidgets.Secondary;
                spa.GetComponent<HudHint>().Explanation = slot.Training.Count == 0 ? null :
                    string.Join("\n", slot.Training.Select(tag => $"{tag.Code} · {tag.Explanation}"));
                if (newProfile || !previouslyExpanded)
                {
                    abilities.Clear();
                    abilities.Add("SUA", profile?.Sua);
                    if (newCard) abilities.ResetScroll();
                }

                if (previewId != slot.Id || !ReferenceEquals(previewDefinition, definition))
                {
                    previewId = slot.Id;
                    previewDefinition = definition;
                    string key = definition == null ? null : catalog?.ModelAssetKeyFor(slot.VariantId);
                    preview.Show(PreviewClass(profile), CatalogModelPreview.AssetKey(key,
                        definition != null && slot.DisplayName.StartsWith("Atlas", StringComparison.OrdinalIgnoreCase)));
                }
                else if (!preview.IsShowing) preview.Reveal();
            }
            if (resized || expanded != previouslyExpanded)
            {
                Layout(width, expanded);
                previousWidth = width;
            }
            if (expanded)
            {
                float statsWidth = StatsWidth(width);
                LayoutHealth(armor, profileCapacity: definition?.Profile.Armor, statsWidth, StatTop(3), HudWidgets.Secondary);
                LayoutHealth(structure, profileCapacity: definition?.Profile.Structure, statsWidth, StatTop(4), HudWidgets.Amber);
                if (newProfile && !resized && previouslyExpanded) LayoutAbilities(width);
            }
            previouslyExpanded = expanded;
        }

        internal void Recycle()
        {
            Slot = null;
            preview.Hide();
            previouslyExpanded = false;
            Root.gameObject.SetActive(false);
        }

        private void Layout(float width, bool expanded)
        {
            HudWidgets.Place((RectTransform)header.transform, 0, 0, width, HeaderHeight);
            HudWidgets.Place((RectTransform)selectHeader.transform, 4, 4, 29, HeaderHeight - 8);
            HudWidgets.Place(designation.rectTransform, 39, 0, width - 125, HeaderHeight);
            HudWidgets.Place(pv.rectTransform, width - 83, 0, 58, HeaderHeight);
            if (!expanded) return;
            HudWidgets.Place(body, 0, HeaderHeight, width, ExpandedHeight - HeaderHeight);
            float left = PictureWidth(width), x = StatsX(width), details = width - x - CardPadding, stats = StatsWidth(width);
            HudWidgets.Place(picture.rectTransform, CardPadding, PreviewBottom - left, left, left);
            HudWidgets.Place((RectTransform)edit.transform, x, 5, details, 26);
            HudWidgets.Place(pilot.rectTransform, 31, 0, details - 56, 26);
            HudWidgets.Place(type.rectTransform, x, StatTop(0), stats, StatRowHeight);
            HudWidgets.Place(movement.rectTransform, x, StatTop(1), stats, StatRowHeight);
            HudWidgets.Place(damage.rectTransform, x, StatTop(2), stats, StatRowHeight);
            LayoutAbilities(width);
        }

        private void LayoutAbilities(float width)
        {
            float x = StatsX(width) + StatsWidth(width) + ColumnGap;
            float pane = Mathf.Max(1, width - x - CardPadding);
            float height = PreviewBottom - DetailTop;
            HudWidgets.Place(abilityPanel, x, DetailTop, pane, height);
            HudWidgets.Place(abilities.Root, 0, 0, pane, UnitAbilityTags.ViewportHeight);
            abilities.Layout(Mathf.Max(1, pane - 14));
            float spaTop = UnitAbilityTags.ViewportHeight + 4;
            HudWidgets.Place(spa.rectTransform, 0, spaTop, pane, height - spaTop);
        }

        private static float StatTop(int row) => DetailTop + row * (PreviewBottom - DetailTop - StatRowHeight) / 4;
        private static float PictureWidth(float width) => Mathf.Clamp(width * .24f, 72, 128);
        private static float StatsX(float width) => CardPadding + PictureWidth(width) + ColumnGap;
        private static float StatsWidth(float width) => Mathf.Min(226, (width - StatsX(width) - CardPadding - ColumnGap) * .57f);

        private (RectTransform Icon, SegmentTrack Track, HudText Value) Health(HudIcon icon, Color color)
        {
            var label = HudWidgets.Rect(body, "Army " + icon + " icon");
            var graphic = HudIconGraphic.Create(label, icon, 14);
            graphic.color = color;
            HudIcons.Hint(graphic, icon.ToString(), hint);
            var track = HudWidgets.Rect(body, "Army " + icon + " segments").gameObject.AddComponent<SegmentTrack>();
            track.raycastTarget = false;
            track.SingleRow = true;
            var value = Label(body, "Army " + icon + " value", 13, color);
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.overflowMode = TextOverflowModes.Overflow;
            return (label, track, value);
        }

        private void LayoutHealth((RectTransform Icon, SegmentTrack Track, HudText Value) row, int? profileCapacity,
            float width, float y, Color color)
        {
            int count = profileCapacity.GetValueOrDefault();
            float x = StatsX(Root.rect.width), trackWidth = Mathf.Max(1, width - 51);
            row.Icon.gameObject.SetActive(profileCapacity.HasValue);
            row.Value.gameObject.SetActive(profileCapacity.HasValue);
            row.Track.gameObject.SetActive(count > 0);
            if (row.Track.Capacity != count) row.Track.Bind(count, count, color);
            row.Value.text = count.ToString();
            HudWidgets.Place(row.Icon, x, y, 18, StatRowHeight);
            HudWidgets.Place(row.Track.rectTransform, x + 19, y + (StatRowHeight - 10) * .5f, trackWidth, 10);
            HudWidgets.Place(row.Value.rectTransform, x + width - 30, y, 30, StatRowHeight);
        }

        private HudText StatLine(string name, string description)
        {
            var text = Label(body, name, 14);
            text.richText = true;
            text.raycastTarget = true;
            text.ShowHint = hint;
            text.DefaultHint = description;
            return text;
        }

        private static HudText Label(Transform parent, string name, int size, Color? color = null)
        {
            var text = HudWidgets.Label(parent, name, "", size, color);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private void Hints(Graphic graphic, string explanation) => HudIcons.Hint(graphic, explanation, hint);

        private static string PreviewClass(UnitProfile profile) => profile?.IsVtol == true ? "Vtol" :
            profile?.Kind.ToString();
    }
}
