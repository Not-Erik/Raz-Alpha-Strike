using System;
using System.Text;
using static AlphaStrike.Battlefield.HudIcons;

namespace AlphaStrike.Battlefield
{
    internal readonly struct CombatHistoryEntry
    {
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
            if (attack.Rolls.Count > 0) text.Append(' ').Append(Mark(HudIcon.Dice));
            foreach (var roll in attack.Rolls)
            {
                HudIcon outcome = roll.Hit || roll.FlakNearMiss || roll.AmmunitionNearHit ? HudIcon.Hit : HudIcon.Miss;
                string type = roll.Designation switch
                {
                    WeaponRollKind.Flak => " FLK",
                    WeaponRollKind.Heat => " HT",
                    WeaponRollKind.SpecialAmmunition => " AMMO",
                    _ => ""
                };
                text.Append($" {roll.First}+{roll.Second} {Mark(outcome)}{type}");
            }
            if (attack.MinimalDie is { } minimal) text.Append($" · 0* {minimal}");
            if (attack.FlakMinimalDie is { } flak) text.Append($" · FLK 0* {flak}");
            if (attack.TargetDamage > 0) text.Append($" · {Mark(HudIcon.Damage)} {attack.TargetDamage}");
            if (attack.TargetHeat > 0) text.Append($" · {Mark(HudIcon.Heat)} {attack.TargetHeat}");
            if (attack.SelfDamage > 0) text.Append($" · self {Mark(HudIcon.Damage)} {attack.SelfDamage}");
            if (attack.Checks != CriticalTrigger.None || attack.SelfChecks != CriticalTrigger.None)
                text.Append($" · {Mark(HudIcon.Critical)}");
            return new CombatHistoryEntry(full, text.ToString());
        }

        private static string CompactEvent(string message)
        {
            if (message.Contains(" initiative ", StringComparison.Ordinal))
                return message.Replace(" initiative • ", $" {Mark(HudIcon.Dice)} initiative ", StringComparison.Ordinal);
            return message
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
                .Replace('\n', ' ');
        }
    }
}
