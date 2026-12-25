using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    internal static class WeaponOdds
    {
        private sealed class Workspace
        {
            internal readonly Dictionary<(int Damage, int Flak, int Heat), double> Distribution = new();
            internal readonly Dictionary<(int Damage, int Flak, int Heat), double> First = new();
            internal readonly Dictionary<(int Damage, int Flak, int Heat), double> Second = new();
        }

        [ThreadStatic] private static Workspace scratch;

        internal static AttackOdds Calculate(AttackPreview preview, AttackMethod method, Span<double> damageBins = default,
            Span<double> heatBins = default)
        {
            var workspace = scratch ??= new Workspace();
            var distribution = workspace.Distribution;
            distribution.Clear();
            double hit = preview.PointHitChance;
            double flak = CombatGeometry.SuccessfulRolls(preview.Number - 2) / 36.0;
            if (method == AttackMethod.Standard)
            {
                double near = preview.FlakAvailable ? flak - hit : 0;
                double specialist = preview.WeaponSpecialist && !preview.FlakAvailable
                    ? Math.Max(0, CombatGeometry.SuccessfulRolls(preview.Number - 1) / 36.0 - hit) : 0;
                Add(distribution, (Math.Max(1, preview.RawMaximumDamage / 2), 0, 0), specialist);
                Add(distribution, (0, 0, 0), 1 - hit - near - specialist);
                Add(distribution, (0, preview.ModifyDamage(preview.FlakRating.Points), 0),
                    near * (preview.FlakRating.Minimal ? 0.5 : 1));
                if (preview.FlakRating.Minimal) Add(distribution, (0, preview.ModifyDamage(1), 0), near / 2);
                int damageOutcomes = preview.Damage.Minimal ? 2 : 1;
                int heatOutcomes = preview.HeatRating.Minimal ? 2 : 1;
                for (int damage = 0; damage < damageOutcomes; damage++)
                for (int heat = 0; heat < heatOutcomes; heat++)
                    Add(distribution, (preview.MagneticPulse ? 0 : preview.ModifyDamage(preview.Damage.Points + damage + preview.BonusDamage), 0,
                        preview.HeatRating.Points + heat), hit / damageOutcomes / heatOutcomes);
            }
            else if (method == AttackMethod.MultipleAttackRolls)
                AccumulatePoints(preview, method, workspace, hit, flak,
                    CombatGeometry.SuccessfulRolls(preview.Number - preview.AmmunitionTolerance) / 36.0, 1);
            else
                for (int pilot = 1; pilot <= 6; pilot++)
                    AccumulatePoints(preview, method, workspace, Math.Clamp(7.0 + pilot - preview.OrdinaryPointNumber, 0, 6) / 6,
                        Math.Clamp(9.0 + pilot - preview.Number, 0, 6) / 6,
                        Math.Clamp(7.0 + pilot - preview.Number + preview.AmmunitionTolerance, 0, 6) / 6, 1.0 / 6);

            double chance = 0, expected = 0;
            int minimum = int.MaxValue, maximum = 0;
            foreach (var entry in distribution)
            {
                var (damage, heat) = preview.Defense.Resolve(entry.Key.Damage, entry.Key.Flak,
                    preview.LimitInfernoHeat(entry.Key.Heat));
                if (!damageBins.IsEmpty) damageBins[Math.Min(damageBins.Length - 1, damage)] += entry.Value;
                if (!heatBins.IsEmpty) heatBins[Math.Min(heatBins.Length - 1, heat)] += entry.Value;
                if (damage > 0) chance += entry.Value;
                expected += entry.Value * damage;
                minimum = Math.Min(minimum, damage);
                maximum = Math.Max(maximum, damage);
            }
            if (distribution.Count > 4096) scratch = null;
            return new AttackOdds(Math.Clamp(chance, 0, 1), expected, minimum == int.MaxValue ? 0 : minimum, maximum);
        }

        private static void AccumulatePoints(AttackPreview preview, AttackMethod method,
            Workspace workspace, double hit, double flak, double ammo, double weight)
        {
            int count = preview.RollCount(method);
            var current = workspace.First;
            var next = workspace.Second;
            current.Clear();
            next.Clear();
            current.Add((0, 0, 0), weight);
            for (int i = 0; i < count; i++)
            {
                var designation = preview.Allocation.KindAt(i, count);
                bool flakRoll = designation == WeaponRollKind.Flak;
                bool heatRoll = designation == WeaponRollKind.Heat;
                bool minimal = i == 0 && !preview.HeatOnly && (preview.Damage.Minimal || preview.SinglePointAmmunition) && !flakRoll;
                double pointHit = designation == WeaponRollKind.SpecialAmmunition ? ammo : hit;
                foreach (var entry in current)
                {
                    var (damage, flakDamage, heat) = entry.Key;
                    Add(next, entry.Key, entry.Value * (1 - (flakRoll ? flak : pointHit)));
                    if (flakRoll)
                    {
                        Add(next, (damage, flakDamage + 1, heat), entry.Value * flak);
                        continue;
                    }
                    int damageMin = preview.HeatOnly || minimal || heatRoll && preview.InfernoConversion > 0 ||
                        preview.MagneticPulse && designation == WeaponRollKind.SpecialAmmunition ? 0 : 1;
                    int damageOutcomes = minimal ? 2 : 1;
                    int heatMin = heatRoll && !preview.HeatRating.Minimal ? 1 : 0;
                    int heatOutcomes = heatRoll && preview.HeatRating.Minimal ? 2 : 1;
                    for (int d = 0; d < damageOutcomes; d++)
                    for (int h = 0; h < heatOutcomes; h++)
                        Add(next, (damage + damageMin + d, flakDamage, heat + heatMin + h),
                            entry.Value * pointHit / damageOutcomes / heatOutcomes);
                }
                (current, next) = (next, current);
                next.Clear();
            }
            foreach (var entry in current) Add(workspace.Distribution, entry.Key, entry.Value);
        }

        private static void Add(Dictionary<(int Damage, int Flak, int Heat), double> distribution,
            (int Damage, int Flak, int Heat) result, double probability)
        {
            if (probability <= 0) return;
            distribution.TryGetValue(result, out double previous);
            distribution[result] = previous + probability;
        }
    }
}
