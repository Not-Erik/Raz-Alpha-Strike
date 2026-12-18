using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action showRiver, showOverpass, showStreets;
        private Action showStreetShowcase, showWaterShowcase, showUrbanShowcase;

        internal void ConfigureStreets(Action open) => showStreets = open;

        internal void ConfigureShowcases(Action streets, Action water, Action urban) =>
            (showStreetShowcase, showWaterShowcase, showUrbanShowcase) = (streets, water, urban);
        private RectTransform bridgeControls;
        private Button[] bridgeButtons;
        private HudText[] bridgeLabels;
        private BridgeRoutePreference activeBridgePreference;
        private float bridgeControlsWidth;

        internal void ConfigureBridges(Action river, Action overpass, Action<BridgeRoutePreference> choose)
        {
            showRiver = river;
            showOverpass = overpass;
            bridgeControls = Panel("Bridge movement");
            bridgeButtons = new Button[3];
            bridgeLabels = new HudText[3];
            string[] names = { "Auto", "Deck", "Below" };
            string[] hints = { "Choose the cheapest reachable bridge route", "Prefer the elevated deck at a bridge destination",
                "Choose a route below the bridge at its destination" };
            for (int i = 0; i < bridgeButtons.Length; i++)
            {
                var preference = (BridgeRoutePreference)i;
                bridgeButtons[i] = HudWidgets.Button(bridgeControls, $"Bridge {names[i]}", names[i], () => choose(preference));
                bridgeLabels[i] = bridgeButtons[i].GetComponentInChildren<HudText>();
                HintControl(bridgeButtons[i], hints[i]);
            }
            bridgeControls.gameObject.SetActive(false);
        }

        internal void ShowBridgeMovement(MovementPlan plan)
        {
            if (bridgeControls == null) return;
            bool visible = plan?.HasBridgeRouting == true && plan.Active && !plan.ChoosingFacing;
            if (visible == bridgeControls.gameObject.activeSelf &&
                (!visible || activeBridgePreference == plan.BridgePreference && bridgeControlsWidth == width)) return;
            bridgeControls.gameObject.SetActive(visible);
            if (!visible) return;
            activeBridgePreference = plan.BridgePreference;
            LayoutBridgeMovement();
        }

        private void LayoutBridgeMovement()
        {
            if (bridgeControls == null || !bridgeControls.gameObject.activeSelf) return;
            float slot = Mathf.Max(60, touch);
            float top = 92;
            if (urbanControls != null && urbanControls.gameObject.activeSelf) top += touch + 14;
            if (support != null && support.gameObject.activeSelf) top = Mathf.Max(top, 54 + support.rect.height + touch);
            bridgeControlsWidth = width;
            HudWidgets.Place(bridgeControls, 10, top, 3 * (slot + 4) + 4, touch + 8);
            for (int i = 0; i < bridgeButtons.Length; i++)
            {
                HudWidgets.Place((RectTransform)bridgeButtons[i].transform, 4 + i * (slot + 4), 4, slot, touch);
                bridgeLabels[i].color = i == (int)activeBridgePreference ? Amber : HudWidgets.Ink;
            }
        }
    }
}
