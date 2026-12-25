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
        private const float PreviewBottom = BodyHeight - 8, StatRowHeight = 17, HealthTop = PreviewBottom - 2 * StatRowHeight;
        private static readonly Color32 SpaColor = new(0xA0, 0xBE, 0xD5, 255);
        internal const float ExpandedHeight = HeaderHeight + BodyHeight;

        private readonly RectTransform body, abilityPanel;
        private readonly Button header, edit, modelChoice, paintChoice, bodySelection;
        private Button forceChoice;
        private string shownAsset, shownPaint;
        private int shownModelRevision;
        private readonly RawImage chevron, picture;
        private HudIconGraphic condition, readiness;
        private HudText offer;
        private readonly HudText designation, pv, pilot, type, movement, damage;
        private readonly UnitAbilityTags abilities;
        private readonly CatalogModelPreview preview;
        private readonly PilotPortraitView pilotPortrait;
        private readonly (RectTransform Icon, SegmentTrack Track, HudText Value) armor, structure;
        private readonly Action<string> hint;
        private readonly Action<ArmySlot> choose, toggle, editPilot, paint;
        private Guid previewId;
        private UnitDefinition shownDefinition, previewDefinition;
        private bool previouslyExpanded, previousTraining;
        private float previousWidth;

        internal RectTransform Root { get; }
        internal ArmySlot Slot { get; private set; }

        internal ArmyUnitCard(Transform parent, Action<ArmySlot> choose, Action<ArmySlot> toggle,
            Action<ArmySlot> editPilot, Action<string> hint, Action<string> explain,
            ArmyDragSurface drag = null, Func<ArmySlot, UnityEngine.EventSystems.PointerEventData, bool> begin = null,
            Action<ArmySlot> editModel = null, Action<ArmySlot> paint = null, Team? team = null)
        {
            this.choose = choose;
            this.toggle = toggle;
            this.editPilot = editPilot;
            this.paint = paint;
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

            bodySelection = HudWidgets.Button(Root, "Unit card body", "", () => this.choose(Slot), label: false);
            body = (RectTransform)bodySelection.transform;
            bodySelection.transition = Selectable.Transition.None;
            bodySelection.targetGraphic.color = HudWidgets.Graphite;
            var imageRect = HudWidgets.Rect(body, "Army miniature");
            picture = imageRect.gameObject.AddComponent<RawImage>();
            preview = imageRect.gameObject.AddComponent<CatalogModelPreview>();
            preview.Initialize(picture, () => this.choose(Slot));
            preview.SetTeam(team);
            Hints(picture, "Drag to rotate miniature. Click to select unit.");
            modelChoice = HudWidgets.Button(body, "Choose unit model", "Model", () => editModel?.Invoke(Slot));
            paintChoice = HudWidgets.Button(body, "Paint unit model", "Paint", () => paint?.Invoke(Slot));
            edit = ArmyUiIcon.Button(body, "Edit card pilot", ArmyGlyph.Pencil, () => this.editPilot?.Invoke(Slot), HudWidgets.Amber);
            Hints(edit.targetGraphic, editPilot != null ? "Edit pilot" : "Assigned crew");
            var pencil = edit.transform.GetChild(0).GetComponent<RectTransform>();
            HudWidgets.Anchor(pencil, 1, .5f);
            pencil.anchoredPosition = new Vector2(-13, 0);
            pilotPortrait = new PilotPortraitView(body);
            pilot = Label(edit.transform, "Army pilot name", 15);
            type = Label(body, "Unit type and assignment", 13, HudWidgets.Secondary);
            movement = StatLine("Army movement statistics", "Skill, target movement modifier and movement allowance");
            damage = StatLine("Army damage statistics", "Size, short / medium / long damage and overheat");
            armor = Health(HudIcon.Armor, HudWidgets.Secondary);
            structure = Health(HudIcon.Structure, HudWidgets.Amber);
            abilityPanel = HudWidgets.Rect(body, "Army abilities panel");
            HudWidgets.Surface(abilityPanel, HudWidgets.Graphite).raycastTarget = false;
            abilities = new UnitAbilityTags(abilityPanel, "Army abilities scroll", hint, explain, showScrollbar: true);
        }

        internal void Bind(ArmySlot slot, bool selected, bool expanded, bool trained, string group, string blocked,
            LocalUnitDatabase catalog, float width, CampaignCard campaign = null)
        {
            Root.gameObject.SetActive(true);
            bool newCard = Slot != slot;
            bool resized = width != previousWidth;
            var definition = slot.Definition;
            bool newProfile = shownDefinition != definition || newCard;
            Slot = slot;
            shownDefinition = definition;
            designation.text = slot.DisplayName;
            designation.color = (blocked ?? campaign?.SelectionBlock) == null ? HudWidgets.Ink : HudWidgets.Damage;
            bodySelection.interactable = campaign?.SelectionBlock == null;
            header.targetGraphic.color = selected ? HudWidgets.Title : HudWidgets.Graphite;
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
                bool hasPilot = slot.Pilot != null;
                edit.gameObject.SetActive(hasPilot || campaign?.InForce != null);
                pilotPortrait.Root.gameObject.SetActive(hasPilot);
                edit.interactable = editPilot != null;
                edit.transform.GetChild(0).gameObject.SetActive(editPilot != null);
                string pilotName = slot.Pilot?.DisplayName;
                pilot.text = !hasPilot ? "Unassigned" : string.IsNullOrEmpty(pilotName) ? "Unnamed pilot" : pilotName;
                if (hasPilot) pilotPortrait.Bind(slot.Pilot.Portrait, pilotName, slot.Pilot.FactionBorn);
                var profile = definition?.Profile;
                string officer = slot.Officer == ArmyOfficer.None ? null : slot.Officer.ToString();
                type.text = string.Join(" · ", new[] { profile == null ? "Profile unavailable" : TacticalUnitCard.UnitType(profile), group, officer }
                    .Where(value => !string.IsNullOrEmpty(value)));
                movement.text = !hasPilot ? "" : $"{Mark(HudIcon.Skill)} {slot.Skill}";
                damage.text = "";
                if (profile != null)
                {
                    movement.text += $"  {Mark(HudIcon.Tmm)} {profile.Tmm}  {TacticalUnitCard.MovementStats(definition)}";
                    damage.text = $"{Mark(HudIcon.Size)} {profile.Size}  {TacticalUnitCard.DamageStats(definition)}" +
                        (profile.TracksHeat ? $"  {Mark(HudIcon.Overheat)} {profile.Overheat}" : "");
                }
                if (newProfile || trained != previousTraining || !previouslyExpanded)
                {
                    abilities.Clear();
                    abilities.Add("SUA", profile?.Sua, color: HudWidgets.Amber);
                    abilities.Add("SPA", slot.Training,
                        !trained ? "Pilot abilities are disabled." : profile?.PilotTraining.Restriction, SpaColor);
                    if (newCard) abilities.ResetScroll();
                }

                string asset = slot.DisplayAsset;
                string resolved = MechGameplayVisuals.AssetIdFor(definition, asset);
                string paint = ArmyDraft.RosterPaintFor(slot);
                modelChoice.gameObject.SetActive(campaign == null);
                paintChoice.gameObject.SetActive(campaign == null || this.paint != null);
                modelChoice.interactable = definition != null;
                paintChoice.interactable = resolved != null;
                if (previewId != slot.Id || !ReferenceEquals(previewDefinition, definition) || shownAsset != asset ||
                    shownPaint != paint || shownModelRevision != MechGameplayVisuals.Revision)
                {
                    previewId = slot.Id;
                    previewDefinition = definition;
                    (shownAsset, shownPaint, shownModelRevision) = (asset, paint, MechGameplayVisuals.Revision);
                    string key = definition == null ? null : catalog?.ModelAssetKeyFor(slot.VariantId);
                    preview.Show(PreviewClass(profile), CatalogModelPreview.AssetKey(key,
                        definition != null && slot.DisplayName.StartsWith("Atlas", StringComparison.OrdinalIgnoreCase)),
                        slot.VariantId, slot.DisplayName, profile?.Size ?? 2, resolved, paint);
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
                if (campaign != null)
                {
                    HudWidgets.Place((RectTransform)paintChoice.transform, CardPadding, 5, PictureWidth(width), 22);
                    if (slot.Pilot == null && campaign.InForce == null) HudWidgets.Place(type.rectTransform, StatsX(width), 6, width - StatsX(width) - 8, 24);
                    else HudWidgets.Place(type.rectTransform, StatsX(width), StatTop(0), StatsWidth(width), 19);
                }
                float healthWidth = HealthWidth(width);
                LayoutHealth(armor, definition?.Profile.Armor, healthWidth, HealthTop, HudWidgets.Secondary, campaign?.Condition?.Armor ?? 0);
                LayoutHealth(structure, definition?.Profile.Structure, healthWidth, HealthTop + StatRowHeight, HudWidgets.Amber, campaign?.Condition?.Structure ?? 0);
                if ((newProfile || trained != previousTraining) && !resized && previouslyExpanded) LayoutAbilities(width);
            }
            if (campaign != null) BindCampaign(campaign, width);
            previouslyExpanded = expanded;
            previousTraining = trained;
        }

        private void BindCampaign(CampaignCard data, float width)
        {
            if (offer == null)
            {
                offer = Label(header.transform, "Equipment transaction", 14);
                offer.alignment = TextAlignmentOptions.MidlineRight;
                condition = HudIconGraphic.Create(HudWidgets.Rect(header.transform, "Unit condition"), HudIcon.Structure, 18);
                readiness = HudIconGraphic.Create(HudWidgets.Rect(header.transform, "Deployment eligibility"), HudIcon.Confirm, 18);
                HudWidgets.Anchor(condition.rectTransform, 0, 1);
                HudWidgets.Anchor(readiness.rectTransform, 0, 1);
                condition.name = "Unit condition icon";
                readiness.name = "Deployment eligibility icon";
                Hints(condition, "");
                Hints(readiness, "");
            }
            bool owned = data.Condition != null;
            condition.gameObject.SetActive(owned);
            readiness.gameObject.SetActive(owned);
            offer.gameObject.SetActive(data.Offer != null);
            float right = width - 25;
            if (data.InForce is bool selected)
            {
                if (forceChoice == null)
                {
                    forceChoice = HudWidgets.Button(header.transform, "Force selection", "", () => choose(Slot));
                    Hints(forceChoice.targetGraphic, "");
                }
                forceChoice.name = "Select force unit " + Slot.Id;
                forceChoice.interactable = data.SelectionBlock == null;
                forceChoice.GetComponentInChildren<HudText>().text = selected ? "Remove" : "Add";
                forceChoice.GetComponent<HudHint>().Explanation = data.SelectionBlock ??
                    (selected ? "Remove from the selected force." : "Add to the selected force.");
                right -= 88;
                HudWidgets.Place((RectTransform)forceChoice.transform, right, 3, 84, 30);
            }
            if (data.Offer != null)
            {
                float priceWidth = Mathf.Min(258, width * .41f);
                right -= priceWidth;
                HudWidgets.Place(offer.rectTransform, right, 0, priceWidth, HeaderHeight);
                offer.text = data.Offer;
                offer.color = data.Affordable ? HudWidgets.Ink : HudWidgets.Damage;
            }
            if (owned)
            {
                right -= 51;
                HudWidgets.Place(condition.rectTransform, right, 8, 20, 20);
                HudWidgets.Place(readiness.rectTransform, right + 25, 8, 20, 20);
                condition.color = data.Condition.Damage == CampaignRepairLevel.Fit ? Color.green : HudWidgets.Amber;
                condition.GetComponent<HudHint>().Explanation = "Condition · " + ArmyBuilderView.Readable(data.Condition.Damage.ToString()) +
                    (data.Condition.Job == null ? "" : " · Available " + CampaignWorkshop.MonthText(data.Condition.Job.DueMonth));
                readiness.Icon = data.Block == null ? HudIcon.Confirm : HudIcon.Miss;
                readiness.color = data.Block == null ? Color.green : HudWidgets.Damage;
                readiness.GetComponent<HudHint>().Explanation = data.Block ?? "Eligible to deploy";
            }
            HudWidgets.Place(pv.rectTransform, right - 67, 0, 60, HeaderHeight);
            HudWidgets.Place(designation.rectTransform, CardPadding, 0, right - 77, HeaderHeight);
            header.GetComponent<HudHint>().Explanation = Slot.DisplayName + "\n" + (data.Block ?? data.Offer ?? "Click the card body for details.");
            if (data.InForce.HasValue)
                header.GetComponent<HudHint>().Explanation = Slot.DisplayName + "\n" + (data.SelectionBlock ??
                    (data.InForce.Value ? "Selected for this force." : "Click the card or Add to select."));
            if (data.Offer != null && !data.Affordable)
                header.GetComponent<HudHint>().Explanation += "\nInsufficient funds.";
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
            HudWidgets.Place(designation.rectTransform, CardPadding, 0, width - 93, HeaderHeight);
            HudWidgets.Place(pv.rectTransform, width - 83, 0, 58, HeaderHeight);
            if (!expanded) return;
            HudWidgets.Place(body, 0, HeaderHeight, width, ExpandedHeight - HeaderHeight);
            float left = PictureWidth(width), x = StatsX(width), details = width - x - CardPadding, stats = StatsWidth(width);
            HudWidgets.Place(picture.rectTransform, CardPadding, PreviewBottom - left, left, left);
            HudWidgets.Place((RectTransform)modelChoice.transform, CardPadding, 5, left * .5f - 1, 22);
            HudWidgets.Place((RectTransform)paintChoice.transform, CardPadding + left * .5f + 1, 5, left * .5f - 1, 22);
            HudWidgets.Place((RectTransform)edit.transform, x, 5, details, 26);
            HudWidgets.Place(pilot.rectTransform, CardPadding, 0, details - 31, 26);
            float portrait = PortraitSize(width);
            HudWidgets.Place(pilotPortrait.Root, x + stats + ColumnGap, HealthTop - portrait, portrait, portrait);
            HudWidgets.Place(type.rectTransform, x, StatTop(0), stats, 19);
            HudWidgets.Place(movement.rectTransform, x, StatTop(1), stats, 19);
            HudWidgets.Place(damage.rectTransform, x, StatTop(2), stats, 19);
            LayoutAbilities(width);
        }

        private void LayoutAbilities(float width)
        {
            float x = StatsX(width) + HealthWidth(width) + ColumnGap;
            float pane = Mathf.Max(1, width - x - CardPadding);
            float height = PreviewBottom - DetailTop;
            HudWidgets.Place(abilityPanel, x, DetailTop, pane, height);
            HudWidgets.Place(abilities.Root, 0, 0, pane, height);
            abilities.LayoutThreeLines(pane, height);
        }

        private static float StatTop(int row) => DetailTop + row * 18;
        private static float PictureWidth(float width) => Mathf.Clamp(width * .24f, 72, 128);
        private static float StatsX(float width) => CardPadding + PictureWidth(width) + ColumnGap;
        private static float DetailWidth(float width) => Mathf.Max(1, width - StatsX(width) - CardPadding - 2 * ColumnGap);
        private static float PortraitSize(float width) => Mathf.Min(67, DetailWidth(width) * .25f);
        private static float StatsWidth(float width) => Mathf.Max(1, HealthWidth(width) - ColumnGap - PortraitSize(width));
        private static float HealthWidth(float width)
        {
            float detail = DetailWidth(width);
            float oldPortrait = PortraitSize(width);
            float previousStats = Mathf.Min(226, (detail - oldPortrait) * .57f);
            float expandedAbilities = (detail - previousStats - oldPortrait) * 1.23f;
            // Wide single-force cards still need the full stats column beside the portrait.
            float minimum = Mathf.Min(226, detail - oldPortrait - ColumnGap - 105) + oldPortrait + ColumnGap;
            return Mathf.Max(minimum, detail + ColumnGap - expandedAbilities);
        }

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
            float width, float y, Color color, int damage)
        {
            int count = profileCapacity.GetValueOrDefault();
            float x = StatsX(Root.rect.width), trackWidth = Mathf.Max(1, width - 51);
            row.Icon.gameObject.SetActive(profileCapacity.HasValue);
            row.Value.gameObject.SetActive(profileCapacity.HasValue);
            row.Track.gameObject.SetActive(count > 0);
            int remaining = Math.Max(0, count - damage);
            if (row.Track.Capacity != count || row.Track.Current != remaining) row.Track.Bind(count, remaining, color);
            row.Value.text = remaining.ToString();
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
