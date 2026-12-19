using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum BattleAction { Ground, Sprint, Jump, Hold, Attack, Next, Skip, Pilot, Charge, Dfa, Physical, Load, Unload, FinishTransport, Menu, EndPhase, Elevation, HitTheDeck, DigIn, HullDown, Swim, Withdraw, MissionScan, MissionCapture }

    internal sealed class BattleActionBar
    {
        private readonly struct Definition
        {
            internal readonly BattleAction Id;
            internal readonly TurnPhase Phase;
            internal readonly int Key;
            internal readonly string Tip;
            internal Definition(BattleAction id, TurnPhase phase, int key, string tip)
            { Id = id; Phase = phase; Key = key; Tip = tip; }
        }

        private readonly Definition[] definitions =
        {
            new(BattleAction.Ground, TurnPhase.Movement, 1, "Ground — plan terrain-costed waypoints."),
            new(BattleAction.Sprint, TurnPhase.Movement, 2, "Sprint — 1.5× ground MV, rounded up. No attacks or other actions."),
            new(BattleAction.Jump, TurnPhase.Movement, 3, "Jump — choose a legal landing directly."),
            new(BattleAction.Swim, TurnPhase.Movement, 0, "UMU Swim. Stay in water and cycle the destination depth with the elevation control."),
            new(BattleAction.Hold, TurnPhase.Movement, 4, "Hold — stay in place. VTOLs can adjust altitude in place, then confirm with Hold again or Space."),
            new(BattleAction.Charge, TurnPhase.Movement, 5, "Charge (V with Ground). Choose a reachable contact hex, then an enemy."),
            new(BattleAction.Dfa, TurnPhase.Movement, 6, "DFA (V with Jump). Choose a reachable contact hex, then an enemy."),
            new(BattleAction.Load, TurnPhase.Movement, 7, "Load into a building or carrier. Press again to change the choice."),
            new(BattleAction.Unload, TurnPhase.Movement, 8, "Exit a building or unload a passenger. Press again to change the choice."),
            new(BattleAction.FinishTransport, TurnPhase.Movement, 9, "Finish unloading and continue the turn."),
            new(BattleAction.HullDown, TurnPhase.Movement, 0, "Reserve a hull down attempt. Repeat to add retries or clear the order. Confirm movement normally."),
            new(BattleAction.HitTheDeck, TurnPhase.Movement, 0, "Hit the deck. Stay in this hex for +1 incoming attack TN."),
            new(BattleAction.DigIn, TurnPhase.Movement, 0, "Dig in. Spend this turn creating fieldworks."),
            new(BattleAction.Withdraw, TurnPhase.Movement, 0, "Exit the battlefield from this edge. Mission extraction costs 2 inches."),
            new(BattleAction.MissionCapture, TurnPhase.Movement, 0, "Capture an adjacent crippled enemy."),
            new(BattleAction.Elevation, TurnPhase.Movement, 0, "Cycle destination elevation. Keyboard: the key immediately left of 1."),
            new(BattleAction.Attack, TurnPhase.Combat, 1, "Attack — declare the selected legal attack (also Space)."),
            new(BattleAction.Next, TurnPhase.Combat, 2, "Next Target — cycle enemies (also Ctrl+Tab)."),
            new(BattleAction.Physical, TurnPhase.Combat, 3, "Melee (V) — select an enemy in physical range and arc."),
            new(BattleAction.Skip, TurnPhase.Combat, 4, "Skip — pass this unit's attack (also Shift+Space)."),
            new(BattleAction.MissionScan, TurnPhase.Combat, 0, "Scan a unit or site. Results arrive at End of the next turn.")
        };
        private readonly Button[] buttons;
        private readonly Graphic[] glyphs;
        private readonly HudHint[] hints;
        private readonly Func<BattleAction, string> reason;
        private readonly Func<BattleAction, bool> execute;
        private readonly Func<BattleAction, bool> selectedAction;
        private bool jumpVisible, physicalVisible, groundVisible, chargeVisible, dfaVisible, actingUnitSelected;
        private bool loadVisible, unloadVisible, finishVisible, elevationVisible, deckVisible, digVisible, hullVisible, swimVisible;
        private readonly RectTransform root;
        private readonly Button specialToggle;
        private readonly RawImage specialChevron;
        private readonly Action<string> explain;
        private TurnPhase phase;
        private float touch = 48;

        internal BattleActionBar(RectTransform root, Func<BattleAction, string> reason, Func<BattleAction, bool> execute,
            Func<BattleAction, bool> selectedAction, Action<string> hint, Action<string> explain, Action toggleSpecial)
        {
            this.root = root;
            this.reason = reason;
            this.execute = execute;
            this.selectedAction = selectedAction;
            this.explain = explain;
            buttons = new Button[definitions.Length];
            glyphs = new Graphic[definitions.Length];
            hints = new HudHint[definitions.Length];
            HudWidgets.Anchor(root, 0.5f, 0);
            for (int i = 0; i < definitions.Length; i++)
            {
                Definition item = definitions[i];
                var button = buttons[i] = HudWidgets.Button(root, "Action " + item.Id, "", () => Activate(item, true), label: false);
                glyphs[i] = CreateIcon(button.transform, item.Id);
                if (item.Key > 0 || item.Id == BattleAction.Elevation)
                {
                    var number = HudWidgets.Label(button.transform, "Hotkey", item.Id == BattleAction.Elevation ? "'" : item.Key.ToString(), 11, HudWidgets.Secondary);
                    HudWidgets.Place(number.rectTransform, 4, 1, 12, 16);
                }
                hints[i] = button.gameObject.AddComponent<HudHint>();
                hints[i].Show = hint;
            }
            specialToggle = HudWidgets.Button(root, "Toggle special actions", "", toggleSpecial, label: false);
            specialChevron = HudWidgets.Lucide(specialToggle.transform, "chevron-right");
            specialChevron.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
            var specialHint = specialToggle.gameObject.AddComponent<HudHint>();
            specialHint.Show = hint;
            specialHint.Explanation = "Toggle special actions";
            Layout();
        }

        internal void SetSpecialExpanded(bool expanded, bool available)
        {
            specialChevron.rectTransform.localRotation = Quaternion.Euler(0, 0, expanded ? -90 : 90);
            specialToggle.interactable = available;
            specialChevron.color = !available ? new Color(1, 1, 1, 0.38f) : expanded ? HudWidgets.Amber : Color.white;
        }

        internal static Graphic CreateIcon(Transform parent, BattleAction action)
        {
            if (action == BattleAction.Swim) return HudIconGraphic.Create(parent, HudIcon.Water);
            var rect = HudWidgets.Rect(parent, "Icon");
            string name = action switch
            {
                BattleAction.Ground => "chevron-right",
                BattleAction.Sprint => "chevrons-right",
                BattleAction.Charge or BattleAction.Dfa => "charge",
                BattleAction.Physical => "boxing-glove",
                BattleAction.Skip => "skip-forward",
                BattleAction.FinishTransport => "check",
                _ => null
            };
            if (name == null)
            {
                HudWidgets.Fill(rect);
                var glyph = rect.gameObject.AddComponent<ActionGlyph>();
                glyph.Icon = action;
                glyph.raycastTarget = false;
                return glyph;
            }

            HudWidgets.Anchor(rect, 0.5f, 0.5f);
            rect.sizeDelta = new Vector2(24, 24);
            if (action == BattleAction.Dfa) rect.localRotation = Quaternion.Euler(0, 0, -90);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("Lucide/" + name);
            image.raycastTarget = false;
            return image;
        }

        internal void Layout(float size = 0)
        {
            if (size > 0) touch = size;
            int count = 0;
            for (int i = 0; i < definitions.Length; i++)
            {
                bool visible = Visible(definitions[i]);
                buttons[i].gameObject.SetActive(visible);
                if (visible)
                    HudWidgets.Place((RectTransform)buttons[i].transform, 4 + count++ * (touch + 3), 4, touch, touch);
            }
            bool showToggle = phase == TurnPhase.Combat && actingUnitSelected;
            specialToggle.gameObject.SetActive(showToggle);
            if (showToggle)
                HudWidgets.Place((RectTransform)specialToggle.transform, 4 + count++ * (touch + 3), 4, touch, touch);
            root.sizeDelta = new Vector2(count * (touch + 3) + 5, touch + 8);
            root.gameObject.SetActive(count > 0);
        }

        private bool withdrawVisible, scanVisible, captureVisible;

        internal void Refresh(TurnPhase value, bool canJump, bool canMelee, bool show,
            bool ground, bool charge, bool dfa, bool antiMech)
        {
            bool load = value == TurnPhase.Movement && reason(BattleAction.Load) == null;
            bool unload = value == TurnPhase.Movement && reason(BattleAction.Unload) == null;
            bool finish = value == TurnPhase.Movement && reason(BattleAction.FinishTransport) == null;
            bool elevation = value == TurnPhase.Movement && reason(BattleAction.Elevation) == null;
            bool deck = value == TurnPhase.Movement && reason(BattleAction.HitTheDeck) == null;
            bool dig = value == TurnPhase.Movement && reason(BattleAction.DigIn) == null;
            bool hull = value == TurnPhase.Movement && reason(BattleAction.HullDown) == null;
            bool withdraw = value == TurnPhase.Movement && reason(BattleAction.Withdraw) == null;
            bool scan = value == TurnPhase.Combat && reason(BattleAction.MissionScan) == null;
            bool capture = value == TurnPhase.Movement && reason(BattleAction.MissionCapture) == null;
            bool swim = value == TurnPhase.Movement && reason(BattleAction.Swim) == null;
            if (scanVisible != scan || captureVisible != capture || withdrawVisible != withdraw || swimVisible != swim || hullVisible != hull || deckVisible != deck || digVisible != dig || elevationVisible != elevation || loadVisible != load || unloadVisible != unload || finishVisible != finish || phase != value || jumpVisible != canJump || physicalVisible != canMelee || actingUnitSelected != show ||
                groundVisible != ground || chargeVisible != charge || dfaVisible != dfa)
            {
                phase = value;
                swimVisible = swim;
                withdrawVisible = withdraw;
                scanVisible = scan;
                captureVisible = capture;
                loadVisible = load;
                unloadVisible = unload;
                finishVisible = finish;
                elevationVisible = elevation;
                deckVisible = deck;
                digVisible = dig;
                hullVisible = hull;
                jumpVisible = canJump;
                physicalVisible = canMelee;
                groundVisible = ground;
                chargeVisible = charge;
                dfaVisible = dfa;
                actingUnitSelected = show;
                Layout();
            }
            for (int i = 0; i < definitions.Length; i++)
            {
                var item = definitions[i];
                if (item.Phase != phase) continue;
                string unavailable = reason(item.Id);
                bool selected = selectedAction(item.Id);
                glyphs[i].color = unavailable != null ? new Color(1, 1, 1, 0.38f) : selected ? HudWidgets.Amber : Color.white;
                buttons[i].targetGraphic.color = selected && unavailable == null ?
                    Color.Lerp(HudWidgets.Background, HudWidgets.Amber, 0.15f) : HudWidgets.Background;
                hints[i].Explanation = unavailable ?? (antiMech && item.Id == BattleAction.Physical
                    ? "Anti-Mech (V) — attack a ground unit in contact." : item.Tip);
            }
        }

        internal bool Press(int hotkey)
        {
            foreach (var item in definitions)
                if (Visible(item) && item.Key == hotkey) return Activate(item, false);
            return false;
        }

        private bool Visible(Definition item) => actingUnitSelected && item.Phase == phase &&
            (item.Id switch
            {
                BattleAction.Withdraw => withdrawVisible,
                BattleAction.MissionScan => scanVisible,
                BattleAction.MissionCapture => captureVisible,
                BattleAction.Jump => jumpVisible,
                BattleAction.Swim => swimVisible,
                BattleAction.Ground or BattleAction.Sprint => groundVisible,
                BattleAction.Charge => chargeVisible,
                BattleAction.Dfa => dfaVisible,
                BattleAction.Physical => physicalVisible,
                BattleAction.Load => loadVisible,
                BattleAction.Unload => unloadVisible,
                BattleAction.FinishTransport => finishVisible,
                BattleAction.Elevation => elevationVisible,
                BattleAction.HullDown => hullVisible,
                BattleAction.HitTheDeck => deckVisible,
                BattleAction.DigIn => digVisible,
                _ => true
            });

        private bool Activate(Definition item, bool showReason)
        {
            if (!Visible(item)) return false;
            var why = reason(item.Id);
            if (why == null) return execute(item.Id);
            if (showReason) explain(why);
            return false;
        }
    }
}
