using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private RectTransform reactionPanel;
        private HudText reactionTitle, reactionReadout;
        private Button passReaction, useReaction, interceptReaction, cycleReactionRoll;
        private CombatReaction shownReaction;
        private Team? shownCommand;
        private bool shownGenius;
        private Action showReactionFixture;
        private int reactionRoll;

        internal void ConfigureReactions(Action<int, int> respond, Action fixture)
        {
            showReactionFixture = fixture;
            reactionPanel = Panel("Combat reaction");
            reactionTitle = HudWidgets.Label(reactionPanel, "Reaction title", "", 16, Amber);
            reactionReadout = HudWidgets.Label(reactionPanel, "Reaction readout", "", 14);
            reactionReadout.textWrappingMode = TextWrappingModes.Normal;
            passReaction = HudWidgets.Button(reactionPanel, "Decline reaction", "Pass", () => respond(0, reactionRoll));
            useReaction = HudWidgets.Button(reactionPanel, "Use reaction", "Use", () => respond(1, reactionRoll));
            interceptReaction = HudWidgets.Button(reactionPanel, "Spend two PNT", "Intercept · 2", () => respond(2, reactionRoll));
            cycleReactionRoll = HudWidgets.Button(reactionPanel, "Choose point roll", "Next failed point", CycleReactionRoll);
            HintControl(passReaction, "Resolve the attack without spending this reaction.");
            HintControl(useReaction, "Spend this reaction and continue resolution.");
            HintControl(interceptReaction, "Spend two PNT to cancel the missile attack before it rolls.");
            HintControl(cycleReactionRoll, "Select a failed damage-point roll for Weapon Specialist.");
            reactionPanel.gameObject.SetActive(false);
        }

        internal void ShowReaction(CombatReaction reaction, Team? command = null, bool genius = false)
        {
            if (ReferenceEquals(shownReaction, reaction) && shownCommand == command && shownGenius == genius) return;
            shownReaction = reaction;
            shownCommand = command;
            shownGenius = genius;
            reactionPanel.gameObject.SetActive(reaction != null || command.HasValue);
            if (command.HasValue)
            {
                reactionTitle.text = genius ? "Tactical Genius" : "Berserkers";
                reactionReadout.text = genius ? $"{command} · Reroll lost initiative? {turn.AlliedRoll} Allied · {turn.EnemyRoll} Enemy." :
                    $"{command} · Go berserk for the rest of battle? −1 attack TN and −1 TMM (minimum 0).";
                useReaction.GetComponentInChildren<HudText>().text = genius ? "Reroll" : "Go berserk";
                interceptReaction.gameObject.SetActive(false);
                cycleReactionRoll.gameObject.SetActive(false);
                LayoutReaction();
                return;
            }
            if (reaction == null) return;
            reactionRoll = 0;
            if (reaction.Kind == CombatReactionKind.WeaponSpecialist)
                while (reaction.Rolls[reactionRoll].Hit || reaction.Rolls[reactionRoll].FlakNearMiss) reactionRoll++;
            reactionTitle.text = reaction.Kind switch
            {
                CombatReactionKind.PointDefense or CombatReactionKind.ArrowDefense => "Point defense",
                CombatReactionKind.Rams => "RAMS defense",
                CombatReactionKind.Butterfly or CombatReactionKind.CriticalButterfly => "Float Like a Butterfly",
                CombatReactionKind.WeaponSpecialist => "Weapon Specialist",
                _ => "Lucky"
            };
            bool pointDefense = reaction.Kind is CombatReactionKind.PointDefense or CombatReactionKind.ArrowDefense;
            interceptReaction.gameObject.SetActive(pointDefense && reaction.Available >= 2);
            cycleReactionRoll.gameObject.SetActive(reaction.Kind == CombatReactionKind.WeaponSpecialist);
            useReaction.GetComponentInChildren<HudText>().text = pointDefense ? "Defend · 1" : "Use";
            RefreshReactionReadout();
        }

        private void CycleReactionRoll()
        {
            do reactionRoll = (reactionRoll + 1) % shownReaction.Rolls.Count;
            while (shownReaction.Rolls[reactionRoll].Hit || shownReaction.Rolls[reactionRoll].FlakNearMiss);
            RefreshReactionReadout();
        }

        private void RefreshReactionReadout()
        {
            var reaction = shownReaction;
            string roles = reaction.Attacker == null ? reaction.Target.Definition.DisplayName :
                $"{reaction.Attacker.Definition.DisplayName} → {reaction.Target?.Definition.DisplayName ?? "structure"}";
            string dice = reaction.Rolls.Count == 0 ? "" :
                "\n" + string.Join(" · ", reaction.Rolls.Select((roll, index) =>
                    $"{(reaction.Kind == CombatReactionKind.WeaponSpecialist && index == reactionRoll ? "[" : "")}{roll.First}+{roll.Second} / {roll.TargetNumber}{(reaction.Kind == CombatReactionKind.WeaponSpecialist && index == reactionRoll ? "]" : "")}"));
            var outcome = reaction.Weapon?.Outcome(turn.Method);
            string preview = outcome is { } odds
                ? $" · {odds.DamageChance:P1} damage · {DamageRange(odds.MinimumDamage, odds.MaximumDamage)}" : "";
            reactionReadout.text = $"{reaction.Unit.Team} · {reaction.Unit.Definition.DisplayName}\n" +
                $"{roles} · {(reaction.CriticalRoll ?? $"TN {reaction.Number}")}{preview}{dice}";
            LayoutReaction();
        }

        private void LayoutReaction()
        {
            if (reactionPanel == null || !reactionPanel.gameObject.activeSelf) return;
            float span = Mathf.Min(width - 24, 404);
            HudWidgets.Place(reactionTitle.rectTransform, 7, 4, span - 14, 23);
            HudWidgets.Place(reactionReadout.rectTransform, 7, 27, span - 14, 0);
            float textHeight = Mathf.Max(40, reactionReadout.preferredHeight);
            HudWidgets.Place(reactionReadout.rectTransform, 7, 27, span - 14, textHeight);
            float y = textHeight + 32;
            float buttonWidth = (span - 20) / 3;
            HudWidgets.Place((RectTransform)passReaction.transform, 6, y, buttonWidth, touch);
            HudWidgets.Place((RectTransform)useReaction.transform, 10 + buttonWidth, y, buttonWidth, touch);
            HudWidgets.Place((RectTransform)interceptReaction.transform, 14 + 2 * buttonWidth, y, buttonWidth, touch);
            HudWidgets.Place((RectTransform)cycleReactionRoll.transform, 14 + 2 * buttonWidth, y, buttonWidth, touch);
            HudWidgets.Place(reactionPanel, (width - span) / 2, 12, span, y + touch + 6);
        }
    }
}
