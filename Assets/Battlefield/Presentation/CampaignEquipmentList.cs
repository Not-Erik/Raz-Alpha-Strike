using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignCard
    {
        internal ArmySlot Slot;
        internal WorkshopUnit Condition;
        internal string Block, Offer, Source;
        internal bool? InForce;
        internal string SelectionBlock;
        internal bool Affordable = true;
        internal CampaignEconomyOrder Order;

        internal static CampaignCard Owned(CampaignState state, CampaignUnit unit, CampaignPersonnel personnel,
            WorkshopLedger workshop, LocalUnitDatabase catalog)
        {
            string block = personnel.PrepareTrackPilot(state, unit.Id, out var definition, out var pilot);
            var person = state.Pilots.FirstOrDefault(row => row.Id == unit.PilotId);
            if (person.Id != Guid.Empty)
            {
                pilot ??= personnel.Identity(state, person);
                if (CampaignPersonnel.Read(state).Find(person.Id)?.Wounds >= 3) block ??= "The crew needs treatment.";
            }
            if (definition == null) personnel.Definition(unit, pilot?.Skill ?? 4, out definition);
            if (catalog.GetHistoricalAvailability(unit.VariantId, state.Month / 100) != HistoricalAvailability.ListedInEra)
                block ??= "Unavailable in this era.";
            var slot = new ArmySlot(unit.Id, unit.VariantId, definition?.DisplayName ?? unit.VariantId, pilot)
            {
                Officer = state.CommanderId == unit.PilotId && unit.PilotId.HasValue ? ArmyOfficer.Commander : ArmyOfficer.None,
                ModelAsset = unit.ModelId, PaintScheme = unit.PaintSchemeId,
                PaintAsset = unit.PaintAssetId ?? (unit.PaintSchemeId == null ? null : MechGameplayVisuals.AssetIdFor(definition, unit.ModelId))
            };
            slot.Update(definition, SpecialMunitions.None, ArtilleryAmmo.Standard);
            return new CampaignCard { Slot = slot, Condition = CampaignWorkshop.Unit(state, workshop, unit), Block = block };
        }

        internal static CampaignCard Stock(LocalUnitDatabase catalog, Guid id, string variant)
        {
            catalog.TryCreateDefinition(variant, 4, out var definition, out _, applyCutoff: false);
            var slot = new ArmySlot(id, variant, definition?.DisplayName ?? variant, null);
            slot.Update(definition, SpecialMunitions.None, ArtilleryAmmo.Standard);
            return new CampaignCard { Slot = slot };
        }
    }

    internal sealed class CampaignEquipmentList
    {
        private readonly ArmyCardGrid grid;
        private readonly LocalUnitDatabase catalog;
        private readonly UnitRangeFilters ranges;
        private readonly TMP_InputField search;
        private readonly HudText summary;
        private readonly Action<CampaignCard> selected;
        private readonly bool multiple;
        private readonly UnitCatalogQuery query = new();
        private IReadOnlyList<CampaignCard> source = Array.Empty<CampaignCard>();
        private List<CampaignCard> visible = new();
        private CampaignCrewSpecialty? category;
        private Guid current;

        internal CampaignEquipmentList(RectTransform panel, LocalUnitDatabase catalog, Action<CampaignCard> select,
            Action<ArmySlot> paint = null, bool multiple = false)
        {
            this.catalog = catalog;
            this.multiple = multiple;
            selected = select;
            summary = HudWidgets.Label(panel, "Equipment filter status", "", 14, HudWidgets.Secondary);
            Span(summary.rectTransform, .53f, 1, 39, 30);
            search = HudWidgets.Input(panel, "Equipment search", "Search by unit or SUA", _ => Filter(true));
            Span((RectTransform)search.transform, 0, .42f, 39, 30);
            var reset = HudWidgets.Button(panel, "Reset equipment filters", "Reset", () =>
            {
                search.SetTextWithoutNotify("");
                ranges.Reset();
                Filter(true);
            });
            Span((RectTransform)reset.transform, .42f, .53f, 39, 30);
            ranges = new UnitRangeFilters(panel, () => Filter(true));
            for (int i = 0; i < ranges.Rows.Count; i++) Span(ranges.Rows[i], i / 5f, (i + 1) / 5f, 72, 32);
            CrewTabs(panel, 107, name => { category = name; Filter(true); });
            grid = new ArmyCardGrid(panel, catalog, slot => Select(slot.Id), null,
                hint => summary.text = hint ?? CountLabel(), hint => summary.text = hint ?? CountLabel(), paint: paint);
            grid.Root.anchorMin = new Vector2(0, 0);
            grid.Root.anchorMax = new Vector2(.65f, 1);
            grid.Root.offsetMin = new Vector2(6, 6);
            grid.Root.offsetMax = new Vector2(-5, -143);
            grid.Root.gameObject.AddComponent<CampaignGridLayout>().Grid = grid;
        }

        internal static void Span(RectTransform rect, float left, float right, float y, float height)
        {
            rect.anchorMin = new Vector2(left, 1);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(5, -y - height);
            rect.offsetMax = new Vector2(-5, -y);
        }

        internal static void CrewTabs(RectTransform parent, float y, Action<CampaignCrewSpecialty?> select)
        {
            var types = new CampaignCrewSpecialty?[] { null, CampaignCrewSpecialty.Mech, CampaignCrewSpecialty.GroundVehicle,
                CampaignCrewSpecialty.Vtol, CampaignCrewSpecialty.Infantry, CampaignCrewSpecialty.BattleArmor };
            var buttons = new Button[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                int index = i;
                string label = types[i] == null ? "All" : types[i] == CampaignCrewSpecialty.Vtol ? "VTOL" :
                    ArmyBuilderView.Readable(types[i].ToString());
                buttons[i] = HudWidgets.Button(parent, "Category " + label, label, () =>
                {
                    foreach (var button in buttons) button.targetGraphic.color = HudWidgets.Background;
                    buttons[index].targetGraphic.color = HudWidgets.Title;
                    select(types[index]);
                });
                Span((RectTransform)buttons[i].transform, i / 6f, (i + 1) / 6f, y, 31);
            }
            buttons[0].targetGraphic.color = HudWidgets.Title;
        }

        internal void Bind(IReadOnlyList<CampaignCard> rows, Guid selection, bool reset = false)
        {
            source = rows;
            current = selection;
            Filter(reset);
        }

        private string CountLabel() => $"{visible.Count} / {source.Count} units";

        private void Filter(bool reset)
        {
            string term = search.text.Trim();
            bool valid = ranges.Read(query);
            visible = valid ? source.Where(row =>
                (category == null || row.Slot.Definition != null &&
                    CampaignPersonnel.Specialty(row.Slot.Definition.Profile.Kind) == category) &&
                (Matches(row, term) ||
                    row.Slot.Definition == null && term.Length == 0 && ranges.Empty)).ToList() : new();
            summary.text = valid ? CountLabel() : "Check minimum and maximum values.";
            if (multiple) grid.BindEquipment(visible, null, reset);
            else Select(current, reset);
        }

        private bool Matches(CampaignCard row, string term)
        {
            // The card renders a complete designation, which can span multiple catalog fields.
            query.Search = row.Slot.DisplayName?.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ? "" : term;
            return catalog.MatchesEquipment(row.Slot.VariantId, query, row.Slot.Pv);
        }

        private void Select(Guid id, bool reset = false)
        {
            if (multiple)
            {
                var card = visible.FirstOrDefault(row => row.Slot.Id == id);
                if (card == null || card.SelectionBlock != null) return;
                selected(card);
                grid.BindEquipment(visible, null, false);
                return;
            }
            var entry = visible.FirstOrDefault(row => row.Slot.Id == id) ?? visible.FirstOrDefault();
            current = entry?.Slot.Id ?? Guid.Empty;
            grid.BindEquipment(visible, entry?.Slot, reset);
            selected(entry);
        }
    }

    internal sealed class CampaignGridLayout : MonoBehaviour
    {
        internal ArmyCardGrid Grid;
        private void OnRectTransformDimensionsChange() => Grid?.ResizeEquipment();
    }
}
