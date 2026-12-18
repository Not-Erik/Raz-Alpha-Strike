using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum AttackMethod { Standard, MultipleAttackRolls, DualFactor }

    [Flags]
    public enum CriticalTrigger
    {
        None = 0, NaturalTwelve = 1, DeathFromAbove = 2, HullBreach = 4, BarrierArmor = 8,
        Structure = 16, AntiMech = 32, Ammunition = 64, AimedFire = 128, HumanTro = 256, Swordsman = 512
    }

    public readonly struct DamagePotential
    {
        public readonly int Points;
        public readonly bool Minimal;
        internal DamagePotential(int points, bool minimal = false) { Points = points; Minimal = minimal; }
        internal static DamagePotential Parse(ReadOnlySpan<char> value) =>
            value.Trim().SequenceEqual("0*") ? new DamagePotential(0, true) :
            new DamagePotential(int.TryParse(value, out int points) ? Math.Max(0, points) : 0);
        internal bool Present => Points > 0 || Minimal;
        public override string ToString() => Minimal ? "0*" : Points.ToString();
    }

    public enum WeaponRollKind { Standard, Flak, Heat, SpecialAmmunition }

    public readonly struct WeaponRollAllocation
    {
        public int Flak { get; }
        public int Heat { get; }
        public int SpecialAmmunition { get; }

        private WeaponRollAllocation(int flak, int heat, int ammunition)
        { Flak = flak; Heat = heat; SpecialAmmunition = ammunition; }

        // Each roll is assigned one designation. Future callers supply the approved
        // heat and ammunition reservations before allocating what remains.
        public static bool TryCreate(int rolls, int flakLimit, int flak, int heat, int ammunition, out WeaponRollAllocation result)
        {
            result = default;
            if (flak < 0 || heat < 0 || ammunition < 0 || flak > flakLimit ||
                (long)flak + heat + ammunition > rolls) return false;
            result = new WeaponRollAllocation(flak, heat, ammunition);
            return true;
        }

        internal WeaponRollKind KindAt(int index, int rolls)
        {
            int fromEnd = rolls - 1 - index;
            if (fromEnd < Flak) return WeaponRollKind.Flak;
            if (fromEnd < Flak + Heat) return WeaponRollKind.Heat;
            return fromEnd < Flak + Heat + SpecialAmmunition ? WeaponRollKind.SpecialAmmunition : WeaponRollKind.Standard;
        }
    }

    public readonly struct AttackOdds
    {
        public double DamageChance { get; }
        public double ExpectedDamage { get; }
        public int MinimumDamage { get; }
        public int MaximumDamage { get; }

        internal AttackOdds(double damageChance, double expected, int minimum, int maximum)
        { DamageChance = damageChance; ExpectedDamage = expected; MinimumDamage = minimum; MaximumDamage = maximum; }
    }

    public readonly struct AttackDice
    {
        public readonly int First, Second;
        public readonly bool Hit;
        public int TargetNumber { get; }
        public WeaponRollKind Designation { get; }
        public bool FlakNearMiss { get; }
        public bool AmmunitionNearHit { get; }
        internal AttackDice(int first, int second, int number, WeaponRollKind designation = WeaponRollKind.Standard, bool standardFlak = false, int ammunitionTolerance = 0)
        {
            First = first;
            Second = second;
            TargetNumber = number;
            int margin = number - first - second;
            AmmunitionNearHit = margin > 0 && margin <= ammunitionTolerance;
            Hit = margin <= 0 || AmmunitionNearHit;
            Designation = designation;
            FlakNearMiss = (standardFlak || designation == WeaponRollKind.Flak) && margin is 1 or 2;
        }
    }

    public sealed class AttackResult
    {
        public AttackDeclaration Declaration { get; }
        public AttackMethod Method { get; }
        public int TargetNumber { get; }
        public IReadOnlyList<AttackDice> Rolls { get; }
        public int Hits { get; }
        public int? MinimalDie { get; }
        public int? FlakMinimalDie { get; }
        public int FlakDamage { get; }
        public (int First, int Second)? HullSave { get; }
        public int? SharedPilotDie => Method == AttackMethod.DualFactor ? Rolls[0].First : null;
        public int TargetDamage { get; }
        public int SelfDamage { get; }
        public int TargetHeat { get; }
        public int DamageBeforeDefense { get; }
        public int HeatBeforeDefense { get; }
        public int? MinimalHeatDie { get; }
        public int CoverBuildingDamage { get; }
        public IReadOnlyList<(int First, int Second)> AmmunitionChecks { get; }
        public CriticalTrigger Checks { get; }
        public CriticalTrigger SelfChecks { get; }
        public (int First, int Second)? SelfHullSave { get; }

        internal AttackResult(AttackDeclaration declaration, AttackMethod method, int number, AttackDice[] rolls,
            int hits, int? minimalDie, int damage, int self, int coverDamage, CriticalTrigger checks, (int, int)? hullSave,
            CriticalTrigger selfChecks, (int, int)? selfHullSave, int flakDamage = 0, int? flakMinimalDie = null,
            int targetHeat = 0, IReadOnlyList<(int First, int Second)> ammunitionChecks = null,
            int damageBeforeDefense = 0, int heatBeforeDefense = 0, int? minimalHeatDie = null)
        {
            Declaration = declaration;
            Method = method;
            TargetNumber = number;
            Rolls = Array.AsReadOnly(rolls);
            Hits = hits;
            MinimalDie = minimalDie;
            FlakDamage = flakDamage;
            FlakMinimalDie = flakMinimalDie;
            TargetDamage = damage;
            SelfDamage = self;
            TargetHeat = targetHeat;
            DamageBeforeDefense = damageBeforeDefense;
            HeatBeforeDefense = heatBeforeDefense;
            MinimalHeatDie = minimalHeatDie;
            CoverBuildingDamage = coverDamage;
            Checks = checks;
            HullSave = hullSave;
            SelfChecks = selfChecks;
            SelfHullSave = selfHullSave;
            AmmunitionChecks = ammunitionChecks ?? Array.Empty<(int, int)>();
        }
        // Phase 2D supplies the structure damage it actually allocated in attack order.
        public CriticalTrigger ChecksAfterAllocation(int structureDamage, int structureRemaining, bool selfDamage = false)
        {
            var unit = selfDamage ? Declaration.Attacker : Declaration.Target;
            if (unit?.Definition.Profile?.IsInfantry == true) return CriticalTrigger.None;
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
            int hits = 0, coverDamage = 0, flakDamage = 0;
            bool minimalToCover = false, naturalTwelve = false;
            int heatHits = 0, flakHits = 0, ammunitionHits = 0;
            int? pilot = method == AttackMethod.DualFactor ? die() : null;
            for (int i = 0; i < rolls.Length; i++)
            {
                var designation = method == AttackMethod.Standard ? WeaponRollKind.Standard : weapon.Allocation.KindAt(i, count);
                int rollNumber = method != AttackMethod.Standard && designation != WeaponRollKind.SpecialAmmunition
                    ? weapon.OrdinaryPointNumber : number;
                var roll = new AttackDice(pilot ?? die(), die(), rollNumber, designation,
                    !physical.HasValue && method == AttackMethod.Standard && weapon.FlakAvailable,
                    method == AttackMethod.Standard || designation == WeaponRollKind.SpecialAmmunition ? weapon.AmmunitionTolerance : 0);
                rolls[i] = roll;
                if (!roll.Hit)
                {
                    if (roll.FlakNearMiss && method != AttackMethod.Standard) flakDamage++;
                    if (!roll.FlakNearMiss && !physical.HasValue && weapon.CoverBuilding.HasValue && rollNumber - roll.First - roll.Second <= 2)
                    {
                        if (weapon.HeatOnly || weapon.MagneticPulse) continue;
                        if ((weapon.Damage.Minimal || weapon.SinglePointAmmunition) && i == 0) minimalToCover = true;
                        else coverDamage += method == AttackMethod.Standard ? weapon.Damage.Points : 1;
                    }
                    continue;
                }
                hits++;
                if (designation == WeaponRollKind.Heat) heatHits++;
                if (designation == WeaponRollKind.Flak) flakHits++;
                if (method == AttackMethod.Standard || designation == WeaponRollKind.SpecialAmmunition) ammunitionHits++;
                naturalTwelve |= roll.First == 6 && roll.Second == 6;
            }

            bool normalMinimal = physical?.MinimalDamage ?? ((weapon.Damage.Minimal || weapon.SinglePointAmmunition) &&
                rolls[0].Designation != WeaponRollKind.Flak);
            int? minimal = normalMinimal && (rolls[0].Hit || minimalToCover) ? die() : null;
            int minimalDamage = minimal >= 4 ? 1 : 0;
            if (minimalToCover) coverDamage += minimalDamage;
            int damage = 0;
            if (hits > 0)
            {
                if (physical.HasValue) damage = minimalDamage > 0 ? physical.Value.TargetDamage : physical.Value.MinimumDamageOnHit;
                else if (method == AttackMethod.Standard)
                    damage = weapon.Damage.Minimal ? weapon.ModifyDamage(minimalDamage + weapon.BonusDamage) : weapon.RawMaximumDamage;
                else
                    damage = hits - (normalMinimal && rolls[0].Hit ? 1 - minimalDamage : 0);
            }
            int? flakMinimal = null;
            if (method == AttackMethod.Standard && rolls[0].FlakNearMiss)
            {
                if (weapon.FlakRating.Minimal) flakMinimal = die();
                flakDamage = weapon.ModifyDamage(weapon.FlakRating.Minimal ? flakMinimal >= 4 ? 1 : 0 : weapon.FlakRating.Points);
            }
            int self = (hits > 0 ? physical?.SelfOnHit : physical?.SelfOnMiss) ?? 0;
            int depth = physical?.TargetWaterDepth ?? (weapon.PartiallySubmerged ? 1 : weapon.SubmergedTarget ? 2 : 0);
            int heat = hits > 0 ? physical?.HeatOnHit ?? 0 : 0;
            int damageBeforeDefense = damage, heatBeforeDefense = heat;
            int? minimalHeatDie = null;
            if (!physical.HasValue)
            {
                if (method == AttackMethod.Standard && hits > 0)
                    heat = weapon.HeatRating.Minimal ? ((minimalHeatDie = die()) >= 4 ? 1 : 0) : weapon.HeatRating.Points;
                else if (method != AttackMethod.Standard)
                    heat = weapon.HeatRating.Minimal && heatHits > 0 ? ((minimalHeatDie = die()) >= 4 ? 1 : 0) : heatHits;
                if (weapon.HeatOnly || weapon.MagneticPulse) damage = 0;
                else if (method != AttackMethod.Standard && weapon.InfernoConversion > 0) damage -= heatHits;
                if (weapon.Mode == WeaponMode.Inferno) heat = Math.Min(2, heat);
                damageBeforeDefense = damage + flakDamage;
                heatBeforeDefense = heat;
                (damage, heat) = weapon.Defense.Resolve(damage - flakHits, flakDamage + flakHits, heat);
            }
            var checks = DamageChecks(attack.Target, damage, depth, normalMinimal && rolls[0].Hit, die, out var hullSave);
            if (attack.Target != null && attack.Target.Definition.Profile?.IsInfantry != true)
            {
                if ((damage > 0 || heat > 0) && naturalTwelve) checks |= CriticalTrigger.NaturalTwelve;
                if (hits > 0 && physical?.Kind == PhysicalAttackIntent.Dfa) checks |= CriticalTrigger.DeathFromAbove;
                if (physical?.Kind == PhysicalAttackIntent.AntiMech && (damage > 0 || heat > 0)) checks |= CriticalTrigger.AntiMech;
                int firstNumber = method != AttackMethod.Standard && rolls[0].Designation != WeaponRollKind.SpecialAmmunition
                    ? weapon.OrdinaryPointNumber : number;
                if (!physical.HasValue && (weapon.Marksman || weapon.Sharpshooter) && rolls[0].First + rolls[0].Second - firstNumber >= 3)
                    checks |= CriticalTrigger.AimedFire;
                if (hits > 0 && weapon.HumanTro) checks |= CriticalTrigger.HumanTro;
                if (hits > 0 && physical?.SwordsmanCritical == true) checks |= CriticalTrigger.Swordsman;
            }
            IReadOnlyList<(int First, int Second)> ammunitionChecks = null;
            if (weapon.AmmunitionCritical && ammunitionHits > 0)
            {
                var gates = new (int First, int Second)[ammunitionHits];
                for (int i = 0; i < gates.Length; i++)
                {
                    gates[i] = (die(), die());
                    if (gates[i].First + gates[i].Second >= 10) checks |= CriticalTrigger.Ammunition;
                }
                ammunitionChecks = Array.AsReadOnly(gates);
            }
            var selfChecks = DamageChecks(attack.Attacker, self, physical?.AttackerWaterDepth ?? 0, false, die, out var selfSave);
            return new AttackResult(attack, method, number, rolls, hits, minimal, damage, self,
                coverDamage, checks, hullSave, selfChecks, selfSave, flakDamage, flakMinimal, heat, ammunitionChecks,
                damageBeforeDefense, heatBeforeDefense, minimalHeatDie);
        }

        internal static CriticalTrigger DamageChecks(UnitState unit, int damage, int depth, bool minimalHit, Func<int> die,
            out (int First, int Second)? hullSave)
        {
            hullSave = null;
            if (unit == null || unit.Definition.Profile?.IsInfantry == true || (damage == 0 && !minimalHit)) return CriticalTrigger.None;
            var profile = unit.Definition.Profile;
            var checks = damage > 0 && CombatGeometry.HasAbility(profile, "BAR") ? CriticalTrigger.BarrierArmor : CriticalTrigger.None;
            if (depth == 0 || profile.HasAbility("BHJ") || profile.HasAbility("BHJ2") || profile.HasAbility("BHJ3")) return checks;
            if (depth == 1)
            {
                hullSave = (die(), die());
                if (hullSave.Value.First + hullSave.Value.Second + (unit.HasArmorAbility("IRA") ? 1 : 0) >= profile.Skill + 2) return checks;
            }
            return checks | CriticalTrigger.HullBreach;
        }
    }
}
