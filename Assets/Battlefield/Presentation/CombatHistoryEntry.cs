using System;
using System.Text;
using System.Text.RegularExpressions;
using static AlphaStrike.Battlefield.HudIcons;

namespace AlphaStrike.Battlefield
{
    internal readonly struct CombatHistoryEntry
    {
        private static readonly Regex DicePair = new(@"(?<!\d)([1-6])\+([1-6])(?!\d)", RegexOptions.CultureInvariant);
        private static readonly Regex InitiativeRoll = new(@"(?<=Allied )\d+(?=, Enemy)|(?<=Enemy )\d+", RegexOptions.CultureInvariant);
        internal readonly string Full;
        internal readonly string Compact;

        internal CombatHistoryEntry(string full, string compact)
        {
            Full = full;
            Compact = compact;
        }

        internal static CombatHistoryEntry From(string full, AttackResult attack)
        {
            if (attack == null) return new CombatHistoryEntry(full, CompactEvent(full));
            var declaration = attack.Declaration;
            string attacker = declaration.Attacker.Definition.DisplayName;
            string target = declaration.Target?.Definition.DisplayName ?? declaration.Building?.ToOffset().ToString();
            string action = declaration.Physical.HasValue ? declaration.Physical.Value.Kind.ToString() :
                declaration.Weapon.Mode == WeaponMode.Direct ? "" : declaration.Weapon.Mode.ToString();
            var text = new StringBuilder($"{attacker} {Mark(HudIcon.Combat)}");
            if (action.Length > 0) text.Append(' ').Append(action);
            if (target != null) text.Append(" → ").Append(target);
            int hits = 0;
            var rolls = new StringBuilder();
            foreach (var roll in attack.Rolls)
            {
                if (roll.Hit || roll.FlakNearMiss) hits++;
                string type = roll.Designation switch
                {
                    WeaponRollKind.Flak => " FLK",
                    WeaponRollKind.Heat => " HT",
                    WeaponRollKind.SpecialAmmunition => " AMMO",
                    _ => ""
                };
                if (rolls.Length > 0) rolls.Append("  ·  ");
                rolls.Append(Dice($"{roll.First}\u00A0+\u00A0{roll.Second}")).Append(type);
            }
            int misses = attack.Rolls.Count - hits;
            if (hits > 0) text.Append($" · {Mark(HudIcon.Hit)} {hits}");
            if (misses > 0) text.Append($" · {Mark(HudIcon.Miss)} {misses}");
            if (attack.TargetDamage > 0) text.Append($" · {Mark(HudIcon.Damage)} {attack.TargetDamage}");
            if (attack.TargetHeat > 0) text.Append($" · {Mark(HudIcon.Heat)} {attack.TargetHeat}");
            if (attack.SelfDamage > 0) text.Append($" · self {Mark(HudIcon.Damage)} {attack.SelfDamage}");
            if (attack.Checks != CriticalTrigger.None || attack.SelfChecks != CriticalTrigger.None)
                text.Append($" · {Mark(HudIcon.Critical)}");
            if (attack.MinimalDie is { } minimal) rolls.Append($"  ·  0* {Dice(minimal.ToString())}");
            if (attack.FlakMinimalDie is { } flak) rolls.Append($"  ·  FLK 0* {Dice(flak.ToString())}");
            if (rolls.Length > 0) text.AppendLine().Append(rolls);
            return new CombatHistoryEntry(full, text.ToString());
        }

        private static string CompactEvent(string message)
        {
            if (message.Contains(" initiative ", StringComparison.Ordinal))
                return FormatDice(message.Replace(" initiative • ", $" {Mark(HudIcon.Dice)} initiative ", StringComparison.Ordinal));
            return FormatDice(message
                .Replace(" held at ", $" {Mark(HudIcon.Hold)} ", StringComparison.Ordinal)
                .Replace(" skips its attack at ", $" {Mark(HudIcon.Skip)} ", StringComparison.Ordinal)
                .Replace(" skips movement", $" {Mark(HudIcon.Skip)} {Mark(HudIcon.Movement)}", StringComparison.Ordinal)
                .Replace(" declares ", $" {Mark(HudIcon.Combat)} ", StringComparison.Ordinal)
                .Replace(" against ", " → ", StringComparison.Ordinal)
                .Replace(" TAG ", $" {Mark(HudIcon.Tag)} ", StringComparison.Ordinal)
                .Replace(" Narc ", $" {Mark(HudIcon.Narc)} ", StringComparison.Ordinal)
                .Replace(" damage ", $" {Mark(HudIcon.Damage)} ", StringComparison.Ordinal)
                .Replace(" heat ", $" {Mark(HudIcon.Heat)} ", StringComparison.Ordinal)
                .Replace(" boards ", $" {Mark(HudIcon.Transport)} → ", StringComparison.Ordinal)
                .Replace(" hit ", $" {Mark(HudIcon.Hit)} ", StringComparison.Ordinal)
                .Replace(" missed", $" {Mark(HudIcon.Miss)}", StringComparison.Ordinal)
                .Replace(" misses", $" {Mark(HudIcon.Miss)}", StringComparison.Ordinal)
                .Replace('\n', ' '));
        }

        internal static string FormatDice(string message)
        {
            if (message.Contains(" initiative ", StringComparison.Ordinal))
                return InitiativeRoll.Replace(message, match => Dice(match.Value));
            return DicePair.Replace(message, match => Dice($"{match.Groups[1].Value}\u00A0+\u00A0{match.Groups[2].Value}"));
        }

        private static string Dice(string value) => $"<size=18><b><color=#FFFFFF>{value}</color></b></size>";
    }
}
