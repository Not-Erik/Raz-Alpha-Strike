using System;
using System.Collections.Generic;
using System.Linq;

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
        [field: CheckpointOptional] public int EdgeBonus { get; }
        [field: CheckpointOptional] internal bool EdgeCritical { get; }
        internal AttackDice(int first, int second, int number, WeaponRollKind designation = WeaponRollKind.Standard,
            bool standardFlak = false, int ammunitionTolerance = 0, int edgeBonus = 0, bool edgeCritical = false)
        {
            First = first;
            Second = second;
            TargetNumber = number;
            EdgeBonus = edgeBonus;
            EdgeCritical = edgeCritical;
            int margin = number - first - second - edgeBonus;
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
        public int? SharedPilotDie => Method == AttackMethod.DualFactor && Rolls.Count > 0 ? Rolls[0].First : null;
        public int TargetDamage { get; }
        public int SelfDamage { get; }
        public int TargetHeat { get; }
        public int DamageBeforeDefense { get; }
        public int HeatBeforeDefense { get; }
        public int? MinimalHeatDie { get; }
        public IReadOnlyList<string> Calculations { get; }
        public int CoverBuildingDamage { get; }
        public IReadOnlyList<(int First, int Second)> AmmunitionChecks { get; }
        public CriticalTrigger Checks { get; }
        public CriticalTrigger SelfChecks { get; }
        public (int First, int Second)? SelfHullSave { get; }

        internal AttackResult(AttackDeclaration declaration, AttackMethod method, int number, AttackDice[] rolls,
            int hits, int? minimalDie, int damage, int self, int coverDamage, CriticalTrigger checks, (int, int)? hullSave,
            CriticalTrigger selfChecks, (int, int)? selfHullSave, int flakDamage = 0, int? flakMinimalDie = null,
            int targetHeat = 0, IReadOnlyList<(int First, int Second)> ammunitionChecks = null,
            int damageBeforeDefense = 0, int heatBeforeDefense = 0, int? minimalHeatDie = null,
            IReadOnlyList<string> calculations = null)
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
            Calculations = calculations ?? Array.Empty<string>();
            CoverBuildingDamage = coverDamage;
            Checks = checks;
            HullSave = hullSave;
            SelfChecks = selfChecks;
            SelfHullSave = selfHullSave;
            AmmunitionChecks = ammunitionChecks ?? Array.Empty<(int, int)>();
        }

        internal AttackResult WithCampaignPrevention(int targetPoints, int selfPoints)
        {
            if (targetPoints == 0 && selfPoints == 0) return this;
            int dealt = TargetDamage - targetPoints, self = SelfDamage - selfPoints;
            var targetChecks = Checks;
            if (dealt == 0 && targetPoints > 0)
                targetChecks &= CriticalTrigger.AntiMech |
                    (TargetHeat > 0 ? CriticalTrigger.NaturalTwelve | CriticalTrigger.AimedFire : CriticalTrigger.None);
            return new AttackResult(Declaration, Method, TargetNumber, Rolls.ToArray(), Hits, MinimalDie, dealt, self,
                CoverBuildingDamage, targetChecks, HullSave, self == 0 && selfPoints > 0 ? CriticalTrigger.None : SelfChecks,
                SelfHullSave, FlakDamage, FlakMinimalDie, TargetHeat, AmmunitionChecks, DamageBeforeDefense,
                HeatBeforeDefense, MinimalHeatDie, Calculations.Append(
                    $"Edge prevention: target {TargetDamage} − {targetPoints} = {dealt}; self {SelfDamage} − {selfPoints} = {self}.").ToArray());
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
        internal static AttackDice WithEdge(AttackDeclaration attack, AttackMethod method, AttackDice roll, int bonus, bool critical) =>
            new(roll.First, roll.Second, roll.TargetNumber, roll.Designation,
                !attack.Physical.HasValue && method == AttackMethod.Standard && attack.Weapon.FlakAvailable,
                method == AttackMethod.Standard || roll.Designation == WeaponRollKind.SpecialAmmunition ? attack.Weapon.AmmunitionTolerance : 0,
                bonus, critical);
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

        internal static AttackDice[] RollAttack(AttackDeclaration attack, AttackMethod method, Func<int> die)
        {
            if (attack.Physical.HasValue) method = AttackMethod.Standard;
            var rolls = new AttackDice[attack.Weapon.RollCount(method)];
            int? pilot = method == AttackMethod.DualFactor && rolls.Length > 0 ? die() : null;
            for (int i = 0; i < rolls.Length; i++) rolls[i] = RollPoint(attack, method, i, rolls.Length, die, pilot);
            return rolls;
        }

        internal static AttackDice RollPoint(AttackDeclaration attack, AttackMethod method, int index, int count, Func<int> die, int? pilot = null)
        {
            var weapon = attack.Weapon;
            var designation = method == AttackMethod.Standard ? WeaponRollKind.Standard : weapon.Allocation.KindAt(index, count);
            int number = attack.Physical?.Number ?? (method != AttackMethod.Standard && designation != WeaponRollKind.SpecialAmmunition
                ? weapon.OrdinaryPointNumber : weapon.Number);
            return new AttackDice(pilot ?? die(), die(), number, designation,
                !attack.Physical.HasValue && method == AttackMethod.Standard && weapon.FlakAvailable,
                method == AttackMethod.Standard || designation == WeaponRollKind.SpecialAmmunition ? weapon.AmmunitionTolerance : 0);
        }

        internal static AttackResult Resolve(AttackDeclaration attack, AttackMethod method, Func<int> die, AttackDice[] acceptedRolls = null)
        {
            var physical = attack.Physical;
            var weapon = attack.Weapon;
            if (physical.HasValue) method = AttackMethod.Standard;
            int number = physical?.Number ?? weapon.Number;
            int count = weapon.RollCount(method);
            var rolls = acceptedRolls ?? RollAttack(attack, method, die);
            var coverByPoint = new int[count];
            var calculations = new List<string> { physical is { } contact ? AttackAudit.TargetNumber(contact) : AttackAudit.TargetNumber(weapon) };
            if (physical is { } physicalAttack) calculations.Add(AttackAudit.PhysicalDamage(physicalAttack));
            else
            {
                var source = weapon.Audit;
                calculations.Add($"Weapon profile {source.Code ?? "standard"}: printed {source.Printed} → effective {source.Effective} " +
                    $"({source.WeaponHits} weapon, {source.EngineHits} engine criticals) → {source.WithAmmunition} after {source.Ammunition}.");
                if (source.EngineSteps is { } engine)
                    calculations.Add($"Vehicle profile: {source.Printed} → {engine.BeforeHalving} after {engine.Before} weapon hits before engine; " +
                        $"divide by 2 → {engine.Halved}; {engine.After} subsequent weapon hits → {source.Effective}.");
                if (source.CampaignUnrearmed) calculations.Add("Unrearmed: −1 weapon damage, minimum 0; weapon and ammunition SUAs unavailable.");
                if (weapon.BeforeHullDown is { } upright) calculations.Add($"Hull down reduces {upright} to {weapon.Damage}.");
                if (weapon.ExpandedRangeBase is { } longDamage)
                    calculations.Add($"{weapon.Range} range: effective Long {longDamage} → {weapon.Damage} before additional bonuses.");
                calculations.Add($"Profile used: {weapon.Damage}; rear +{weapon.RearBonus}, declared OV +{attack.Overheat}, " +
                    $"Narc +{(weapon.NarcBonus ? 1 : 0)}, Sandblaster +{weapon.PilotBonuses.Sandblaster}, " +
                    $"Cluster Hitter +{weapon.PilotBonuses.ClusterHitter}; HT {weapon.HeatRating}; FLK {weapon.FlakRating}.");
                if (weapon.AmmunitionReserved > 0)
                    calculations.Add($"Ammunition reservation: {weapon.AmmunitionReserved} from rating {weapon.AmmunitionRating}; {weapon.Allocation.SpecialAmmunition} attack rolls use it.");
                if (method != AttackMethod.Standard)
                    calculations.Add($"Roll allocation: {count} points, {weapon.Allocation.Flak} FLK, {weapon.Allocation.Heat} HT, " +
                        $"{weapon.Allocation.SpecialAmmunition} alternate ammunition, " +
                        $"{count - weapon.Allocation.Flak - weapon.Allocation.Heat - weapon.Allocation.SpecialAmmunition} ordinary.");
            }
            int hits = 0, coverDamage = 0, flakDamage = 0;
            bool minimalToCover = false, naturalTwelve = false;
            int heatHits = 0, flakHits = 0, ammunitionHits = 0;
            int? pilot = method == AttackMethod.DualFactor && count > 0 ? rolls[0].First : null;
            if (pilot.HasValue) calculations.Add($"Dual-Factor shared pilot die: {pilot.Value}.");
            int pointLogIndex = calculations.Count;
            for (int i = 0; i < rolls.Length; i++)
            {
                var roll = rolls[i];
                var designation = roll.Designation;
                int rollNumber = roll.TargetNumber;
                if (!roll.Hit)
                {
                    if (roll.FlakNearMiss && method != AttackMethod.Standard) flakDamage++;
                    if (!roll.FlakNearMiss && !physical.HasValue && weapon.CoverBuilding.HasValue && rollNumber - roll.First - roll.Second - roll.EdgeBonus <= 2)
                    {
                        if (weapon.HeatOnly || weapon.MagneticPulse &&
                            (method == AttackMethod.Standard || designation == WeaponRollKind.SpecialAmmunition)) continue;
                        if ((weapon.Damage.Minimal || weapon.SinglePointAmmunition) && i == 0) minimalToCover = true;
                        else
                        {
                            coverByPoint[i] = method == AttackMethod.Standard ? weapon.Damage.Points : 1;
                            coverDamage += coverByPoint[i];
                        }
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
            if (minimalToCover) coverDamage += coverByPoint[0] = minimalDamage;
            int damage = 0;
            if (hits > 0)
            {
                if (physical.HasValue) damage = minimalDamage > 0 ? physical.Value.TargetDamage : physical.Value.MinimumDamageOnHit;
                else if (method == AttackMethod.Standard)
                {
                    int basePoints = weapon.Damage.Minimal ? minimalDamage : weapon.Damage.Points;
                    calculations.Add($"Damage before primary modifiers: {basePoints} from the profile used + {weapon.BonusDamage} separate bonuses.");
                    damage = weapon.ModifyDamage(basePoints + weapon.BonusDamage, calculations.Add);
                }
                else
                    damage = hits - (normalMinimal && rolls[0].Hit ? 1 - minimalDamage : 0);
            }
            int? flakMinimal = null;
            if (method == AttackMethod.Standard && rolls[0].FlakNearMiss)
            {
                if (weapon.FlakRating.Minimal) flakMinimal = die();
                int flakBase = weapon.FlakRating.Minimal ? flakMinimal >= 4 ? 1 : 0 : weapon.FlakRating.Points;
                calculations.Add($"FLK near miss uses {flakBase} damage from the FLK profile.");
                flakDamage = weapon.ModifyDamage(flakBase, calculations.Add);
            }
            if (minimal.HasValue) calculations.Add($"Minimal damage gate: d6 {minimal} vs 4, {(minimalDamage > 0 ? "passed" : "failed")} → {minimalDamage} damage.");
            if (flakMinimal.HasValue) calculations.Add($"FLK 0* gate: d6 {flakMinimal} vs 4, {(flakMinimal >= 4 ? "passed" : "failed")}.");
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
                if (minimalHeatDie.HasValue) calculations.Add($"HT 0* gate: d6 {minimalHeatDie} vs 4 → {heat} heat.");
                if (weapon.HeatOnly || weapon.MagneticPulse && method == AttackMethod.Standard)
                {
                    calculations.Add($"{(weapon.MagneticPulse ? "Magnetic pulse" : "Heat-only profile")}: {damage} raw points → 0 direct damage.");
                    damage = 0;
                }
                else if (weapon.MagneticPulse)
                {
                    int delivered = Math.Max(0, damage - ammunitionHits);
                    calculations.Add($"Magnetic pulse: {damage} raw points − {ammunitionHits} pulse hits → {delivered} damage.");
                    damage = delivered;
                }
                else if (method != AttackMethod.Standard && weapon.InfernoConversion > 0)
                {
                    calculations.Add($"Inferno conversion: {damage} damage − {heatHits} HT hits → {damage - heatHits} damage.");
                    damage -= heatHits;
                }
                if (weapon.Mode == WeaponMode.Inferno)
                {
                    int cappedHeat = weapon.LimitInfernoHeat(heat);
                    calculations.Add($"Inferno heat cap: {heat} → {cappedHeat}.");
                    heat = cappedHeat;
                }
                damageBeforeDefense = damage + flakDamage;
                heatBeforeDefense = heat;
                (damage, heat) = weapon.Defense.Resolve(damage - flakHits, flakDamage + flakHits, heat, calculations.Add);
                if (method == AttackMethod.Standard && weapon.WeaponSpecialist && !rolls[0].Hit && !rolls[0].FlakNearMiss &&
                    rolls[0].First + rolls[0].Second == number - 1)
                {
                    int half = Math.Max(1, weapon.RawMaximumDamage / 2);
                    (damage, heat) = weapon.Defense.Resolve(half, 0, 0, calculations.Add);
                    calculations.Add($"Weapon Specialist missed by one: {weapon.RawMaximumDamage} ÷ 2 (minimum 1) → {half} before defense.");
                    coverDamage = 0;
                    Array.Clear(coverByPoint, 0, coverByPoint.Length);
                }
            }
            else
            {
                calculations.Add(hits > 0 ? (minimalDamage > 0 ? physical.Value.Audit.Maximum : physical.Value.Audit.Minimum).Describe("Target") :
                    "Physical attack missed: 0 target damage.");
                calculations.Add((hits > 0 ? physical.Value.Audit.SelfOnHit : physical.Value.Audit.SelfOnMiss).Describe("Self"));
            }
            for (int i = 0; i < rolls.Length; i++)
            {
                var roll = rolls[i];
                string dice = pilot.HasValue ? $"pilot {roll.First} + point die {roll.Second}" : $"{roll.First}+{roll.Second}";
                string outcome = roll.AmmunitionNearHit ? "ammunition near hit" : roll.Hit ? "hit" : roll.FlakNearMiss ? "FLK near miss" : "miss";
                int point = roll.Hit ? i == 0 && normalMinimal ? minimalDamage : 1 : 0;
                int ordinary = point, flak = 0, ht = 0;
                if (method != AttackMethod.Standard)
                {
                    if (roll.Designation == WeaponRollKind.Flak)
                    {
                        flak = (roll.Hit ? 1 : 0) + (roll.FlakNearMiss && !roll.Hit ? 1 : 0);
                        ordinary -= roll.Hit ? 1 : 0;
                    }
                    if (roll.Designation == WeaponRollKind.Heat)
                    {
                        ht = roll.Hit && (!weapon.HeatRating.Minimal || minimalHeatDie >= 4) ? 1 : 0;
                        if (roll.Hit && weapon.InfernoConversion > 0) ordinary--;
                    }
                    if (weapon.HeatOnly || weapon.MagneticPulse && roll.Designation == WeaponRollKind.SpecialAmmunition) ordinary = 0;
                }
                string contributions = method == AttackMethod.Standard ? $"target damage {damage}, heat {heat}, self damage {self}" :
                    $"raw contribution {ordinary} ordinary damage, {flak} FLK damage, {ht} HT";
                calculations.Insert(pointLogIndex + i, $"{(method == AttackMethod.Standard ? "Attack roll" : $"Point {i + 1} ({roll.Designation})")}: " +
                    $"{dice}{(roll.EdgeBonus > 0 ? " + Edge 1" : "")} = {roll.First + roll.Second + roll.EdgeBonus} vs TN {roll.TargetNumber} → {outcome}; {contributions}; cover damage {coverByPoint[i]}.");
            }
            var checks = DamageChecks(attack.Target, damage, depth, normalMinimal && rolls[0].Hit, die, out var hullSave);
            if (count > 0 && attack.Target != null && attack.Target.Definition.Profile?.IsInfantry != true)
            {
                if ((damage > 0 || heat > 0) && naturalTwelve) checks |= CriticalTrigger.NaturalTwelve;
                if ((damage > 0 || heat > 0) && Array.Exists(rolls, roll => roll.EdgeCritical)) checks |= CriticalTrigger.AimedFire;
                if (hits > 0 && physical?.Kind == PhysicalAttackIntent.Dfa) checks |= CriticalTrigger.DeathFromAbove;
                if (physical?.Kind == PhysicalAttackIntent.AntiMech && (damage > 0 || heat > 0)) checks |= CriticalTrigger.AntiMech;
                int firstNumber = method != AttackMethod.Standard && rolls[0].Designation != WeaponRollKind.SpecialAmmunition
                    ? weapon.OrdinaryPointNumber : number;
                if (!physical.HasValue && (weapon.Marksman || weapon.Sharpshooter))
                {
                    int margin = rolls[0].First + rolls[0].Second - firstNumber;
                    calculations.Add($"{(weapon.Marksman ? "Marksman" : "Sharpshooter")} critical gate: margin {margin} vs 3 → " +
                        (margin >= 3 ? "passed." : "failed."));
                    if (margin >= 3) checks |= CriticalTrigger.AimedFire;
                }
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
                    bool passed = gates[i].First + gates[i].Second >= 10;
                    calculations.Add($"Ammunition critical gate {i + 1}: {gates[i].First}+{gates[i].Second} vs 10 → {(passed ? "passed" : "failed")}.");
                    if (passed) checks |= CriticalTrigger.Ammunition;
                }
                ammunitionChecks = Array.AsReadOnly(gates);
            }
            var selfChecks = DamageChecks(attack.Attacker, self, physical?.AttackerWaterDepth ?? 0, false, die, out var selfSave);
            if (hullSave is { } save) calculations.Add(HullAudit("Target", attack.Target, save));
            if (selfSave is { } selfHull) calculations.Add(HullAudit("Attacker", attack.Attacker, selfHull));
            calculations.Add($"Resolved: {hits}/{count} hits, damage {damageBeforeDefense} → {damage}, heat {heatBeforeDefense} → {heat}, " +
                $"self damage {self}, cover damage {coverDamage}. Critical triggers: target {checks}; self {selfChecks}.");
            return new AttackResult(attack, method, number, rolls, hits, minimal, damage, self,
                coverDamage, checks, hullSave, selfChecks, selfSave, flakDamage, flakMinimal, heat, ammunitionChecks,
                damageBeforeDefense, heatBeforeDefense, minimalHeatDie, calculations.AsReadOnly());
        }

        private static string HullAudit(string label, UnitState unit, (int First, int Second) dice)
        {
            int ira = unit.HasArmorAbility("IRA") ? 1 : 0, number = unit.Definition.Profile.Skill + 2;
            return $"{label} hull save: {dice.First}+{dice.Second} + IRA {ira} = {dice.First + dice.Second + ira} vs skill + 2 ({number}) → " +
                (dice.First + dice.Second + ira >= number ? "passed." : "failed.");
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
