using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private DatabaseModelPicker rosterModelPicker;
        internal Action<string, string, string, Action<string>, Team, float> RosterPainter { get; set; }

        internal void EditUnitModel(ArmySlot slot)
        {
            if (slot?.Definition == null) return;
            rosterModelPicker ??= new DatabaseModelPicker(root);
            rosterModelPicker.Open(slot.ModelAsset ?? slot.Definition.VisualAsset, asset =>
            {
                slot.ModelAsset = asset;
                Changed();
            });
        }

        internal void PaintUnit(ArmySlot slot, Team team)
        {
            string asset = MechGameplayVisuals.AssetIdFor(slot?.Definition, slot?.ModelAsset);
            if (asset == null || RosterPainter == null)
            {
                ShowHint("Assign an installed model to paint this unit.");
                return;
            }

            string saved = ArmyDraft.RosterPaintFor(slot);
            RosterPainter(asset, saved, "Unit-" + Guid.NewGuid().ToString("N"), scheme =>
            {
                slot.PaintAsset = asset;
                slot.PaintScheme = scheme;
                MechGameplayVisuals.InvalidateSavedVisuals();
            }, team, slot.Definition.Profile.Kind == UnitKind.BattleMech
                ? MechGameplayVisuals.HeightMm(slot.Definition.Id, slot.Definition.Profile.Size) : 0);
        }

        internal void RefreshModelViews() => Refresh();
    }

    internal sealed partial class ArmyDraft
    {
        internal void ReprojectCatalog()
        {
            foreach (var slot in slots)
            {
                string blocked = Project(slot.VariantId, slot.Skill, slot.Training.ToArray(),
                    slot.Munitions, slot.Artillery, out var definition);
                slot.Update(definition, slot.Munitions, slot.Artillery, blocked);
            }
        }
    }
}
