using System;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum BattleAction { Ground, Sprint, Jump, Hold, Attack, Next, Skip, Pilot, Hex }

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
            new(BattleAction.Hold, TurnPhase.Movement, 4, "Hold — spend movement without changing position or facing."),
            new(BattleAction.Attack, TurnPhase.Combat, 1, "Attack — declare the selected legal attack (also Space)."),
            new(BattleAction.Next, TurnPhase.Combat, 2, "Next Target — cycle enemies (also Ctrl+Tab)."),
            new(BattleAction.Skip, TurnPhase.Combat, 3, "Skip — pass this unit's attack (also Shift+Space).")
        };
        private readonly Button[] buttons;
        private readonly ActionGlyph[] glyphs;
        private readonly HudHint[] hints;
        private readonly Func<BattleAction, string> reason;
        private readonly Func<BattleAction, bool> execute;
        private readonly Func<MovementMode> mode;
        private readonly RectTransform root;
        private readonly Action<string> explain;
        private TurnPhase phase;
        private float touch = 48;

        internal BattleActionBar(RectTransform root, Func<BattleAction, string> reason, Func<BattleAction, bool> execute,
            Func<MovementMode> mode, Action<string> hint, Action<string> explain)
        {
            this.root = root;
            this.reason = reason;
            this.execute = execute;
            this.mode = mode;
            this.explain = explain;
            buttons = new Button[definitions.Length];
            glyphs = new ActionGlyph[definitions.Length];
            hints = new HudHint[definitions.Length];
            HudWidgets.Anchor(root, 0.5f, 0);
            for (int i = 0; i < definitions.Length; i++)
            {
                Definition item = definitions[i];
                var button = buttons[i] = HudWidgets.Button(root, "Action " + item.Id, "", () => Activate(item, true), label: false);
                var glyph = glyphs[i] = HudWidgets.Rect(button.transform, "Icon").gameObject.AddComponent<ActionGlyph>();
                HudWidgets.Fill(glyph.rectTransform);
                glyph.raycastTarget = false;
                glyph.Icon = item.Id;
                var number = HudWidgets.Label(button.transform, "Hotkey", item.Key.ToString(), 11, HudWidgets.Secondary);
                HudWidgets.Place(number.rectTransform, 4, 1, 12, 16);
                hints[i] = button.gameObject.AddComponent<HudHint>();
                hints[i].Show = hint;
            }
            Layout();
        }

        internal void Layout(float size = 0)
        {
            if (size > 0) touch = size;
            int count = 0;
            for (int i = 0; i < definitions.Length; i++)
            {
                bool visible = definitions[i].Phase == phase;
                buttons[i].gameObject.SetActive(visible);
                if (visible)
                    HudWidgets.Place((RectTransform)buttons[i].transform, 4 + count++ * (touch + 3), 4, touch, touch);
            }
            root.sizeDelta = new Vector2(count * (touch + 3) + 5, touch + 8);
            root.anchoredPosition = new Vector2(0, 10);
            root.gameObject.SetActive(count > 0);
        }

        internal void Refresh(TurnPhase value)
        {
            if (phase != value) { phase = value; Layout(); }
            for (int i = 0; i < definitions.Length; i++)
            {
                var item = definitions[i];
                if (item.Phase != phase) continue;
                string unavailable = reason(item.Id);
                bool selected = (item.Id == BattleAction.Ground && mode() == MovementMode.Ground) ||
                    (item.Id == BattleAction.Sprint && mode() == MovementMode.Sprint) ||
                    (item.Id == BattleAction.Jump && mode() == MovementMode.Jump);
                glyphs[i].color = unavailable != null ? HudWidgets.Secondary : selected ? HudWidgets.Amber : HudWidgets.Ink;
                buttons[i].targetGraphic.color = selected && unavailable == null ?
                    Color.Lerp(HudWidgets.Background, HudWidgets.Amber, 0.15f) : HudWidgets.Background;
                hints[i].Explanation = unavailable ?? item.Tip;
            }
        }

        internal bool Press(int hotkey)
        {
            foreach (var item in definitions)
                if (item.Phase == phase && item.Key == hotkey) return Activate(item, false);
            return false;
        }

        private bool Activate(Definition item, bool showReason)
        {
            if (item.Phase != phase) return false;
            var why = reason(item.Id);
            if (why == null) return execute(item.Id);
            if (showReason) explain(why);
            return false;
        }
    }
}
