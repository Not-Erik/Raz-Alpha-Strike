using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    public sealed class CombatAiWeights
    {
        public float hit = 0.28f, damage = 1.2f, destruction = 2.8f, critical = 0.55f;
        public float threat = 0.8f, role = 0.24f, excess = 0.25f, selfDamage = 1.25f, passThreshold = 0.11f;
    }

    public sealed class CombatUtilityAi
    {
        // Bin 128 also carries the tail. For unusually durable mod units the forecast
        // conservatively discounts the unresolved tail and does not count it as lethal.
        private const int DamageBinLimit = 128;
        private readonly CombatAiWeights weights;
        private readonly HeatRiskWeights heatWeights;
        private readonly CombinedArmsWeights special;
        private readonly AiDepth depth;

        public CombatUtilityAi(CombatAiWeights weights = null, HeatRiskWeights heatWeights = null,
            CombinedArmsWeights special = null, AiDifficulty difficulty = AiDifficulty.Normal)
        {
            this.weights = weights ?? new CombatAiWeights();
            this.heatWeights = heatWeights ?? new HeatRiskWeights();
            this.special = special ?? new CombinedArmsWeights();
            depth = AiDepth.For(difficulty);
        }

        public readonly struct Order
        {
            public readonly UnitState Target;
            public readonly WeaponMode Mode;
            public readonly PhysicalAttackIntent Physical;
            public readonly int Overheat;
            public readonly int? FlakRolls, HeatRolls;
            public readonly double ExpectedDamage, UsefulDamage, DestructionGain;
            public readonly double Utility;
            internal Order(UnitState target, WeaponMode mode, PhysicalAttackIntent physical, int overheat, Value value,
                int? flakRolls = null, int? heatRolls = null)
            {
                Target = target;
                Mode = mode;
                Physical = physical;
                Overheat = overheat;
                FlakRolls = flakRolls;
                HeatRolls = heatRolls;
                ExpectedDamage = value.Expected;
                UsefulDamage = value.Useful;
                DestructionGain = value.Kill;
                Utility = value.Utility;
            }

            public bool Commit(BattleTurn turn, UnitState attacker) => Target == null ? turn.SkipAttack(attacker) :
                Physical != PhysicalAttackIntent.None ? turn.DeclareMelee(attacker, Target) :
                turn.DeclareAttack(attacker, Target, Overheat, FlakRolls, Mode, HeatRolls);
        }

        internal readonly struct Value
        {
            internal readonly double Expected, Useful, Kill, Critical, Hit, Threat, Role, Self, Reserved, Utility;
            private readonly HeatRiskAi.Forecast? heat;
            private readonly double heatCost, specialUtility;
            internal Value(double expected, double useful, double kill, double critical, double hit, double threat,
                double role, double self, double reserved, double utility, HeatRiskAi.Forecast? heat, double heatCost, double specialUtility)
            {
                Expected = expected; Useful = useful; Kill = kill; Critical = critical; Hit = hit;
                Threat = threat; Role = role; Self = self; Reserved = reserved; Utility = utility;
                this.heat = heat;
                this.heatCost = heatCost;
                this.specialUtility = specialUtility;
            }
            public override string ToString() => FormattableString.Invariant(
                $"score {Utility:F2}, hit {Hit:P1}, expected {Expected:F2}, useful {Useful:F2}, excess {Expected - Useful:F2}, destruction +{Kill:P1}, critical potential {Critical:F2}, threat {Threat:F2}, role {Role:F2}, self {Self:F2}, assigned {Reserved:F2}") +
                (heat.HasValue ? FormattableString.Invariant($", {heat.Value}, extra risk vs cooling {heatCost:F2}") : "") +
                (specialUtility != 0 ? FormattableString.Invariant($", special effects and collateral {specialUtility:+0.00;-0.00}") : "");
        }

        public static UnitState NextAttacker(BattleTurn turn, Team team)
        {
            foreach (var unit in turn.Roster.AllUnits)
                if (unit.Team == team && turn.IsCombatAttacker(unit)) return unit;
            return null;
        }

        public Order Choose(BattleTurn turn, UnitState attacker, MovementPersonality personality, bool log,
            out string decision, Func<UnitState, bool> visible = null, Func<UnitState, double> objectivePriority = null)
        {
            decision = null;
            if (!turn.IsCombatAttacker(attacker) || attacker.Definition.Profile == null) return default;
            using var profile = AiProfile.Measure(AiOperation.Combat);
            using var sightCache = CombatGeometry.CacheSight(turn.Roster.Map);
            var timer = log ? Stopwatch.StartNew() : null;
            var role = MovementUtilityAi.InferRole(attacker.Definition);
            HeatRiskAi.PositionRisk? heat = attacker.TracksHeat
                ? new HeatRiskAi.PositionRisk(attacker, heatWeights, personality, role,
                    HeatRiskAi.CombatThreats(turn, attacker, depth.Count(heatWeights.threats, 1, 6), visible),
                    HeatRiskAi.NearbyExits(turn.Roster, attacker))
                : null;
            var cooling = heat?.Evaluate(turn, false);
            var heatForecasts = heat.HasValue ? new Dictionary<int, HeatRiskAi.Forecast>() : null;
            var (pressure, caution) = personality switch
            {
                MovementPersonality.Aggressive => (1.25, 0.70),
                MovementPersonality.Defensive => (0.85, 1.30),
                _ => (1.0, 1.0)
            };
            caution *= depth.Risk;
            Span<WeaponMode> modes = stackalloc WeaponMode[(int)WeaponMode.SwarmILrm + 1];
            int modeCount = ReadModes(turn, attacker, modes);
            Span<double> damage = stackalloc double[DamageBinLimit + 1];
            Span<double> assigned = stackalloc double[DamageBinLimit + 1];
            Span<double> combined = stackalloc double[DamageBinLimit + 1];
            Span<double> externalHeat = stackalloc double[3];
            var alternatives = log ? new List<(Order Order, Value Value)>(7) : null;
            Order best = default;
            Value highest = default;
            double bestScore = weights.passThreshold;
            int legal = 0;
            foreach (var target in turn.Roster.AllUnits)
            {
                if (target.Team == attacker.Team || target.Carrier != null || target.IsDestroyed || target.Withdrawn ||
                    target.Definition.Profile == null || !turn.Roster.Owns(target) || visible != null && !visible(target)) continue;
                int armor = target.Readout.Armor;
                int health = (int)Math.Min(int.MaxValue, (long)armor + target.Readout.Structure);
                if (health == 0) continue;
                int bins = Math.Min(health, DamageBinLimit) + 1;
                var prior = assigned[..bins];
                var shot = damage[..bins];
                var scratch = combined[..bins];
                ForecastAssigned(turn, attacker.Team, target, prior, shot, scratch);
                double reserved = Mean(prior);
                double threat = Threat(target);
                int examinedModes = 0;
                for (int i = 0; i < modeCount && examinedModes < depth.AlternateShots; i++)
                {
                    var mode = modes[i];
                    var baseWeapon = turn.PreviewAttack(attacker, target, 0, mode: mode);
                    if (!baseWeapon.Legal) continue;
                    examinedModes++;
                    int maxOverheat = Math.Min(depth.MaximumOverheat, turn.MaxOverheat(attacker, baseWeapon));
                    for (int ov = 0; ov <= maxOverheat; ov++)
                    {
                        var ordinary = ov == 0 ? baseWeapon : turn.PreviewAttack(attacker, target, ov, mode: mode);
                        int choices = ordinary.HasCompetingDesignation && turn.Method != AttackMethod.Standard ? 3 :
                            ordinary.InfernoConversionLimit > 1 ? 2 : 1;
                        for (int choice = 0; choice < choices; choice++)
                        {
                            int? flakRolls = choices == 3 && choice == 2 ? Math.Min(ordinary.FlakRating.Points, ordinary.DesignationRolls) : null;
                            int? heatRolls = choice != 1 ? null : choices == 3
                                ? Math.Min(ordinary.heatRollLimit, ordinary.DesignationRolls) : ordinary.InfernoConversionLimit / 2;
                            var weapon = choice == 0 ? ordinary :
                                turn.PreviewAttack(attacker, target, ov, flakRolls, mode, heatRolls);
                            if (!weapon.Legal) continue;
                            legal++;
                            shot.Clear();
                            externalHeat.Clear();
                            var odds = WeaponOdds.Calculate(weapon, turn.Method, shot,
                                weapon.MaximumHeat > 0 ? externalHeat : default);
                            double hit = weapon.HitChance(turn.Method);
                            double natural = NaturalTwelve(turn.Method, weapon.RollCount(turn.Method), weapon.Number);
                            double intrinsic = weapon.AmmunitionCritical ? 1.0 / 6 : 0;
                            double effect = target.TracksHeat && target.Readout.Heat != HeatStage.Shutdown
                                ? special.externalHeat * Mean(externalHeat) : 0;
                            if (weapon.MagneticPulse && target.CanAttack) effect += special.disruption * hit;
                            int redirectPayload = !weapon.UsesSwarm ? 0 : turn.Method == AttackMethod.Standard
                                ? Math.Max(1, weapon.AmmunitionRating) : weapon.Allocation.SpecialAmmunition;
                            double friendlyRisk = redirectPayload * special.friendlyFire * weapon.SwarmFriendlyHitPerPoint;
                            effect += redirectPayload * weights.damage * weapon.SwarmEnemyHitPerPoint;
                            var value = Score(shot, prior, health, armor, odds.ExpectedDamage, hit, natural, intrinsic, 0,
                                threat, reserved, RoleAffinity(role, weapon.Range, mode, false), target, HeatOnFire(ov),
                                effect - friendlyRisk * caution);
                            Consider(new Order(target, mode, default, ov, value, flakRolls, heatRolls), value);
                        }
                    }
                }
                if (turn.PreviewMelee(attacker, target, out var physical))
                {
                    legal++;
                    double hit = physical.Hits / 36.0;
                    double expected = FillPhysical(physical, shot);
                    double self = physical.SelfOnHit * hit + physical.SelfOnMiss * (1 - hit);
                    var value = Score(shot, prior, health, armor, expected, hit, NaturalTwelve(AttackMethod.Standard, 1, physical.Number),
                        physical.Kind == PhysicalAttackIntent.AntiMech ? 1 : 0, self, threat, reserved,
                        RoleAffinity(role, WeaponRange.Short, WeaponMode.Direct, true), target, cooling);
                    Consider(new Order(target, WeaponMode.Direct, physical.Kind, 0, value), value);
                }
            }

            if (log)
            {
                string chosen = best.Target != null
                    ? $"{Label(best)} → {Name(best.Target)} · {highest}"
                    : FormattableString.Invariant($"Pass · minimum score {weights.passThreshold:F2}");
                var others = alternatives.FindAll(entry => entry.Order.Target != best.Target || entry.Order.Mode != best.Mode ||
                    entry.Order.Physical != best.Physical || entry.Order.Overheat != best.Overheat ||
                    entry.Order.FlakRolls != best.FlakRolls || entry.Order.HeatRolls != best.HeatRolls);
                string detail = string.Join("; ", others.ConvertAll(entry =>
                    $"{Label(entry.Order)} → {Name(entry.Order.Target)} · {entry.Value}"));
                string forecast = heat.HasValue
                    ? $" Start heat {(int)attacker.Readout.Heat}. Pass/melee cooling: {cooling.Value}. {heat.Value.Context}." : "";
                string ovOptions = heatForecasts == null ? "" : string.Join("; ", System.Linq.Enumerable.Select(heatForecasts,
                    option => $"OV {option.Key}: {option.Value}"));
                decision = FormattableString.Invariant(
                    $"AI {Name(attacker)} [{role}, {personality}]: {chosen}. {legal} legal attacks in {timer.Elapsed.TotalMilliseconds:F2} ms.") +
                    forecast + (ovOptions.Length > 0 ? $" OV forecasts: {ovOptions}." : "") +
                    (detail.Length > 0 ? $" Alternatives: {detail}." : "");
            }
            return best;

            HeatRiskAi.Forecast? HeatOnFire(int overheat)
            {
                if (!heat.HasValue) return null;
                if (!heatForecasts.TryGetValue(overheat, out var forecast))
                    heatForecasts.Add(overheat, forecast = heat.Value.Evaluate(turn, true, overheat));
                return forecast;
            }

            void Consider(Order order, Value value)
            {
                if (alternatives != null)
                {
                    int index = alternatives.FindIndex(entry => value.Utility > entry.Value.Utility);
                    if (index < 0) index = alternatives.Count;
                    alternatives.Insert(index, (order, value));
                    if (alternatives.Count > 6) alternatives.RemoveAt(6);
                }
                if (value.Utility <= bestScore) return;
                bestScore = value.Utility;
                best = order;
                highest = value;
            }

            Value Score(ReadOnlySpan<double> current, ReadOnlySpan<double> pending, int health, int armor,
                double expected, double hit, double natural, double intrinsic, double self, double threat,
                double reserved, double affinity, UnitState target, HeatRiskAi.Forecast? forecast, double specialUtility = 0)
            {
                double useful = 0, kill = 0, critical = 0;
                bool receivesCriticals = target.Definition.Profile?.IsInfantry == false;
                if (target.Definition.Profile?.HasAbility("BAR") == true) intrinsic = 1;
                for (int previous = 0; previous < pending.Length && previous < health; previous++)
                {
                    if (pending[previous] == 0) continue;
                    int remaining = health - previous;
                    for (int points = 1; points < current.Length; points++)
                    {
                        if (current[points] == 0) continue;
                        double chance = current[points] * pending[previous];
                        useful += chance * Math.Min(remaining, points);
                        if (points >= remaining) kill += chance;
                        else if (receivesCriticals)
                            critical += chance * ((previous + points > armor ? 1 : 0) + intrinsic);
                    }
                    if (receivesCriticals) critical += pending[previous] * Math.Min(natural, 1 - current[0]);
                }
                double progress = useful / health + kill;
                double heatCost = Math.Max(0, (forecast?.Cost ?? 0) - (cooling?.Cost ?? 0)) * depth.Risk;
                double objective = Math.Clamp(objectivePriority?.Invoke(target) ?? 1, 0.25, 3);
                double score = objective * (useful * weights.damage + hit * Math.Min(1, useful) * weights.hit * caution +
                    kill * weights.destruction * pressure + critical * weights.critical +
                    progress * threat * weights.threat * pressure + Math.Min(1, useful) * affinity * weights.role) -
                    Math.Max(0, expected - useful) * weights.excess * caution - self * weights.selfDamage * caution - heatCost + specialUtility;
                return new Value(expected, useful, kill, critical, hit, threat, affinity, self, reserved, score, forecast, heatCost, specialUtility);
            }
        }

        private static int ReadModes(BattleTurn turn, UnitState attacker, Span<WeaponMode> output)
        {
            int count = 0;
            var last = turn.AlternateAmmunitionEnabled ? WeaponMode.SwarmILrm : WeaponMode.Torpedo;
            for (var mode = WeaponMode.Direct; mode <= last; mode++)
            {
                var ammunition = AlternateAmmunition.Type(mode);
                if (ammunition != SpecialMunitions.None && !AlternateAmmunition.Fitted(attacker, mode)) continue;
                var code = CombatGeometry.WeaponCode(mode);
                if (code == null || attacker.Definition.Profile.HasRatedAbility(code)) output[count++] = mode;
            }
            return count;
        }

        private static void ForecastAssigned(BattleTurn turn, Team side, UnitState target,
            Span<double> prior, Span<double> shot, Span<double> scratch)
        {
            prior.Clear();
            prior[0] = 1;
            foreach (var order in turn.PendingAttacks)
            {
                if (order.Target != target || order.Attacker.Team != side) continue;
                if (order.Physical is { } physical) FillPhysical(physical, shot);
                else if (order.Weapon.Legal) FillWeapon(order.Weapon, turn.Method, shot);
                else continue;
                scratch.Clear();
                for (int previous = 0; previous < prior.Length; previous++)
                    if (prior[previous] != 0)
                        for (int next = 0; next < shot.Length; next++)
                            if (shot[next] != 0)
                                scratch[Math.Min(scratch.Length - 1, previous + next)] += prior[previous] * shot[next];
                scratch.CopyTo(prior);
            }
        }

        private static AttackOdds FillWeapon(AttackPreview weapon, AttackMethod method, Span<double> shot)
        {
            shot.Clear();
            return WeaponOdds.Calculate(weapon, method, shot);
        }

        private static double FillPhysical(PhysicalAttackPreview physical, Span<double> shot)
        {
            shot.Clear();
            double chance = physical.Hits / 36.0;
            shot[0] = 1 - chance;
            int min = physical.MinimumDamageOnHit, max = physical.TargetDamage;
            shot[Math.Min(shot.Length - 1, min)] += chance / 2;
            shot[Math.Min(shot.Length - 1, max)] += chance / 2;
            return chance * (min + max) / 2;
        }

        private static double Mean(ReadOnlySpan<double> bins)
        {
            double value = 0;
            for (int i = 1; i < bins.Length; i++) value += bins[i] * i;
            return value;
        }

        private static double NaturalTwelve(AttackMethod method, int count, int number) => number > 12 || count == 0 ? 0 :
            method == AttackMethod.DualFactor ? (1 - Math.Pow(5.0 / 6, count)) / 6 : 1 - Math.Pow(35.0 / 36, count);

        private static double Threat(UnitState target)
        {
            var profile = target.Definition.Profile;
            int power = Math.Max(target.WeaponDamage(WeaponRange.Short).Points,
                Math.Max(target.WeaponDamage(WeaponRange.Medium).Points, target.WeaponDamage(WeaponRange.Long).Points));
            return Math.Clamp((power + (target.Definition.Artillery.Count > 0 ? 2 : 0) + profile.Size * 0.4) / 6, 0, 2)
                * (target.CanAttack ? 1 : 0.4);
        }

        private static double RoleAffinity(TacticalRole role, WeaponRange range, WeaponMode mode, bool contact) => role switch
        {
            TacticalRole.Brawler => contact ? 1 : range == WeaponRange.Short ? 0.65 : 0,
            TacticalRole.Sniper => !contact && range >= WeaponRange.Long ? 1 : 0,
            TacticalRole.Scout => !contact && range <= WeaponRange.Medium ? 0.5 : 0,
            TacticalRole.Support => mode is WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect ? 0.8 : 0,
            TacticalRole.Transport => !contact && range >= WeaponRange.Medium ? 0.6 : 0,
            _ => 0
        };

        private static string Name(UnitState unit) => $"{unit.Definition.DisplayName} {unit.Position.ToOffset()}";
        private static string Label(Order order) => order.Physical == PhysicalAttackIntent.None
            ? $"{order.Mode} OV {order.Overheat}" + (order.FlakRolls.HasValue ? $", FLK {order.FlakRolls}" : "") +
                (order.HeatRolls.HasValue ? $", HT {order.HeatRolls}" : "") : order.Physical.ToString();
    }
}
