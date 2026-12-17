using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum AttackMethod { Standard, MultipleAttackRolls, DualFactor }

    [Flags]
    public enum CriticalTrigger { None = 0, NaturalTwelve = 1, DeathFromAbove = 2, HullBreach = 4, BarrierArmor = 8, Structure = 16 }

    public readonly struct DamagePotential
    {
        public readonly int Points;
        public readonly bool Minimal;
        internal DamagePotential(int points, bool minimal = false) { Points = points; Minimal = minimal; }
        internal static DamagePotential Parse(string value) =>
            value == "0*" ? new DamagePotential(0, true) :
            new DamagePotential(int.TryParse(value, out int points) ? Math.Max(0, points) : 0);
        public override string ToString() => Minimal ? "0*" : Points.ToString();
    }

    public readonly struct AttackDice
    {
        public readonly int First, Second;
        public readonly bool Hit;
        internal AttackDice(int first, int second, int number)
        { First = first; Second = second; Hit = first + second >= number; }
    }

    public sealed class AttackResult
    {
        public AttackDeclaration Declaration { get; }
        public AttackMethod Method { get; }
        public int TargetNumber { get; }
        public IReadOnlyList<AttackDice> Rolls { get; }
        public int Hits { get; }
        public int? MinimalDie { get; }
        public (int First, int Second)? HullSave { get; }
        public int? SharedPilotDie => Method == AttackMethod.DualFactor ? Rolls[0].First : null;
        public int TargetDamage { get; }
        public int SelfDamage { get; }
        public int CoverBuildingDamage { get; }
        public CriticalTrigger Checks { get; }
        public CriticalTrigger SelfChecks { get; }
        public (int First, int Second)? SelfHullSave { get; }

        internal AttackResult(AttackDeclaration declaration, AttackMethod method, int number, AttackDice[] rolls,
            int hits, int? minimalDie, int damage, int self, int coverDamage, CriticalTrigger checks, (int, int)? hullSave,
            CriticalTrigger selfChecks, (int, int)? selfHullSave)
        {
            Declaration = declaration;
            Method = method;
            TargetNumber = number;
            Rolls = Array.AsReadOnly(rolls);
            Hits = hits;
            MinimalDie = minimalDie;
            TargetDamage = damage;
            SelfDamage = self;
            CoverBuildingDamage = coverDamage;
            Checks = checks;
            HullSave = hullSave;
            SelfChecks = selfChecks;
            SelfHullSave = selfHullSave;
        }
        // Phase 2D supplies the structure damage it actually allocated in attack order.
        public CriticalTrigger ChecksAfterAllocation(int structureDamage, int structureRemaining, bool selfDamage = false)
        {
            var checks = selfDamage ? SelfChecks : Checks;
            return structureDamage > 0 && structureRemaining > 0 ? checks | CriticalTrigger.Structure : checks;
        }
    }

    internal static class AttackResolution
    {
        internal static double HitChance(int number, int rolls, AttackMethod method)
        {
            if (method == AttackMethod.Standard) return CombatGeometry.SuccessfulRolls(number) / 36.0;
            if (method == AttackMethod.DualFactor)
            {
                double total = 0;
                for (int pilot = 1; pilot <= 6; pilot++)
                    total += 1 - Math.Pow(Math.Clamp(number - pilot - 1, 0, 6) / 6.0, rolls);
                return total / 6;
            }
            double miss = 1 - CombatGeometry.SuccessfulRolls(number) / 36.0;
            return 1 - Math.Pow(miss, rolls);
        }

        internal static AttackResult Resolve(AttackDeclaration attack, AttackMethod method, Func<int> die)
        {
            var physical = attack.Physical;
            var weapon = attack.Weapon;
            if (physical.HasValue) method = AttackMethod.Standard;
            int number = physical?.Number ?? weapon.Number;
            int count = weapon.RollCount(method);
            var rolls = new AttackDice[count];
            int hits = 0, coverDamage = 0;
            bool minimalToCover = false, naturalTwelve = false;
            int? pilot = method == AttackMethod.DualFactor ? die() : null;
            for (int i = 0; i < rolls.Length; i++)
            {
                var roll = new AttackDice(pilot ?? die(), die(), number);
                rolls[i] = roll;
                if (!roll.Hit)
                {
                    if (!physical.HasValue && weapon.CoverBuilding.HasValue && number - roll.First - roll.Second <= 2)
                    {
                        if (weapon.Damage.Minimal && i == 0) minimalToCover = true;
                        else coverDamage += method == AttackMethod.Standard ? weapon.Damage.Points : 1;
                    }
                    continue;
                }
                hits++;
                naturalTwelve |= roll.First == 6 && roll.Second == 6;
            }

            int? minimal = !physical.HasValue && weapon.Damage.Minimal && (rolls[0].Hit || minimalToCover) ? die() : null;
            int minimalDamage = minimal >= 4 ? 1 : 0;
            if (minimalToCover) coverDamage += minimalDamage;
            int damage = 0;
            if (hits > 0)
            {
                if (physical.HasValue) damage = physical.Value.TargetDamage;
                else if (method == AttackMethod.Standard)
                    damage = weapon.Damage.Minimal ? weapon.ModifyDamage(minimalDamage + weapon.BonusDamage) : weapon.MaximumDamage;
                else
                    damage = hits - (weapon.Damage.Minimal && rolls[0].Hit ? 1 - minimalDamage : 0);
            }
            int self = (hits > 0 ? physical?.SelfOnHit : physical?.SelfOnMiss) ?? 0;
            int depth = physical?.TargetWaterDepth ?? (weapon.PartiallySubmerged ? 1 : weapon.SubmergedTarget ? 2 : 0);
            var checks = DamageChecks(attack.Target, damage, depth, hits > 0 && weapon.Damage.Minimal, die, out var hullSave);
            if (attack.Target != null)
            {
                if (damage > 0 && naturalTwelve) checks |= CriticalTrigger.NaturalTwelve;
                if (hits > 0 && physical?.Kind == PhysicalAttackIntent.Dfa) checks |= CriticalTrigger.DeathFromAbove;
            }
            var selfChecks = DamageChecks(attack.Attacker, self, physical?.AttackerWaterDepth ?? 0, false, die, out var selfSave);
            return new AttackResult(attack, method, number, rolls, hits, minimal, damage, self,
                coverDamage, checks, hullSave, selfChecks, selfSave);
        }

        private static CriticalTrigger DamageChecks(UnitState unit, int damage, int depth, bool minimalHit, Func<int> die,
            out (int First, int Second)? hullSave)
        {
            hullSave = null;
            if (unit == null || (damage == 0 && !minimalHit)) return CriticalTrigger.None;
            var profile = unit.Definition.Profile;
            var checks = damage > 0 && CombatGeometry.HasAbility(profile, "BAR") ? CriticalTrigger.BarrierArmor : CriticalTrigger.None;
            if (depth == 0) return checks;
            if (depth == 1)
            {
                hullSave = (die(), die());
                if (hullSave.Value.First + hullSave.Value.Second >= profile.Skill + 2) return checks;
            }
            return checks | CriticalTrigger.HullBreach;
        }
    }
}
