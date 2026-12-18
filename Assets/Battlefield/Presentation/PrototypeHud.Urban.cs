using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action showUrban, showUrbanFire;
        private RectTransform urbanControls;
        private Button roof, floor, inside;
        private HudText floorCaption;
        private MovementPlan urbanPlan;
        private int urbanHeight;

        internal void ConfigureUrban(Action scenario, Action fireScenario, Action<int?> choose)
        {
            showUrban = scenario;
            showUrbanFire = fireScenario;
            urbanControls = Panel("Building movement");
            inside = HudWidgets.Button(urbanControls, "Interior movement", "Inside", () => choose(null));
            roof = HudWidgets.Button(urbanControls, "Roof movement", "Roof", () => choose(int.MaxValue));
            floor = HudWidgets.Button(urbanControls, "Interior floor", "Floor", () =>
            {
                int selected = urbanPlan?.RequestedBuildingLevel ?? 0;
                choose(selected >= urbanHeight - 1 ? 1 : selected + 1);
            });
            floorCaption = floor.GetComponentInChildren<HudText>();
            HintControl(inside, "Move at ground level or into the building");
            HintControl(roof, "Choose a rooftop as the final waypoint");
            HintControl(floor, "Cycle interior floor for infantry or battle armor");
            urbanControls.gameObject.SetActive(false);
        }

        internal void ShowUrban(MovementPlan plan, int height)
        {
            bool show = height > 0 && plan is { Active: true, IsFlight: false, BuildingLevelLocked: false, ChoosingFacing: false } &&
                plan.Mode != MovementMode.Sprint && plan.Unit.Definition.Profile is { } profile && (profile.IsMech || profile.IsInfantry);
            if (!show)
            {
                urbanControls.gameObject.SetActive(false);
                urbanPlan = null;
                return;
            }
            urbanPlan = plan;
            urbanHeight = height;
            bool hasFloor = plan.Mode == MovementMode.Ground && plan.Unit.Definition.Profile.IsInfantry && height > 1;
            floor.gameObject.SetActive(hasFloor);
            int? level = plan.RequestedBuildingLevel;
            floorCaption.text = level.HasValue && level != int.MaxValue ? $"Floor {level}" : "Floor";
            inside.GetComponentInChildren<HudText>().color = level.HasValue ? HudWidgets.Ink : Amber;
            roof.GetComponentInChildren<HudText>().color = level == int.MaxValue ? Amber : HudWidgets.Ink;
            floorCaption.color = level.HasValue && level != int.MaxValue ? Amber : HudWidgets.Ink;
            urbanControls.gameObject.SetActive(true);
            LayoutUrban();
        }

        private void LayoutUrban()
        {
            if (urbanControls == null || !urbanControls.gameObject.activeSelf) return;
            float slot = Mathf.Max(62, touch);
            float top = Mathf.Max(92, support != null && support.gameObject.activeSelf ? 48 + support.rect.height : 0);
            HudWidgets.Place(urbanControls, 10, top, (floor.gameObject.activeSelf ? 3 : 2) * (slot + 4) + 4, touch + 8);
            HudWidgets.Place((RectTransform)inside.transform, 4, 4, slot, touch);
            HudWidgets.Place((RectTransform)roof.transform, slot + 8, 4, slot, touch);
            HudWidgets.Place((RectTransform)floor.transform, 2 * slot + 12, 4, slot, touch);
        }
    }
}
