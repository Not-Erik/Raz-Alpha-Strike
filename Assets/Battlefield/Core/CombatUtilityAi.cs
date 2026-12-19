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

        public CombatUtilityAi(CombatAiWeights weights = null) => this.weights = weights ?? new CombatAiWeights();

        public readonly struct Order
        {
            public readonly UnitState Target;
            public readonly WeaponMode Mode;
            public readonly PhysicalAttackIntent Physical;
            public readonly double ExpectedDamage, UsefulDamage, DestructionGain;
            internal Order(UnitState target, WeaponMode mode, PhysicalAttackIntent physical, Value value)
            {
                Target = target;
                Mode = mode;
                Physical = physical;
                ExpectedDamage = value.Expected;
                UsefulDamage = value.Useful;
                DestructionGain = value.Kill;
            }

            public bool Commit(BattleTurn turn, UnitState attacker) => Target == null ? turn.SkipAttack(attacker) :
                Physical != PhysicalAttackIntent.None ? turn.DeclareMelee(attacker, Target) :
                turn.DeclareAttack(attacker, Target, mode: Mode);
        }

        internal readonly struct Value
        {
            internal readonly double Expected, Useful, Kill, Critical, Hit, Threat, Role, Self, Reserved, Utility;
            internal Value(double expected, double useful, double kill, double critical, double hit, double threat,
                double role, double self, double reserved, double utility)
            {
                Expected = expected; Useful = useful; Kill = kill; Critical = critical; Hit = hit;
                Threat = threat; Role = role; Self = self; Reserved = reserved; Utility = utility;
            }
            public override string ToString() => FormattableString.Invariant(
                $"score {Utility:F2}, hit {Hit:P1}, expected {Expected:F2}, useful {Useful:F2}, excess {Expected - Useful:F2}, destruction +{Kill:P1}, critical potential {Critical:F2}, threat {Threat:F2}, role {Role:F2}, self {Self:F2}, assigned {Reserved:F2}");
        }

        public static UnitState NextAttacker(BattleTurn turn, Team team)
        {
            foreach (var unit in turn.Roster.AllUnits)
                if (unit.Team == team && turn.IsCombatAttacker(unit)) return unit;
            return null;
        }

        public Order Choose(BattleTurn turn, UnitState attacker, MovementPersonality personality, bool log,
            out string decision, Func<UnitState, bool> visible = null)
        {
            decision = null;
            if (!turn.IsCombatAttacker(attacker) || attacker.Definition.Profile == null) return default;
            var timer = Stopwatch.StartNew();
            var role = MovementUtilityAi.InferRole(attacker.Definition);
            var (pressure, caution) = personality switch
            {
                MovementPersonality.Aggressive => (1.25, 0.70),
                MovementPersonality.Defensive => (0.85, 1.30),
                _ => (1.0, 1.0)
            };
            Span<WeaponMode> modes = stackalloc WeaponMode[(int)WeaponMode.SwarmILrm + 1];
            int modeCount = ReadModes(turn, attacker, modes);
            Span<double> damage = stackalloc double[DamageBinLimit + 1];
            Span<double> assigned = stackalloc double[DamageBinLimit + 1];
            Span<double> combined = stackalloc double[DamageBinLimit + 1];
            var alternatives = log ? new List<(UnitState Target, string Action, Value Value)>(4) : null;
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
                double bestTarget = double.NegativeInfinity;
                Value targetValue = default;
                WeaponMode targetMode = default;
                PhysicalAttackIntent targetPhysical = default;
                for (int i = 0; i < modeCount; i++)
                {
                    var mode = modes[i];
                    var weapon = turn.PreviewAttack(attacker, target, 0, mode: mode);
                    if (!weapon.Legal || weapon.HeatOnly) continue;
                    legal++;
                    var odds = FillWeapon(weapon, turn.Method, shot);
                    double hit = weapon.HitChance(turn.Method);
                    double natural = NaturalTwelve(turn.Method, weapon.RollCount(turn.Method), weapon.Number);
                    double intrinsic = weapon.AmmunitionCritical ? 1.0 / 6 : 0;
                    var value = Score(shot, prior, health, armor, odds.ExpectedDamage, hit, natural, intrinsic, 0,
                        threat, reserved, RoleAffinity(role, weapon.Range, mode, false), target);
                    if (value.Utility <= bestTarget) continue;
                    (bestTarget, targetValue, targetMode) = (value.Utility, value, mode);
                }
                if (turn.PreviewMelee(attacker, target, out var physical))
                {
                    legal++;
                    double hit = physical.Hits / 36.0;
                    double expected = FillPhysical(physical, shot);
                    double self = physical.SelfOnHit * hit + physical.SelfOnMiss * (1 - hit);
                    var value = Score(shot, prior, health, armor, expected, hit, NaturalTwelve(AttackMethod.Standard, 1, physical.Number),
                        physical.Kind == PhysicalAttackIntent.AntiMech ? 1 : 0, self, threat, reserved,
                        RoleAffinity(role, WeaponRange.Short, WeaponMode.Direct, true), target);
                    if (value.Utility > bestTarget)
                        (bestTarget, targetValue, targetPhysical) = (value.Utility, value, physical.Kind);
                }

                if (double.IsNegativeInfinity(bestTarget)) continue;
                if (log)
                {
                    int index = alternatives.FindIndex(entry => bestTarget > entry.Value.Utility);
                    if (index < 0) index = alternatives.Count;
                    alternatives.Insert(index, (target, Label(targetMode, targetPhysical), targetValue));
                    if (alternatives.Count > 4) alternatives.RemoveAt(4);
                }
                if (bestTarget <= bestScore) continue;
                bestScore = bestTarget;
                best = new Order(target, targetMode, targetPhysical, targetValue);
                highest = targetValue;
            }

            if (log)
            {
                string chosen = best.Target != null
                    ? $"{Label(best.Mode, best.Physical)} → {Name(best.Target)} · {highest}"
                    : FormattableString.Invariant($"Pass · minimum score {weights.passThreshold:F2}");
                var others = alternatives.FindAll(entry => entry.Target != best.Target);
                string detail = string.Join("; ", others.ConvertAll(entry =>
                    $"{entry.Action} → {Name(entry.Target)} · {entry.Value}"));
                decision = FormattableString.Invariant(
                    $"AI {Name(attacker)} [{role}, {personality}]: {chosen}. {legal} legal attacks in {timer.Elapsed.TotalMilliseconds:F2} ms.") +
                    (detail.Length > 0 ? $" Alternatives: {detail}." : "");
            }
            return best;

            Value Score(ReadOnlySpan<double> current, ReadOnlySpan<double> pending, int health, int armor,
                double expected, double hit, double natural, double intrinsic, double self, double threat,
                double reserved, double affinity, UnitState target)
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
                double score = useful * weights.damage + hit * Math.Min(1, useful) * weights.hit * caution +
                    kill * weights.destruction * pressure + critical * weights.critical +
                    progress * threat * weights.threat * pressure + Math.Min(1, useful) * affinity * weights.role -
                    Math.Max(0, expected - useful) * weights.excess * caution - self * weights.selfDamage * caution;
                return new Value(expected, useful, kill, critical, hit, threat, affinity, self, reserved, score);
            }
        }

        private static int ReadModes(BattleTurn turn, UnitState attacker, Span<WeaponMode> output)
        {
            int count = 0;
            var last = turn.AlternateAmmunitionEnabled ? WeaponMode.SwarmILrm : WeaponMode.Torpedo;
            for (var mode = WeaponMode.Direct; mode <= last; mode++)
            {
                var ammunition = AlternateAmmunition.Type(mode);
                if (ammunition is SpecialMunitions.Swarm or SpecialMunitions.SwarmI or SpecialMunitions.MagneticPulse ||
                    ammunition != SpecialMunitions.None && !AlternateAmmunition.Fitted(attacker, mode)) continue;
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
        private static string Label(WeaponMode mode, PhysicalAttackIntent physical) =>
            physical == PhysicalAttackIntent.None ? mode.ToString() : physical.ToString();
    }
}
