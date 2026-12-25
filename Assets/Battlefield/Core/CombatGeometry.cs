using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum WeaponRange { Short, Medium, Long, Extreme, Horizon, Outside }

    public struct AttackPreview
    {
        public bool Legal => Reason == null;
        private readonly string reason;
        private AttackMethod method;
        public string Reason => reason ?? (Number > 12 + Math.Max(AmmunitionTolerance, FlakAvailable ? 2 : 0)
            ? "Target number exceeds 12." : null);
        public int Distance { get; }
        public WeaponRange Range { get; }
        public int Skill { get; }
        public int Attacker { get; private set; }
        public int CommandModifier { get; private set; }
        [field: CheckpointOptional] internal int CampaignJumpModifier { get; private set; }
        public int Target { get; }
        public int DistanceModifier { get; private set; }
        public WeaponRange? NetworkRange { get; private set; }
        public int Woods { get; }
        public int Cover { get; }
        public int Water { get; }
        public int EnvironmentModifier { get; private set; }
        internal EnvironmentAttackFactors EnvironmentFactors { get; private set; }
        internal int SmokeModifier { get; private set; }
        internal WeaponAttackFactors Audit { get; private set; }
        internal (int Base, int Movement, int Activity) SpotterFactors { get; private set; }
        internal (int Base, int Mastery, int Sniper) RangeFactors { get; private set; }
        internal (int Sandblaster, int ClusterHitter) PilotBonuses { get; private set; }
        public int Secondary { get; private set; }
        public DamagePotential Damage { get; private set; }
        public DamagePotential FlakRating { get; }
        public WeaponRollAllocation Allocation { get; private set; }
        public DamagePotential HeatRating { get; private set; }
        internal int heatRollLimit => HeatRating.Minimal ? 1 : HeatRating.Points;
        public WeaponMode Mode { get; private set; }
        public UnitState Spotter { get; private set; }
        public int IndirectModifier { get; private set; }
        public int SpottingPenalty { get; private set; }
        public bool NarcBonus { get; private set; }
        internal WeaponDefense Defense { get; private set; }
        public int AmmunitionTolerance { get; private set; }
        public string DefensiveEffects => Defense.Labels.TrimStart();
        public bool UsesMunitions => AlternateAmmunition.Type(Mode) != SpecialMunitions.None;
        public bool MagneticPulse { get; private set; }
        public bool UsesSwarm => AlternateAmmunition.IsSwarm(Mode);
        public int SwarmTargets { get; private set; }
        public int SwarmFriendlyTargets { get; private set; }
        public double SwarmHitChanceOnMiss { get; private set; }
        internal double SwarmFriendlyHitPerPoint { get; private set; }
        internal double SwarmEnemyHitPerPoint { get; private set; }

        internal AttackPreview WithSwarmReadout(int targets, int friendly, double chance, double friendlyPoint, double enemyPoint)
        {
            var copy = this;
            copy.SwarmTargets = targets;
            copy.SwarmFriendlyTargets = friendly;
            copy.SwarmHitChanceOnMiss = chance;
            copy.SwarmFriendlyHitPerPoint = friendlyPoint;
            copy.SwarmEnemyHitPerPoint = enemyPoint;
            return copy;
        }

        internal AttackPreview WithSwarmPayload()
        {
            var copy = this;
            copy.RearBonus = 0;
            copy.PilotDamageBonus = 0;
            copy.PilotBonuses = default;
            copy.Marksman = copy.Sharpshooter = false;
            return copy;
        }
        public int PilotDamageBonus { get; private set; }
        public bool Marksman { get; private set; }
        public bool Sharpshooter { get; private set; }
        public bool HumanTro { get; private set; }
        internal bool WeaponSpecialist => method == AttackMethod.Standard && Mode == WeaponMode.Direct && specialist;
        private bool specialist, multiTaskerHalf;
        internal AttackPreview WithMultiTaskerHalf()
        {
            var copy = this;
            copy.multiTaskerHalf = true;
            return copy;
        }
        internal AttackPreview WithPointDefense(bool alliedRams = false)
        {
            var copy = this;
            copy.Defense = Defense.WithPointDefense(alliedRams);
            return copy;
        }
        public bool Spotterless { get; private set; }
        private bool obliqueAttacker;
        public int InfernoConversionLimit { get; private set; }
        public int InfernoConversion { get; private set; }
        internal bool AmmunitionCritical { get; private set; }
        internal int AmmunitionRating { get; private set; }
        internal int AmmunitionReserved { get; private set; }
        private int? allocatedBasePoints;
        internal bool PairedAmmunition { get; private set; }
        private bool retainPairedRolls;
        internal bool SinglePointAmmunition { get; private set; }
        private int discardedAmmunitionPoints;
        public bool HeatOnly { get; private set; }
        public int DesignationRolls => RollCount(method);
        public int MaximumHeat => Math.Min(2, Defense.Resolve(0, 0, LimitInfernoHeat(method == AttackMethod.Standard ?
            (HeatRating.Minimal ? 1 : HeatRating.Points) : Allocation.Heat)).Heat);
        internal int LimitInfernoHeat(int heat) => Mode == WeaponMode.Inferno ? Math.Min(2, heat) : heat;
        public bool HasCompetingDesignation => heatRollLimit > 0 && FlakRating.Points > 0 &&
            (long)FlakRating.Points + heatRollLimit > RollCount(AttackMethod.MultipleAttackRolls);
        public bool FlakAvailable => method == AttackMethod.Standard ? FlakRating.Points > 0 || FlakRating.Minimal : Allocation.Flak > 0;
        public bool AirborneTarget { get; }
        public int Stealth { get; }
        public bool SubmergedTarget { get; }
        public bool PartiallySubmerged { get; }
        public Hex? CoverBuilding { get; }
        internal Hex? ShieldingWall { get; private set; }
        internal Hex? CoverHex { get; private set; }
        public int RearBonus { get; private set; }
        public bool HalveDamage { get; }
        public int Number => SpottingPenalty + IndirectModifier + Secondary + Skill + Attacker + Target + DistanceModifier + Woods + Cover + Water + EnvironmentModifier;
        internal int OrdinaryPointNumber => AmmunitionCritical && Mode == WeaponMode.ArmorPiercing ? Number - 1 : Number;
        public int Hits => Legal ? CombatGeometry.SuccessfulRolls(Number) : 0;

        internal AttackPreview(string reason, int distance, WeaponRange range, int skill, int attacker, int target,
            int rangeModifier, int woods, int cover, int water, DamagePotential damage = default,
            bool submergedTarget = false, int rearBonus = 0, bool halveDamage = false, int secondary = 0, bool partiallySubmerged = false, Hex? coverBuilding = null, int minimalBonus = 0, bool airborneTarget = false, DamagePotential flak = default, int heatRollLimit = 0,
            AttackMethod method = AttackMethod.Standard, WeaponRollAllocation allocation = default, int stealth = 0)
        {
            this = default;
            this.minimalBonus = minimalBonus;
            this.reason = reason;
            this.method = method;
            FlakRating = flak;
            HeatRating = new DamagePotential(heatRollLimit);
            Allocation = allocation;
            Stealth = stealth;
            Distance = distance;
            Range = range;
            Skill = skill;
            Attacker = attacker;
            Target = target;
            DistanceModifier = rangeModifier;
            Woods = woods;
            Cover = cover;
            Water = water;
            Damage = damage;
            AirborneTarget = airborneTarget;
            SubmergedTarget = submergedTarget;
            PartiallySubmerged = partiallySubmerged;
            CoverBuilding = coverBuilding;
            RearBonus = rearBonus;
            HalveDamage = halveDamage;
            Secondary = secondary;
        }

        internal AttackPreview Allocate(int points, int secondary)
        {
            var copy = this;
            copy.Damage = new DamagePotential(points);
            copy.allocatedBasePoints = points;
            copy.Secondary = secondary;
            return copy;
        }

        public DamagePotential? BeforeHullDown { get; private set; }
        internal AttackPreview WithPostureDamage(DamagePotential? damage)
        {
            var copy = this;
            copy.BeforeHullDown = damage;
            return copy;
        }

        public int? ExpandedRangeBase { get; private set; }
        public UnitState RangeObserver { get; private set; }
        public int FieldModifier { get; private set; }
        internal AttackPreview WithExpandedRange(int? longDamage, UnitState observer, int fields)
        {
            var copy = this;
            copy.ExpandedRangeBase = longDamage;
            copy.RangeObserver = observer;
            copy.FieldModifier = fields;
            return copy;
        }

        internal AttackPreview WithAudit(WeaponAttackFactors audit, EnvironmentAttackFactors environment, int smoke, Hex? coverHex,
            (int Base, int Mastery, int Sniper) range, Hex? wall)
        {
            var copy = this;
            copy.Audit = audit;
            copy.EnvironmentFactors = environment;
            copy.SmokeModifier = smoke;
            copy.RangeFactors = range;
            copy.EnvironmentModifier = environment.Total + smoke;
            copy.CoverHex = coverHex;
            copy.ShieldingWall = wall;
            return copy;
        }

        internal AttackPreview WithOverheat(int points)
        {
            var copy = this;
            if (Damage.Minimal) copy.minimalBonus += points;
            else copy.Damage = new DamagePotential(Damage.Points + points);
            return copy;
        }

        internal AttackPreview WithCampaignEdge(CampaignEdgeEffect effect)
        {
            var copy = WithOverheat(effect.ExtraDamage);
            copy.Attacker -= effect.JumpPenaltyReduction;
            copy.CampaignJumpModifier -= effect.JumpPenaltyReduction;
            return copy;
        }

        internal AttackPreview WithAbilities(WeaponMode mode, DamagePotential heat, bool heatOnly, WeaponDefense defense)
        {
            var copy = this;
            copy.Mode = mode;
            copy.HeatRating = heat;
            copy.HeatOnly = heatOnly;
            copy.Defense = defense;
            return copy;
        }

        internal AttackPreview WithAmmunitionTolerance(int tolerance)
        {
            var copy = this;
            copy.AmmunitionTolerance = tolerance;
            return copy;
        }

        internal AttackPreview WithAmmunition(int rating, bool paired, bool critical, bool pulse, bool keepPairedRolls)
        {
            var copy = this;
            copy.AmmunitionRating = rating;
            copy.PairedAmmunition = paired;
            copy.retainPairedRolls = keepPairedRolls;
            copy.AmmunitionCritical = critical;
            copy.MagneticPulse = pulse;
            return copy;
        }

        internal AttackPreview WithSpottingPenalty(int penalty)
        {
            var copy = this;
            copy.SpottingPenalty = penalty;
            return copy;
        }

        internal AttackPreview WithNarcBonus()
        {
            if (NarcBonus || HeatOnly || !Damage.Present) return this;
            var copy = WithOverheat(1);
            copy.NarcBonus = true;
            return copy;
        }

        internal AttackPreview WithNetworkRange(UnitState attacker, WeaponRange range)
        {
            var copy = this;
            if (range < Range && Range != WeaponRange.Horizon)
            {
                copy.RangeFactors = PilotRules.RangeFactors(attacker, range, false);
                if (Range == WeaponRange.Extreme) copy.RangeFactors = (copy.RangeFactors.Base + 2, copy.RangeFactors.Mastery, copy.RangeFactors.Sniper);
                copy.DistanceModifier = copy.RangeFactors.Base + copy.RangeFactors.Mastery + copy.RangeFactors.Sniper;
                copy.NetworkRange = range;
            }
            return copy;
        }

        internal AttackPreview WithSpotter(UnitState spotter, bool firing, bool? tagged = null)
        {
            var copy = this;
            copy.Spotter = spotter;
            copy.SpotterFactors = (obliqueAttacker ? 0 : 1, tagged == true ? 0 : CombatGeometry.AttackerMovementModifier(spotter),
                tagged == true ? 0 : tagged == false || firing && !spotter.HasSpa(PilotAbility.ForwardObserver) ? 1 : 0);
            copy.IndirectModifier = copy.SpotterFactors.Base + copy.SpotterFactors.Movement + copy.SpotterFactors.Activity;
            return copy;
        }

        internal AttackPreview WithCommandAttack(int modifier)
        {
            var copy = this;
            copy.CommandModifier = modifier;
            copy.Attacker += modifier;
            return copy;
        }

        internal AttackPreview WithPilotAttack(UnitState attacker)
        {
            var copy = this;
            copy.specialist = attacker.HasSpa(PilotAbility.WeaponSpecialist);
            copy.PilotBonuses = HeatOnly || MagneticPulse || !Damage.Present ? default : PilotRules.WeaponDamageBonuses(attacker, Mode, Range);
            copy.PilotDamageBonus = copy.PilotBonuses.Sandblaster + copy.PilotBonuses.ClusterHitter;
            copy.Marksman = attacker.StationaryThisTurn && attacker.HasSpa(PilotAbility.Marksman);
            copy.Sharpshooter = attacker.StationaryThisTurn && attacker.HasSpa(PilotAbility.Sharpshooter);
            copy.obliqueAttacker = attacker.HasSpa(PilotAbility.ObliqueAttacker);
            return copy;
        }

        internal AttackPreview WithoutSpotter()
        {
            var copy = this;
            copy.Spotterless = true;
            copy.IndirectModifier = 2;
            return copy;
        }

        internal AttackPreview WithHumanTro()
        {
            var copy = this;
            copy.HumanTro = true;
            return copy;
        }

        internal int FlakRollLimit(int availableRating) => Math.Min(availableRating, RollCount(AttackMethod.MultipleAttackRolls));

        internal AttackPreview WithAllocation(AttackMethod attackMethod, int? flakRolls = null, int? availableRating = null, int? heatRolls = null, int? availableHeat = null, int? availableAmmo = null, bool allowSinglePaired = true)
        {
            var copy = this;
            var allocation = default(WeaponRollAllocation);
            if (Mode == WeaponMode.Inferno && HeatRating.Present)
            {
                int limit = Math.Min(heatRollLimit, Damage.Minimal ? 1 : Damage.Points);
                int conversion = heatRolls ?? limit;
                if (conversion < 0 || conversion > limit)
                    return Unavailable("Inferno conversion exceeds the equipped SRM rating or normal damage pool.");
                copy.InfernoConversionLimit = limit;
                copy.InfernoConversion = conversion;
                copy.HeatRating = HeatRating.Minimal && conversion > 0 ? HeatRating : new DamagePotential(conversion);
                copy.HeatOnly = conversion > 0 && conversion >= (Damage.Minimal ? 1 : Damage.Points) && BonusDamage == 0;
                if (attackMethod == AttackMethod.Standard && conversion > 0)
                    copy.Damage = new DamagePotential(Math.Max(0, Damage.Points - conversion));
                heatRolls = attackMethod == AttackMethod.Standard ? null : conversion;
            }
            if (attackMethod == AttackMethod.Standard)
            {
                if (flakRolls is not (null or 0) || heatRolls is not (null or 0))
                    return Unavailable("Roll designation requires a point-roll method.");
            }
            else
            {
                int limit = Math.Min(FlakRating.Points, availableRating ?? FlakRating.Points);
                int rolls = copy.RollCount(attackMethod);
                int ammunition = UsesMunitions && Mode is not (WeaponMode.AcFlak or WeaponMode.Inferno or WeaponMode.Tracer or WeaponMode.AcTracer)
                    ? Math.Min(rolls, Math.Min(AmmunitionRating, availableAmmo ?? AmmunitionRating)) : 0;
                if (UsesMunitions && Mode is not (WeaponMode.AcFlak or WeaponMode.Inferno or WeaponMode.Tracer or WeaponMode.AcTracer) && ammunition < 1)
                    return Unavailable("No ammunition designation remains at this range.");
                copy.AmmunitionReserved = ammunition;
                if (PairedAmmunition)
                {
                    if (rolls == 1 && allowSinglePaired) copy.SinglePointAmmunition = true;
                    else
                    {
                        int pairs = ammunition / 2;
                        if (pairs == 0)
                            return Unavailable("This munition requires two points from its weapon rating.");
                        copy.AmmunitionReserved = 2 * pairs;
                        copy.discardedAmmunitionPoints = retainPairedRolls ? 0 : pairs;
                        rolls -= copy.discardedAmmunitionPoints;
                        ammunition = retainPairedRolls ? 2 * pairs : pairs;
                    }
                }
                int heatLimit = Math.Min(copy.heatRollLimit, availableHeat ?? copy.heatRollLimit);
                int assigned = flakRolls ?? (HasCompetingDesignation && Number <= 12 && !heatRolls.HasValue ? 0 :
                    Math.Min(limit, Math.Max(0, rolls - ammunition - (heatRolls ?? 0))));
                int assignedHeat = heatRolls ?? (HasCompetingDesignation && !flakRolls.HasValue ? 0 :
                    Math.Min(heatLimit, Math.Max(0, rolls - ammunition - assigned)));
                if (assignedHeat > heatLimit || copy.HeatOnly && assignedHeat != rolls ||
                    !WeaponRollAllocation.TryCreate(rolls, limit, assigned, assignedHeat, ammunition, out allocation))
                    return Unavailable("Designation exceeds the available ratings or rolls.");
            }
            copy.method = attackMethod;
            copy.Allocation = allocation;
            return copy;
        }

        private int minimalBonus;
        internal int BonusDamage => RearBonus + minimalBonus + PilotDamageBonus;
        internal int RawMaximumDamage => ModifyDamage((Damage.Minimal ? 1 : Damage.Points) + BonusDamage);
        private int RawMinimumDamage => Damage.Minimal ? ModifyDamage(BonusDamage) : RawMaximumDamage;
        public int MaximumDamage => MagneticPulse
            ? method == AttackMethod.Standard ? 0 : Defense.Resolve(Math.Max(0, RollCount(method) - Allocation.SpecialAmmunition), 0, 0).Damage
            : Defense.Resolve(RawMaximumDamage, 0, HeatRating.Minimal ? 1 : HeatRating.Points).Damage;
        public int MinimumDamageOnHit => MagneticPulse ? 0 : Defense.Resolve(RawMinimumDamage, 0, HeatRating.Points).Damage;
        internal int RollCount(AttackMethod method) => method == AttackMethod.Standard ? 1 :
            ExpandedRangeBase.HasValue && RawMaximumDamage == 0 && !HeatOnly ? 0 :
            HeatOnly ? Math.Max(1, heatRollLimit) : Math.Max(1, (PairedAmmunition || Mode == WeaponMode.AcFlechette
                ? ModifyDamage((allocatedBasePoints ?? AmmunitionRating) + BonusDamage) : RawMaximumDamage)
                - discardedAmmunitionPoints);
        internal int ModifyDamage(int points, Action<string> trace = null)
        {
            if (HalveDamage && points > 0)
            {
                int next = Math.Max(1, points / 2);
                trace?.Invoke($"Underwater non-ENE damage: {points} ÷ 2 → {next} (minimum 1).");
                points = next;
            }
            if (Marksman && points > 0)
            {
                int next = Math.Max(1, points / 2);
                trace?.Invoke($"Marksman SPA damage: {points} ÷ 2 → {next} (minimum 1).");
                points = next;
            }
            if (multiTaskerHalf && points > 0)
            {
                int half = Math.Max(1, points / 2);
                trace?.Invoke($"Multi-Tasker split damage: {points} ÷ 2 → {half}.");
                points = half;
            }
            return points;
        }

        public double HitChance(AttackMethod method)
        {
            if (!Legal) return 0;
            if (method == AttackMethod.Standard || AmmunitionTolerance == 0 && OrdinaryPointNumber == Number)
                return AttackResolution.HitChance(Number - AmmunitionTolerance, RollCount(method), method);
            int ordinary = RollCount(method) - Allocation.SpecialAmmunition;
            int ammoNumber = Number - AmmunitionTolerance;
            if (method == AttackMethod.MultipleAttackRolls)
                return 1 - Math.Pow(1 - CombatGeometry.SuccessfulRolls(OrdinaryPointNumber) / 36.0, ordinary) *
                    Math.Pow(1 - CombatGeometry.SuccessfulRolls(ammoNumber) / 36.0, Allocation.SpecialAmmunition);
            double miss = 0;
            for (int pilot = 1; pilot <= 6; pilot++)
                miss += Math.Pow(Math.Clamp(OrdinaryPointNumber - pilot - 1, 0, 6) / 6.0, ordinary) *
                    Math.Pow(Math.Clamp(ammoNumber - pilot - 1, 0, 6) / 6.0, Allocation.SpecialAmmunition);
            return 1 - miss / 6;
        }

        public double PointHitChance => Legal
            ? CombatGeometry.SuccessfulRolls(method == AttackMethod.Standard ? Number - AmmunitionTolerance : OrdinaryPointNumber) / 36.0 : 0;

        public double DamageChance(AttackMethod method) => Outcome(method).DamageChance;
        public int MinimumDamage(AttackMethod method) => Outcome(method).MinimumDamage;

        public double FlakPointChance => Legal && Allocation.Flak > 0
            ? CombatGeometry.SuccessfulRolls(Number - 2) / 36.0 : 0;

        public double AmmunitionPointChance => Legal && Allocation.SpecialAmmunition > 0
            ? CombatGeometry.SuccessfulRolls(Number - AmmunitionTolerance) / 36.0 : 0;

        public AttackOdds Outcome(AttackMethod method)
        {
            if (!Legal || MagneticPulse && method == AttackMethod.Standard) return default;
            if (MagneticPulse || WeaponSpecialist || Defense.ChangesDamage || HeatRating.Present || AmmunitionTolerance > 0 || SinglePointAmmunition || OrdinaryPointNumber != Number)
                return WeaponOdds.Calculate(this, method);
            double hit = PointHitChance;
            double flak = CombatGeometry.SuccessfulRolls(Number - 2) / 36.0;
            if (method == AttackMethod.Standard)
            {
                double near = FlakAvailable ? flak - hit : 0;
                int maxOnFlak = ModifyDamage(FlakRating.Minimal ? 1 : FlakRating.Points);
                int minOnFlak = FlakRating.Minimal ? 0 : maxOnFlak;
                double chance = hit * PositiveChance(MinimumDamageOnHit, MaximumDamage) +
                    near * PositiveChance(minOnFlak, maxOnFlak);
                double expected = hit * (MinimumDamageOnHit + MaximumDamage) / 2 +
                    near * (minOnFlak + maxOnFlak) / 2;
                int min = 1 - hit - near > 1e-10 ? 0 :
                    hit == 0 ? minOnFlak : near == 0 ? MinimumDamageOnHit : Math.Min(MinimumDamageOnHit, minOnFlak);
                int max = Math.Max(hit > 0 ? MaximumDamage : 0, near > 0 ? maxOnFlak : 0);
                return new AttackOdds(chance, expected, min, max);
            }

            int flakRolls = Allocation.Flak;
            int normalRolls = RollCount(method) - flakRolls;
            int minimal = Damage.Minimal && normalRolls > 0 ? 1 : 0;
            normalRolls -= minimal;
            double noDamage = NoPointDamage(hit, flak, normalRolls, flakRolls, minimal);
            if (method == AttackMethod.DualFactor)
            {
                noDamage = 0;
                for (int pilot = 1; pilot <= 6; pilot++)
                    noDamage += NoPointDamage(Math.Clamp(7.0 + pilot - Number, 0, 6) / 6,
                        Math.Clamp(9.0 + pilot - Number, 0, 6) / 6, normalRolls, flakRolls, minimal) / 6;
            }
            return new AttackOdds(1 - noDamage, hit * (normalRolls + 0.5 * minimal) + flak * flakRolls,
                (hit == 1 ? normalRolls : 0) + (flak == 1 ? flakRolls : 0),
                (hit > 0 ? normalRolls + minimal : 0) + (flak > 0 ? flakRolls : 0));
        }

        private static double PositiveChance(int min, int max) => min > 0 ? 1 : max > 0 ? 0.5 : 0;
        private static double NoPointDamage(double hit, double flak, int normalRolls, int flakRolls, int minimal) =>
            Math.Pow(1 - hit, normalRolls) * Math.Pow(1 - flak, flakRolls) * (1 - hit * minimal / 2);

        internal static AttackPreview Unavailable(string reason) =>
            new AttackPreview(reason, 0, WeaponRange.Outside, 0, 0, 0, 0, 0, 0, 0);
    }

    public readonly struct Sight
    {
        public string BlockedBy { get; }
        public bool Woods { get; }
        public int VegetationModifier { get; }
        public int Fields { get; }
        public bool Cover { get; }
        public bool Underwater { get; }
        public int Smoke { get; }
        internal Hex? ShieldingWall { get; }
        internal Hex? CoverHex { get; }
        public Hex? CoverBuilding { get; }

        internal Sight(string blocked, bool woods = false, bool cover = false, bool underwater = false, Hex? coverBuilding = null, int smoke = 0,
            Hex? coverHex = null, Hex? shieldingWall = null, int fields = 0, int advancedVegetation = 0)
        {
            BlockedBy = blocked;
            Woods = woods || advancedVegetation > 0;
            VegetationModifier = Math.Max(woods ? 1 : 0, advancedVegetation);
            Cover = cover;
            Underwater = underwater;
            CoverBuilding = coverBuilding;
            Smoke = smoke;
            CoverHex = coverHex;
            ShieldingWall = shieldingWall;
            Fields = fields;
        }

    }

    public static partial class CombatGeometry
    {
        private const double EdgeTolerance = 1e-8;
        private static readonly double Apothem = Math.Sqrt(3) / 2;

        public static WeaponRange RangeOf(int hexes, bool underwater = false)
        {
            int inches = hexes * 2 * (underwater ? 2 : 1);
            if (inches <= 6) return WeaponRange.Short;
            if (inches <= 24) return WeaponRange.Medium;
            return inches <= 42 ? WeaponRange.Long : WeaponRange.Outside;
        }

        public static int SuccessfulRolls(int number)
        {
            int hits = 0;
            for (int roll = Math.Max(2, number); roll <= 12; roll++)
                hits += 6 - Math.Abs(7 - roll);
            return hits;
        }

        public static bool InArc(Hex origin, HexDirection facing, Hex target)
        {
            var (x, z) = origin.ToPlane();
            var (tx, tz) = target.ToPlane();
            double angle = (int)facing * Math.PI / 3;
            // The diagram's boundary is the rear base edge. At least half a
            // symmetric target base is in arc when its center is on that line.
            return (tx - x) * Math.Sin(angle) + (tz - z) * Math.Cos(angle) >= -Apothem - EdgeTolerance;
        }

        public static AttackPreview Preview(BattlefieldMap map, UnitState attacker, UnitState target,
            WeaponMode mode = WeaponMode.Direct, UnitState spotter = null, bool spotterFiring = false, bool targetingOnly = false)
        {
            if (target == null || attacker == null || target.Team == attacker.Team || target.Carrier != null || target.IsDestroyed || target.Definition.Profile == null)
                return AttackPreview.Unavailable("Select an opposing unit.");
            return Evaluate(map, attacker, target.Position, target, false, mode, spotter, spotterFiring, targetingOnly);
        }

        internal static AttackPreview PreviewSwarmRetarget(BattlefieldMap map, UnitState attacker, UnitState target) =>
            Evaluate(map, attacker, target.Position, target, false, WeaponMode.LongRangeMissiles).WithSwarmPayload();

        public static AttackPreview PreviewBuilding(BattlefieldMap map, UnitState attacker, Hex target)
        {
            if (!map.Contains(target) || !map.HasStructureAt(target))
                return AttackPreview.Unavailable("Select a building.");
            return Evaluate(map, attacker, target, null, true);
        }

        private static AttackPreview Evaluate(BattlefieldMap map, UnitState attacker, Hex target, UnitState unit, bool building,
            WeaponMode mode = WeaponMode.Direct, UnitState spotter = null, bool spotterFiring = false, bool targetingOnly = false)
        {
            var profile = attacker?.Definition.Profile;
            if (profile == null || !map.Contains(attacker.Position) || !map.Contains(target))
                return AttackPreview.Unavailable("An on-map unit profile is required.");
            if (attacker.HullDown && profile.IsVehicle && (mode != WeaponMode.Turret || targetingOnly))
                return AttackPreview.Unavailable("A hull down vehicle can fire only its TUR profile.");
            if (attacker.DiggingIn) return AttackPreview.Unavailable("Infantry digging in cannot attack this turn.");
            if (!attacker.CanAttack)
                return AttackPreview.Unavailable("Attacker cannot fire (shutdown, stunned crew or destruction).");
            if (map.Environment?.CanAttack(attacker) == false)
                return AttackPreview.Unavailable("Current wind restrictions prevent this attack.");
            if (attacker.Movement == MovementMode.Sprint)
                return AttackPreview.Unavailable("A sprinting unit cannot attack.");

            if ((uint)mode > (uint)WeaponMode.SwarmILrm) return AttackPreview.Unavailable("Unknown weapon mode.");
            var targetProfile = unit?.Definition.Profile;
            var originBuilding = map.BuildingAt(attacker.Position);
            var targetStructure = map.BuildingAt(target);
            bool adjacentInterior = HasAdjacentInteriorSight(map, attacker, unit);
            if (unit?.IsInteriorInfantry == true && targetStructure is { Collapsed: false } && !adjacentInterior)
                return AttackPreview.Unavailable(attacker.IsInteriorInfantry && attacker.Position.Distance(target) == 1
                    ? "Adjacent interiors must share an absolute floor elevation." :
                    "Attack the building to hit its infantry occupant.");
            if (mode == WeaponMode.Torpedo && (attacker.OnBridgeDeck || unit.OnBridgeDeck || map[attacker.Position].TerrainId != "water" || map[target].TerrainId != "water" ||
                attacker.Airborne || unit.Airborne))
                return AttackPreview.Unavailable("Torpedoes require a water launch and target hex.");
            var ammunition = AlternateAmmunition.Type(mode);
            if (ammunition != SpecialMunitions.None && !AlternateAmmunition.Fitted(attacker, mode))
                return AttackPreview.Unavailable("The unit did not equip this ammunition at setup.");
            string code = WeaponCode(mode);
            if (code != null && !profile.HasRatedAbility(code)) return AttackPreview.Unavailable("No matching weapon ability.");
            int distance = attacker.Position.Distance(target);
            var sight = Trace(map, attacker.Position, target, building, profile, targetProfile, SightAltitude(map, attacker), SightAltitude(map, unit),
                torpedo: mode == WeaponMode.Torpedo, attackerHullDown: attacker.HullDown, targetHullDown: unit?.HullDown == true);
            if (profile.IsInfantry && attacker.BuildingPosition == BuildingPosition.Interior &&
                originBuilding is { Collapsed: false } && !adjacentInterior && !target.Equals(attacker.Position))
            {
                var reciprocal = Trace(map, target, attacker.Position, targetBuilding: true,
                    attackerProfile: targetProfile, attackerAltitude: SightAltitude(map, unit));
                if (reciprocal.BlockedBy != null) return AttackPreview.Unavailable("The target cannot see the firing unit's building.");
            }
            bool indirect = mode is WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect;
            bool spotterless = indirect && spotter == null && attacker.HasSpa(PilotAbility.ObliqueAttacker);
            if (indirect)
            {
                if (!spotterless && (spotter == null || spotter == attacker || spotter.Team != attacker.Team || !spotter.CanAttack || spotter.Routed || spotter.DiggingIn ||
                    spotter.Movement == MovementMode.Sprint || spotter.Position.Distance(target) > 21))
                    return AttackPreview.Unavailable("Indirect fire needs an eligible friendly spotter within 21 hexes.");
                if (sight.Underwater || unit.WaterDepthOn(map[target]) >= targetProfile.Height ||
                    spotterless && !attacker.Airborne && attacker.WaterDepthOn(map[attacker.Position]) >= profile.Height)
                    return AttackPreview.Unavailable("Indirect fire cannot engage a submerged unit.");
                sight = spotterless ? new Sight(null) :
                    Trace(map, spotter.Position, target, attackerProfile: spotter.Definition.Profile, targetProfile: targetProfile,
                        attackerAltitude: SightAltitude(map, spotter), targetAltitude: SightAltitude(map, unit),
                        attackerHullDown: spotter.HullDown, targetHullDown: unit?.HullDown == true);
            }
            var environment = map.Environment?.AttackModifiers(map, attacker, attacker.Position, target, weapon: true) ?? default;
            if (ammunition == SpecialMunitions.Tracer) environment = environment.WithTracer();
            int depth = building ? 0 : unit.WaterDepthOn(map[target]);
            bool submerged = depth > 0 && depth >= targetProfile.Height;
            bool torpedo = mode == WeaponMode.Torpedo;
            bool underwater = sight.Underwater && !torpedo;
            bool halve = underwater && depth > 0 && !profile.HasAbility("ENE");
            int rear = building ? 0 : RearBonus(unit, attacker.Position);
            var range = RangeOf(distance, underwater);
            if (range == WeaponRange.Outside && !targetingOnly && !underwater && !torpedo && !indirect &&
                !attacker.Airborne && unit?.Airborne != true && map.HasRule(OptionalBattleRules.ExpandedRanges))
                range = distance <= 30 ? WeaponRange.Extreme : WeaponRange.Horizon;
            bool expanded = range is WeaponRange.Extreme or WeaponRange.Horizon;
            var observer = expanded ? ExpandedRangeObserver(map, attacker, target, unit, building) : null;
            if (expanded && observer == null)
                return AttackPreview.Unavailable("Expanded range requires a friendly observer with LOS and sensor contact.");
            var damageRange = expanded ? WeaponRange.Long : range;
            var printed = code == null ? attacker.Definition.PrintedWeaponDamage(damageRange) : profile.RangeAbility(code, damageRange);
            var potential = attacker.EffectiveWeaponDamage(printed, out var engineSteps);
            var originalPotential = potential;
            bool fullProfile = AlternateAmmunition.UsesFullProfile(mode);
            var flak = fullProfile && unit?.QualifiesForFlak == true ? attacker.AbilityDamage("FLK", range) : default;
            var heat = fullProfile && !building ? attacker.AbilityDamage("HT", range) : default;
            if (mode == WeaponMode.SemiGuidedIndirect)
            {
                var lrm = attacker.AbilityDamage("LRM", WeaponRange.Long);
                if (lrm.Points < potential.Points || lrm.Points == 0 && potential.Minimal && !lrm.Minimal) potential = lrm;
            }
            var equippedRating = mode == WeaponMode.Tracer ? attacker.AbilityDamage("AC", damageRange) :
                AlternateAmmunition.IsSwarm(mode) ? attacker.AbilityDamage("LRM", damageRange) : potential;
            int ammoRating = equippedRating.Minimal ? 1 : equippedRating.Points;
            bool conventionalInfantry = targetProfile?.Kind == UnitKind.ConventionalInfantry;
            bool paired = false, extraCritical = false, pulse = false;
            int ammoModifier = 0;
            string ammoRestriction = null;
            switch (ammunition)
            {
                case SpecialMunitions.Swarm or SpecialMunitions.SwarmI when ammoRating == 0:
                    ammoRestriction = "Swarm requires an LRM rating at this range.";
                    break;
                case SpecialMunitions.Tracer when ammoRating == 0:
                    ammoRestriction = "Tracer requires an AC rating at this range.";
                    break;
                case SpecialMunitions.ArmorPiercing when targetProfile?.IsInfantry == false && potential.Present:
                    ammoModifier = 1;
                    paired = extraCritical = true;
                    if (!potential.Minimal) potential = new DamagePotential(Math.Max(1, potential.Points - 1));
                    break;
                case SpecialMunitions.AcFlak:
                    if (unit?.QualifiesForFlak != true) ammoRestriction = "AC flak requires an airborne or flight-qualified target.";
                    else if (originalPotential.Present)
                    {
                        flak = originalPotential;
                        potential = attacker.WeaponDamage(range);
                        heat = attacker.AbilityDamage("HT", range);
                    }
                    else ammoRestriction = "No AC ammunition rating at this range.";
                    break;
                case SpecialMunitions.Flechette:
                    paired = true;
                    if (!potential.Minimal) potential = new DamagePotential(conventionalInfantry ? potential.Points * 2 : potential.Points / 2);
                    break;
                case SpecialMunitions.DeadFire:
                    if (range == WeaponRange.Outside ||
                        !(range < WeaponRange.Medium && profile.RangeAbility(code, WeaponRange.Medium).Present ||
                          range < WeaponRange.Long && profile.RangeAbility(code, WeaponRange.Long).Present))
                        ammoRestriction = "Dead-fire missiles shorten this weapon's maximum range by one bracket.";
                    if (potential.Present) potential = new DamagePotential(potential.Points + 1, potential.Minimal);
                    break;
                case SpecialMunitions.Inferno when unit?.TracksHeat == true:
                    heat = potential;
                    potential = attacker.WeaponDamage(range);
                    break;
                case SpecialMunitions.TandemCharge when potential.Present:
                    extraCritical = targetProfile?.IsInfantry == false;
                    if (conventionalInfantry) potential = new DamagePotential(Math.Max(0, potential.Points - 1));
                    break;
                case SpecialMunitions.MagneticPulse:
                    if (conventionalInfantry) ammoRestriction = "Magnetic-pulse missiles have no effect on conventional infantry.";
                    else pulse = true;
                    rear = 0;
                    break;
            }
            if (expanded)
                potential = new DamagePotential(range == WeaponRange.Extreme ? Math.Max(0, potential.Points - 1) : potential.Points / 2);
            var beforeHullDown = potential;
            potential = attacker.ModifyHullDownDamage(potential);
            heat = attacker.ModifyHullDownDamage(heat);
            flak = attacker.ModifyHullDownDamage(flak);
            bool heatOnly = !potential.Present && heat.Present && !building;
            if (heatOnly) { flak = default; rear = 0; }
            int movement = AttackerMovementModifier(attacker);
            int shield = profile.HasAbility("SHLD") ? 1 : 0, rearMode = mode == WeaponMode.Rear ? 1 : 0;
            int attackModifier = movement + attacker.WeaponAttackPenalty + profile.FireControlPenalty + shield + rearMode + ammoModifier;
            int stealth = unit?.StealthActive == true ? StealthModifier(targetProfile, range) : 0;
            var targetFactors = building ? new TargetAttackFactors(-4, 0, 0, 0, 0, 0) : ReadTargetFactors(unit, rear > 0);
            int targetModifier = targetFactors.Total + stealth;
            var rangeFactors = PilotRules.RangeFactors(attacker, range, indirect);
            int rangeModifier = rangeFactors.Base + rangeFactors.Mastery + rangeFactors.Sniper;
            int woods = Math.Max(0, sight.VegetationModifier - (map.CommandBattle?.CampaignWoodsExposed(unit) == true ? 1 : 0)) + sight.Fields, cover = sight.Cover ? 1 : 0, water = underwater ? 1 : 0;
            string reason = sight.BlockedBy ?? ammoRestriction;
            if (reason == null)
            {
                bool inArc = attacker.Position.Equals(target) || !profile.HasFacing || InArc(attacker.Position, attacker.Facing, target);
                if (mode == WeaponMode.Rear ? inArc : !inArc && mode != WeaponMode.Turret && !attacker.HasSpa(PilotAbility.NaturalGrace))
                    reason = "Outside firing arc.";
                else if (range == WeaponRange.Outside) reason = "Beyond weapon range.";
                else if (!targetingOnly && !potential.Present && !heatOnly && !(expanded && originalPotential.Present && ammunition == SpecialMunitions.None))
                    reason = "No weapon damage at this range.";
            }
            var defense = new WeaponDefense(attacker, unit, mode, unit != null &&
                (!targetProfile.HasFacing || InArc(target, unit.Facing, attacker.Position)), flak.Present);
            var preview = new AttackPreview(reason, distance, range, profile.Skill, attackModifier, targetModifier,
                rangeModifier, woods, cover, water, potential, submerged, rear, halve,
                partiallySubmerged: depth > 0 && !submerged, coverBuilding: sight.CoverBuilding, airborneTarget: unit?.Airborne == true, flak: flak, stealth: stealth)
                .WithCommandAttack(attacker.Berserk ? -1 : 0)
                .WithAbilities(mode, heat, heatOnly, defense)
                .WithPostureDamage(attacker.HullDown && mode != WeaponMode.Turret ? beforeHullDown : null)
                .WithExpandedRange(expanded ? originalPotential.Points : null, observer, sight.Fields)
                .WithAudit(new WeaponAttackFactors(printed, originalPotential, potential, code, ammunition, movement,
                    (int)attacker.Readout.Heat, attacker.Readout.Received(CriticalKind.FireControl) * 2,
                    attacker.MagneticPulseActive ? 1 : 0, profile.FireControlPenalty, shield, rearMode, ammoModifier,
                    attacker.Readout.Received(CriticalKind.Weapon), attacker.Readout.Received(CriticalKind.Engine),
                    targetFactors, rangeModifier, attacker.HasSpa(PilotAbility.JumpingJack) && attacker.Movement == MovementMode.Jump,
                    engineSteps, attacker.Definition.CampaignUnrearmed),
                    environment, sight.Smoke,
                    sight.CoverHex, rangeFactors, sight.ShieldingWall)
                .WithAmmunition(ammoRating, paired, extraCritical, pulse, ammunition == SpecialMunitions.Flechette && conventionalInfantry);
            if (!targetingOnly && !(expanded && !potential.Present)) preview = preview.WithPilotAttack(attacker);
            int tolerance = mode switch
            {
                WeaponMode.Precision when MovementTargetModifier(unit) >= 2 => 2,
                WeaponMode.LrmHeatSeeker or WeaponMode.SrmHeatSeeker when unit.Readout.Heat != HeatStage.Cool => 2,
                WeaponMode.LrmListenKill or WeaponMode.SrmListenKill => 1,
                _ => 0
            };
            if (indirect) return spotterless ? preview.WithoutSpotter() : preview.WithSpotter(spotter, spotterFiring);
            return preview.WithAmmunitionTolerance(tolerance);
        }

        public static bool CanEquipAmmunition(UnitProfile profile, SpecialMunitions ammunition)
        {
            if (ammunition == SpecialMunitions.None) return true;
            if (profile == null || profile.IsInfantry) return false;
            for (var mode = WeaponMode.Precision; mode <= WeaponMode.SwarmILrm; mode++)
            {
                if (AlternateAmmunition.Type(mode) != ammunition) continue;
                string code = mode switch
                {
                    WeaponMode.Tracer => "AC",
                    WeaponMode.SwarmWeapons or WeaponMode.SwarmIWeapons => "LRM",
                    _ => WeaponCode(mode)
                };
                if (code == null || !profile.HasRatedAbility(code)) continue;
                if (mode == WeaponMode.SemiGuidedIndirect && !profile.HasRatedAbility("LRM")) continue;
                if (mode is WeaponMode.LrmDeadFire or WeaponMode.SrmDeadFire &&
                    !profile.RangeAbility(code, WeaponRange.Medium).Present && !profile.RangeAbility(code, WeaponRange.Long).Present)
                    continue;
                return true;
            }
            return false;
        }

        internal static string WeaponCode(WeaponMode mode) => mode switch
        {
            WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect => "IF",
            WeaponMode.Autocannon or WeaponMode.Precision or WeaponMode.ArmorPiercing or WeaponMode.AcFlak or WeaponMode.AcFlechette or WeaponMode.AcTracer => "AC",
            WeaponMode.LongRangeMissiles or WeaponMode.LrmHeatSeeker or WeaponMode.SemiGuidedLrm or WeaponMode.LrmDeadFire or
                WeaponMode.LrmListenKill or WeaponMode.LrmMagneticPulse or WeaponMode.SwarmLrm or WeaponMode.SwarmILrm => "LRM",
            WeaponMode.ShortRangeMissiles or WeaponMode.SrmHeatSeeker or WeaponMode.Inferno or WeaponMode.SrmDeadFire or
                WeaponMode.SrmListenKill or WeaponMode.TandemCharge or WeaponMode.SrmMagneticPulse => "SRM",
            WeaponMode.Rear => "REAR",
            WeaponMode.Turret => "TUR",
            WeaponMode.Torpedo => "TOR",
            _ => null
        };

        internal static bool HasAbility(UnitProfile profile, string code) => profile?.HasAbility(code) == true;

        internal static int RearBonus(UnitState target, Hex origin)
        {
            if (target.Definition.Profile?.HasFacing == false) return 0;
            var (x, z) = target.Position.ToPlane();
            var (fromX, fromZ) = origin.ToPlane();
            double angle = (int)target.Facing * Math.PI / 3;
            double rear = -(fromX - x) * Math.Sin(angle) - (fromZ - z) * Math.Cos(angle);
            double side = (fromX - x) * Math.Cos(angle) - (fromZ - z) * Math.Sin(angle);
            // At a vertex the defender can choose the non-rear side.
            return rear > Math.Sqrt(3) * Math.Abs(side) + EdgeTolerance ? 1 : 0;
        }

        internal static int AttackerMovementModifier(UnitState unit) => unit.Definition.Profile?.IsInfantry == true ? 0 :
            unit.Movement == MovementMode.Jump ? unit.HasSpa(PilotAbility.JumpingJack) ? 1 : 2 :
            unit.Movement == MovementMode.Standstill || !unit.CanMove ? -1 : 0;

        internal static int TargetModifier(UnitState unit) => ReadTargetFactors(unit).Total;

        internal static TargetAttackFactors ReadTargetFactors(UnitState unit, bool rear = false)
        {
            bool jump = unit.CanMove && unit.Movement == MovementMode.Jump;
            int jumpJets = jump ? unit.Definition.Profile.JumpTmmAdjustment : 0;
            int movement = RawMovementTargetModifier(unit);
            int command = unit.Berserk && movement > 0 ? -1 : 0;
            return new TargetAttackFactors(movement - (jump ? 1 + jumpJets : 0),
                jump ? 1 : 0, jumpJets, unit.Airborne ? 1 : 0, unit.Definition.Profile?.Kind == UnitKind.BattleArmor ? 1 : 0,
                unit.DroppedThisTurn ? 3 : 0, unit.HitTheDeck ? 1 : 0, unit.InFieldworks ? 2 : 0, unit.HullDown && !rear ? 1 : 0, command);
        }

        private static int StealthModifier(UnitProfile profile, WeaponRange range) =>
            profile?.HasAbility("STL") != true || profile.Kind == UnitKind.ConventionalInfantry ? 0 : range switch
            {
                WeaponRange.Short when profile.Kind == UnitKind.BattleArmor => 1,
                WeaponRange.Medium => 1,
                WeaponRange.Long or WeaponRange.Extreme or WeaponRange.Horizon => 2,
                _ => 0
            };

        private static int MovementTargetModifier(UnitState unit)
        {
            int value = RawMovementTargetModifier(unit);
            return value > 0 && unit.Berserk ? value - 1 : value;
        }

        private static int RawMovementTargetModifier(UnitState unit) => unit.Bogged ? 0 : !unit.CanMove ? -4 :
            unit.HasStationaryDefense || unit.Movement == MovementMode.Standstill || unit.Movement == MovementMode.Minimum ? 0 :
            unit.Movement == MovementMode.Jump ?
                unit.JumpTmm + 1 + unit.Definition.Profile.JumpTmmAdjustment :
            unit.Movement == MovementMode.Swim ? unit.SwimTmm :
            unit.GroundTmm + (unit.NimbleMove ? 1 : 0);

        public static bool HasAdjacentInteriorSight(BattlefieldMap map, UnitState attacker, UnitState target) =>
            attacker?.IsInteriorInfantry == true && target?.IsInteriorInfantry == true &&
            attacker.Position.Distance(target.Position) == 1 && attacker.LevelOn(map[attacker.Position]) == target.LevelOn(map[target.Position]);

        internal static int? SightAltitude(BattlefieldMap map, UnitState unit) => unit == null ? null :
            unit.Altitude ?? unit.BridgeDeckLevel ?? unit.SubmergedLevel ?? (unit.BuildingPosition != BuildingPosition.Ground
                ? unit.LevelOn(map[unit.Position]) : (int?)null);

        internal static bool CanJump(BattlefieldMap map, Hex from, Hex to, int jumpMove, UnitProfile profile = null,
            bool roof = false, int originLevel = 0, int? bridgeDeck = null)
        {
            Tile landing = map[to];
            if (map.LiveBridgeAt(from) is { } overhead && map[from].Elevation + originLevel < overhead.DeckLevel)
                return false;
            long ceiling = (long)map[from].Elevation + originLevel + jumpMove / 2;
            if (bridgeDeck.HasValue) landing = new Tile("paved", bridgeDeck.Value);
            if (roof)
            {
                if (landing.Wall && landing.Elevation + landing.BuildingHeight * 2L > ceiling && profile?.IsInfantry != true) return false;
                landing = GroundMovement.RoofSurface(landing);
            }
            if (map.LiveBridgeAt(to) is { } overheadAtDestination && landing.Elevation < overheadAtDestination.DeckLevel ||
                !map.HasBridgeClearance(to, GroundMovement.Level(landing, profile), profile?.Height ?? 2, bridgeDeck.HasValue) ||
                landing.BuildingHeight > 0 || landing.Elevation > ceiling || !GroundMovement.CanOccupy(landing, profile) ||
                landing.TerrainId is not ("clear" or "rough" or "woods" or "water" or "rubble" or "ultra-rubble" or "ice" or "paved" or "planted-fields")) return false;
            var (x, z) = from.ToPlane();
            var (tx, tz) = to.ToPlane();
            foreach (var cell in Candidates(map, from, to))
                if (Math.Max(Top(map[cell]), cell.Equals(to) && bridgeDeck.HasValue ? bridgeDeck.Value : map.LiveBridgeAt(cell)?.DeckLevel ?? int.MinValue) > ceiling &&
                    Clip(cell, x, z, tx - x, tz - z, out _, out _, out _)) return false;
            return true;
        }

        private static UnitState ExpandedRangeObserver(BattlefieldMap map, UnitState shooter, Hex target, UnitState defender, bool building)
        {
            foreach (var observer in map.EnvironmentUnits)
            {
                if (observer == shooter || observer.Team != shooter.Team || !observer.CanAttack || observer.Definition.Profile == null) continue;
                int distance = observer.Position.Distance(target);
                if (distance > 5 && !ElectronicRules.CanExtendSensorRange(map, observer, target)) continue;
                if (Trace(map, observer.Position, target, building, observer.Definition.Profile, defender?.Definition.Profile,
                    SightAltitude(map, observer), SightAltitude(map, defender),
                    attackerHullDown: observer.HullDown, targetHullDown: defender?.HullDown == true).BlockedBy == null)
                    return observer;
            }
            return null;
        }

        private static long Top(Tile tile) => (long)tile.Elevation + Math.Max(tile.BuildingHeight, tile.TerrainId == "woods" ? 2 : 0);

        public static Sight Trace(BattlefieldMap map, Hex from, Hex to, bool targetBuilding = false,
            UnitProfile attackerProfile = null, UnitProfile targetProfile = null,
            int? attackerAltitude = null, int? targetAltitude = null, bool torpedo = false, bool targetPoint = false,
            bool attackerHullDown = false, bool targetHullDown = false)
        {
            if (sightMap == null || sightMap != map)
                return TraceUncached(map, from, to, targetBuilding, attackerProfile, targetProfile, attackerAltitude,
                    targetAltitude, torpedo, targetPoint, attackerHullDown, targetHullDown);
            var key = (from, to, targetBuilding, attackerProfile, targetProfile, attackerAltitude, targetAltitude,
                torpedo, targetPoint, attackerHullDown, targetHullDown);
            if (sights.TryGetValue(key, out var known))
            {
                AiProfile.LosHit();
                return known;
            }
            using var profile = AiProfile.Measure(AiOperation.LineOfSight);
            var sight = TraceUncached(map, from, to, targetBuilding, attackerProfile, targetProfile, attackerAltitude,
                targetAltitude, torpedo, targetPoint, attackerHullDown, targetHullDown);
            if (sights.Count < 2048) sights.Add(key, sight);
            return sight;
        }

        private static Sight TraceUncached(BattlefieldMap map, Hex from, Hex to, bool targetBuilding,
            UnitProfile attackerProfile, UnitProfile targetProfile,
            int? attackerAltitude, int? targetAltitude, bool torpedo, bool targetPoint,
            bool attackerHullDown, bool targetHullDown)
        {
            if (!map.Contains(from) || !map.Contains(to)) return new Sight("Outside battlefield.");
            Tile a = map[from], b = map[to];
            int targetLevel = targetAltitude ?? GroundMovement.Level(b, targetProfile);
            double aEye = (attackerAltitude ?? GroundMovement.Level(a, attackerProfile)) +
                (attackerProfile?.Height ?? 2) * (attackerHullDown ? 0.5 : 1);
            double bEye = targetLevel + (targetPoint ? 1 : targetBuilding ? b.BuildingHeight : targetProfile?.Height ?? 2) * (targetHullDown ? 0.5 : 1);
            if (targetBuilding && map.LiveBridgeAt(to) is { } bridge) bEye = bridge.DeckLevel + 1L;
            if (torpedo)
            {
                aEye = Math.Min(aEye, a.WaterSurface);
                bEye = Math.Min(bEye, b.WaterSurface);
            }
            bool submerged = a.TerrainId == "water" && aEye <= a.WaterSurface;
            bool targetUnder = !targetPoint && !targetBuilding && b.TerrainId == "water" && bEye <= b.WaterSurface;
            bool targetWet = !targetBuilding && b.TerrainId == "water" && (torpedo ||
                targetAltitude is { } waterLevel && waterLevel < b.WaterSurface ||
                !targetAltitude.HasValue && GroundMovement.WaterDepth(b, targetProfile) > 0);
            bool canTakeCover = !targetHullDown && !targetPoint && !targetBuilding && !targetAltitude.HasValue && (targetProfile?.IsMech ?? true);
            if ((targetUnder && !submerged) || (submerged && (!targetWet || a.WaterSurface != b.WaterSurface)))
                return new Sight("Water surface blocks line of sight.");
            if (from.Distance(to) == 1 && !targetBuilding && !targetPoint &&
                attackerProfile?.IsInfantry == true && targetProfile?.IsInfantry == true &&
                attackerAltitude is { } fromFloor && targetAltitude is { } toFloor &&
                map.InteriorLevel(from) == fromFloor && map.InteriorLevel(to) == toFloor && fromFloor != toFloor)
                return new Sight("Adjacent interiors must share an absolute floor elevation.");
            if (from.Distance(to) == 1 && a.BuildingHeight > 0 && b.BuildingHeight > 0 &&
                map.BuildingAt(from) == null && map.BuildingAt(to) == null &&
                a.Elevation != b.Elevation && !targetBuilding)
                return new Sight("Adjacent buildings at different levels block line of sight.");

            var (x, z) = from.ToPlane();
            var (tx, tz) = to.ToPlane();
            double dx = tx - x, dz = tz - z;
            var crossed = new List<Hex>();
            var edges = new Dictionary<long, List<Hex>>();
            foreach (var cell in Candidates(map, from, to))
            {
                if (!Clip(cell, x, z, dx, dz, out bool edge, out bool point, out double middle)) continue;
                if (!edge || point) crossed.Add(cell);
                else
                {
                    long key = (long)Math.Round(middle * 100000000);
                    if (!edges.TryGetValue(key, out var options)) edges.Add(key, options = new List<Hex>(2));
                    options.Add(cell);
                }
            }

            bool plantedFields = map.HasRule(OptionalBattleRules.PlantedFields);
            int fieldTarget = plantedFields && !targetAltitude.HasValue && !targetBuilding &&
                targetProfile?.IsInfantry == true && b.TerrainId == "planted-fields" ? 1 : 0;
            var initial = new Interference { WoodsModifier = !targetAltitude.HasValue && b.TerrainId == "woods",
                AdvancedVegetation = !targetAltitude.HasValue ? AdvancedTerrain.Density(b.TerrainId) : 0,
                Cover = canTakeCover && targetWet && !targetUnder };
            foreach (var cell in crossed)
            {
                var blocked = ReadCell(map, cell, from, to, aEye, bEye, submerged, canTakeCover, plantedFields, ref initial);
                if (blocked != null) return new Sight(blocked);
            }

            // The defender chooses at each shared border. Retain only distinct
            // nonblocking modifier states, so alternating favorable sides is legal.
            if (edges.Count == 0) return new Sight(null, initial.WoodsModifier, initial.Cover, submerged, initial.CoverBuilding, initial.Smoke, initial.CoverHex, initial.Wall, initial.FieldModifier + fieldTarget, initial.AdvancedVegetation);
            var candidates = new List<Interference> { initial };
            var next = new List<Interference>();
            foreach (var options in edges.Values)
            {
                next.Clear();
                foreach (var state in candidates)
                foreach (var cell in options)
                {
                    var candidate = state;
                    var blocked = ReadCell(map, cell, from, to, aEye, bEye, submerged, canTakeCover, plantedFields, ref candidate);
                    if (blocked != null) return new Sight(blocked);
                    if (!next.Exists(item => item.Key == candidate.Key)) next.Add(candidate);
                }
                (candidates, next) = (next, candidates);
            }
            var best = candidates[0];
            foreach (var state in candidates)
                if (state.Score > best.Score) best = state;
            return new Sight(null, best.WoodsModifier, best.Cover, submerged, best.CoverBuilding, best.Smoke, best.CoverHex, best.Wall, best.FieldModifier + fieldTarget, best.AdvancedVegetation);
        }

        private struct Interference
        {
            public int WoodsCount, Smoke, AdvancedObstruction, AdvancedVegetation;
            public double FieldInches;
            public int FieldModifier => (int)Math.Floor((FieldInches + EdgeTolerance) / 4);
            public bool WoodsModifier, Cover;
            public Hex? CoverBuilding, CoverHex, Wall;
            public int Score => (Math.Max(WoodsModifier ? 1 : 0, AdvancedVegetation) + (Cover ? 1 : 0) + Smoke + FieldModifier) * 2 + (Wall.HasValue ? 1 : 0);
            public (int Conditions, long Fields, int Obstruction, int Vegetation) Key => (WoodsCount * 32 + Smoke * 8 + (WoodsModifier ? 4 : 0) +
                (Cover ? 2 : 0) + (Wall.HasValue ? 1 : 0), (long)Math.Round(FieldInches * 100000000), AdvancedObstruction, AdvancedVegetation);
        }

        private static string ReadCell(BattlefieldMap map, Hex cell, Hex from, Hex to,
            double aEye, double bEye, bool submerged, bool canTakeCover, bool plantedFields, ref Interference state)
        {
            Tile target = map[to];
            Tile tile = map[cell];
            var building = map.BuildingAt(cell);
            if (building is { Collapsed: false } && (building == map.BuildingAt(from) || building == map.BuildingAt(to)))
                tile = new Tile(tile.TerrainId, tile.Elevation, waterSurface: tile.WaterSurface);
            if (submerged && (tile.TerrainId != "water" || tile.WaterSurface != target.WaterSurface))
                return "Underwater line leaves the water feature.";
            if (submerged && (tile.Elevation >= tile.WaterSurface ||
                Intervenes(tile.Elevation, cell, from, to, aEye, bEye)))
                return "Underwater terrain blocks line of sight.";
            long solid = (long)tile.Elevation + tile.BuildingHeight;
            if (Intervenes(solid, cell, from, to, aEye, bEye))
                return tile.BuildingHeight > 0 ? "Intervening building." : "Intervening elevation.";
            if (canTakeCover && cell.Distance(to) == 1 && solid == (long)target.Elevation + 1 && aEye <= bEye)
            {
                state.Cover = true;
                state.CoverHex ??= cell;
                if (tile.BuildingHeight > 0) state.CoverBuilding ??= cell;
            }
            if (tile.Wall && cell.Distance(to) == 1) state.Wall ??= cell;
            if (tile.TerrainId == "woods" && Intervenes((long)tile.Elevation + 2, cell, from, to, aEye, bEye))
            {
                if (2 * ++state.WoodsCount + state.AdvancedObstruction >= 6) return state.AdvancedObstruction == 0 ?
                    "Three intervening woods hexes." : "Intervening advanced vegetation blocks line of sight.";
                if (cell.Distance(from) > 1) state.WoodsModifier = true;
            }
            int density = AdvancedTerrain.Density(tile.TerrainId);
            if (!submerged && density > 0 && Intervenes((long)tile.Elevation + (density == 3 ? 3 : 2), cell, from, to, aEye, bEye))
            {
                // Six units of obstruction represent the published 3/2/1-hex cutoffs.
                state.AdvancedObstruction += density == 1 ? 2 : density == 2 ? 3 : 6;
                if (state.AdvancedObstruction + 2 * state.WoodsCount >= 6)
                    return "Intervening advanced vegetation blocks line of sight.";
                state.AdvancedVegetation = Math.Max(state.AdvancedVegetation, density);
            }
            if (plantedFields && tile.TerrainId == "planted-fields" && Intervenes(solid + 2, cell, from, to, aEye, bEye))
            {
                var (x, z) = from.ToPlane();
                var (tx, tz) = to.ToPlane();
                double dx = tx - x, dz = tz - z;
                if (Clip(cell, x, z, dx, dz, out _, out _, out _, out double fraction))
                    state.FieldInches += fraction * Math.Sqrt(dx * dx + dz * dz) / Apothem;
                if (state.FieldInches + EdgeTolerance >= 12) return "Intervening planted fields block line of sight.";
            }
            int smoke = submerged ? 0 : map.Environment?.SmokeAt(cell) ?? 0;
            if (smoke > 0 && Intervenes((long)tile.Elevation + smoke * 2, cell, from, to, aEye, bEye))
            {
                state.Smoke += smoke;
                if (2 * (state.WoodsCount + state.Smoke) + state.AdvancedObstruction >= 6) return "Intervening woods and smoke block line of sight.";
            }
            if (state.Smoke > 0 && 2 * (state.WoodsCount + state.Smoke) + state.AdvancedObstruction >= 6)
                return "Intervening woods and smoke block line of sight.";
            return null;
        }

        private static bool Intervenes(long height, Hex cell, Hex from, Hex to, double aEye, double bEye) =>
            (height >= aEye && height >= bEye) ||
            (cell.Distance(from) == 1 && height >= aEye) ||
            (cell.Distance(to) == 1 && height >= bEye);

        internal static bool AnyOnLine(BattlefieldMap map, Hex from, Hex to, Func<Hex, bool> predicate)
        {
            if (predicate(from) || predicate(to)) return true;
            var (x, z) = from.ToPlane();
            var (tx, tz) = to.ToPlane();
            foreach (var cell in Candidates(map, from, to))
                if (Clip(cell, x, z, tx - x, tz - z, out _, out _, out _) && predicate(cell)) return true;
            return false;
        }

        private static IEnumerable<Hex> Candidates(BattlefieldMap map, Hex from, Hex to)
        {
            var (ac, ar) = from.ToOffset();
            var (bc, br) = to.ToOffset();
            for (int row = Math.Max(0, Math.Min(ar, br) - 1); row <= Math.Min(map.Height - 1, Math.Max(ar, br) + 1); row++)
            for (int col = Math.Min(ac, bc); col <= Math.Max(ac, bc); col++)
            {
                var cell = Hex.FromOffset(col, row);
                if (!cell.Equals(from) && !cell.Equals(to)) yield return cell;
            }
        }

        // Clip the exact center line against all six half-planes of a flat-top hex.
        private static bool Clip(Hex hex, double x, double z, double dx, double dz, out bool edge, out bool point, out double middle) =>
            Clip(hex, x, z, dx, dz, out edge, out point, out middle, out _);

        private static bool Clip(Hex hex, double x, double z, double dx, double dz, out bool edge, out bool point, out double middle, out double fraction)
        {
            var (cx, cz) = hex.ToPlane();
            double enter = 0, exit = 1;
            edge = point = false;
            middle = fraction = 0;
            for (int side = 0; side < 6; side++)
            {
                double angle = side * Math.PI / 3;
                double nx = Math.Sin(angle), nz = Math.Cos(angle);
                double limit = Apothem - ((x - cx) * nx + (z - cz) * nz);
                double slope = dx * nx + dz * nz;
                if (Math.Abs(slope) < EdgeTolerance)
                {
                    if (limit < -EdgeTolerance) return false;
                    if (Math.Abs(limit) < EdgeTolerance) edge = true;
                }
                else if (slope < 0) enter = Math.Max(enter, limit / slope);
                else exit = Math.Min(exit, limit / slope);
                if (enter - exit > EdgeTolerance) return false;
            }
            fraction = Math.Max(0, exit - enter);
            point = fraction < EdgeTolerance;
            middle = (enter + exit) * 0.5;
            return true;
        }
    }
}
