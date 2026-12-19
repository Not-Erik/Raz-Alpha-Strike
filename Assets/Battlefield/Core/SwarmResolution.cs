using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        private readonly struct SwarmTarget
        {
            internal readonly UnitState Unit;
            internal readonly AttackPreview Weapon;

            internal SwarmTarget(UnitState unit, AttackPreview weapon)
            {
                Unit = unit;
                Weapon = weapon;
            }
        }

        private sealed class SwarmWork
        {
            internal readonly AttackDeclaration Source;
            internal readonly AttackDice[] Dice;
            internal readonly List<SwarmTarget> Targets;
            internal readonly List<SwarmTarget> Remaining = new();
            internal readonly Dictionary<UnitState, int> Defense = new();
            internal readonly Dictionary<UnitState, (AttackDeclaration Shot, List<AttackDice> Rolls)> Groups = new();
            internal SwarmTarget? Current;
            internal int Point = -1, GroupIndex;
            internal bool Collecting = true, RamsApplied, PointSpent;
            internal UnitState[] GroupTargets;

            internal SwarmWork(AttackDeclaration source, AttackDice[] dice, List<SwarmTarget> targets)
            {
                Source = source;
                Dice = dice;
                Targets = targets;
            }
        }

        private List<SwarmTarget> SwarmAlternates(UnitState attacker, UnitState primary, WeaponMode mode)
        {
            var targets = new List<SwarmTarget>();
            bool improved = AlternateAmmunition.Type(mode) == SpecialMunitions.SwarmI;
            foreach (var unit in roster.Units)
            {
                if (unit == attacker || unit == primary || unit.IsDestroyed || unit.Carrier != null ||
                    unit.Definition.Profile == null || improved && unit.Team == attacker.Team ||
                    unit.Position.Distance(primary.Position) > 1) continue;

                var preview = CombatGeometry.PreviewSwarmRetarget(roster.Map, attacker, unit);
                if (preview.Range == WeaponRange.Outside) continue;
                if (preview.Water == 0)
                    preview = preview.WithNetworkRange(attacker, ElectronicRules.TargetingRange(roster, attacker, unit, preview.Range));
                preview = preview.WithSpottingPenalty(SpottingPenalty(attacker));
                if (preview.Legal) targets.Add(new SwarmTarget(unit, preview));
            }
            return targets;
        }

        private static bool HitsCover(AttackPreview weapon, AttackDice roll) =>
            weapon.CoverBuilding.HasValue && roll.TargetNumber - roll.First - roll.Second is 1 or 2;

        private static bool CanRedirect(AttackPreview weapon, AttackDice roll, AttackMethod method) =>
            !roll.Hit && !roll.FlakNearMiss && !HitsCover(weapon, roll) &&
            (method == AttackMethod.Standard || roll.Designation == WeaponRollKind.SpecialAmmunition);

        private AttackPreview ReadSwarm(UnitState attacker, UnitState target, AttackPreview preview)
        {
            if (!preview.UsesSwarm || !preview.Legal || target == null) return preview;
            var candidates = SwarmAlternates(attacker, target, preview.Mode);
            int friendly = candidates.Count(candidate => candidate.Unit.Team == attacker.Team);
            double successes = 0, friendlySuccesses = 0, eligibleMisses = 0;
            int retryMargin = preview.CoverBuilding.HasValue || Method == AttackMethod.Standard && preview.FlakAvailable ? 3 : 1;
            if (Method == AttackMethod.DualFactor)
            {
                // Condition on an eligible initial miss, which makes low shared dice more likely.
                for (int pilot = 1; pilot <= 6; pilot++)
                {
                    int eligible = Math.Clamp(preview.Number - retryMargin - pilot, 0, 6);
                    eligibleMisses += eligible;
                    if (eligible <= 0) continue;
                    var chance = RedirectChance(candidates, pilot, attacker.Team);
                    successes += eligible * chance.Total;
                    friendlySuccesses += eligible * chance.Friendly;
                }
            }
            else
            {
                eligibleMisses = 36 - CombatGeometry.SuccessfulRolls(preview.Number - retryMargin + 1);
                var chance = RedirectChance(candidates, null, attacker.Team);
                successes = eligibleMisses * chance.Total;
                friendlySuccesses = eligibleMisses * chance.Friendly;
            }
            return preview.WithSwarmReadout(candidates.Count, friendly, eligibleMisses > 0 ? successes / eligibleMisses : 0,
                friendlySuccesses / 36, (successes - friendlySuccesses) / 36);
        }

        private static (double Total, double Friendly) RedirectChance(List<SwarmTarget> candidates, int? pilot, Team side)
        {
            if (candidates.Count == 0) return default;
            double Chance(int targetNumber) => pilot.HasValue
                ? Math.Clamp(7 + pilot.Value - targetNumber, 0, 6) / 6.0
                : CombatGeometry.SuccessfulRolls(targetNumber) / 36.0;

            var hit = new double[candidates.Count];
            var terminal = new double[candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                var shot = candidates[i].Weapon;
                hit[i] = Chance(shot.Number);
                terminal[i] = shot.CoverBuilding.HasValue ? Chance(shot.Number - 2) : hit[i];
            }

            // Assigning each candidate a uniform arrival time generates the same random order as the resolver.
            // Integrate the probability that candidate i hits before every other terminal attempt.
            var polynomial = new double[candidates.Count];
            double total = 0, friendly = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                Array.Clear(polynomial, 0, polynomial.Length);
                polynomial[0] = 1;
                int degree = 0;
                for (int j = 0; j < candidates.Count; j++)
                {
                    if (j == i) continue;
                    for (int k = ++degree; k > 0; k--)
                        polynomial[k] -= terminal[j] * polynomial[k - 1];
                }
                double first = 0;
                for (int k = 0; k <= degree; k++) first += polynomial[k] / (k + 1);
                total += hit[i] * first;
                if (candidates[i].Unit.Team == side) friendly += hit[i] * first;
            }
            return (Math.Clamp(total, 0, 1), Math.Clamp(friendly, 0, 1));
        }

        private SwarmWork StartSwarm(AttackDeclaration source, AttackDice[] dice)
        {
            if (source.Target == null || !source.Weapon.UsesSwarm || dice == null ||
                !dice.Any(roll => CanRedirect(source.Weapon, roll, Method))) return null;
            return new SwarmWork(source, dice, SwarmAlternates(source.Attacker, source.Target, source.Weapon.Mode));
        }

        // Returns true only when the existing combat reaction panel needs a decision.
        private bool ContinueSwarm(CombatWork work)
        {
            var swarm = work.Swarm;
            while (swarm.Collecting)
            {
                if (swarm.Current == null)
                {
                    if (swarm.Remaining.Count == 0)
                    {
                        if (swarm.Point >= 0 && !swarm.PointSpent)
                            Log(null, detail: $"Swarm point {swarm.Point + 1}: no legal alternate remains.");
                        do swarm.Point++;
                        while (swarm.Point < swarm.Dice.Length && !CanRedirect(swarm.Source.Weapon, swarm.Dice[swarm.Point], Method));

                        if (swarm.Point == swarm.Dice.Length)
                        {
                            swarm.Collecting = false;
                            swarm.GroupTargets = swarm.Groups.Keys.ToArray();
                            break;
                        }
                        swarm.PointSpent = false;
                        swarm.Remaining.AddRange(swarm.Targets);
                        if (swarm.Remaining.Count == 0) continue;
                    }
                    int index = PickSwarmTarget(swarm.Remaining.Count, out string selection);
                    var next = swarm.Remaining[index];
                    swarm.Remaining.RemoveAt(index);
                    swarm.Current = next;
                    work.Dice = null;
                    work.Intercepted = false;
                    var weapon = Method == AttackMethod.Standard ? next.Weapon : next.Weapon.Allocate(1, 0);
                    work.Attack = new AttackDeclaration(swarm.Source.Attacker, next.Unit, weapon: weapon.WithAllocation(Method));
                    Log(null, detail: $"Swarm point {swarm.Point + 1}: {selection} → {BattleDamage.Name(next.Unit)} " +
                        $"at {next.Unit.Position.ToOffset()}. {AttackAudit.TargetNumber(weapon)}");

                    if (!swarm.Defense.ContainsKey(next.Unit) && PointDefenseRemaining(next.Unit) is var points && points > 0)
                        return RequestReaction(CombatReactionKind.PointDefense, next.Unit, work, Math.Min(2, points));
                }

                var target = swarm.Current.Value.Unit;
                var attack = work.Attack;
                int defense = swarm.Defense.GetValueOrDefault(target);
                if (defense >= 2)
                {
                    Log(null, detail: $"Swarm point {swarm.Point + 1}: PNT intercepted the missile before another attack roll.");
                    swarm.Remaining.Clear();
                    swarm.Current = null;
                    swarm.PointSpent = true;
                    continue;
                }
                if (defense == 1) attack = WithWeapon(attack, attack.Weapon.WithPointDefense());

                int? pilot = Method == AttackMethod.DualFactor ? swarm.Dice[swarm.Point].First : null;
                var rolled = AttackResolution.RollPoint(attack, Method, 0, 1, CombatD6, pilot);
                bool cover = !rolled.Hit && HitsCover(attack.Weapon, rolled);
                string dice = pilot.HasValue ? $"pilot {rolled.First} + point die {rolled.Second}" : $"{rolled.First}+{rolled.Second}";
                Log(null, detail: $"Swarm point {swarm.Point + 1} against {BattleDamage.Name(target)}: " +
                    $"{dice} = {rolled.First + rolled.Second} vs TN {rolled.TargetNumber} → " +
                    $"{(rolled.Hit ? "hit" : cover ? "miss into building cover" : "miss")}.");

                swarm.Current = null;
                if (!rolled.Hit && !cover) continue;
                if (!swarm.Groups.TryGetValue(target, out var group))
                {
                    group = (attack, new List<AttackDice>());
                    swarm.Groups.Add(target, group);
                }
                group.Rolls.Add(rolled);
                swarm.Remaining.Clear();
                swarm.PointSpent = true;
            }

            while (swarm.GroupIndex < swarm.GroupTargets.Length)
            {
                var target = swarm.GroupTargets[swarm.GroupIndex];
                if (work.Dice == null)
                {
                    var group = swarm.Groups[target];
                    var shot = group.Shot;
                    if (Method != AttackMethod.Standard)
                        shot = WithWeapon(shot, shot.Weapon.Allocate(group.Rolls.Count, 0));
                    work.Attack = shot;
                    work.Dice = group.Rolls.ToArray();
                    work.RamsIndex = -1;
                    swarm.RamsApplied = false;
                }
                if (PointDefenseEnabled && !swarm.RamsApplied && work.Dice.Any(roll => roll.Hit) && RequestRams(work)) return true;
                Log($"{BattleDamage.Name(work.Attack.Attacker)} Swarm redirect → {BattleDamage.Name(target)}.",
                    detail: $"From {BattleDamage.Name(swarm.Source.Target)}: {work.Dice.Length} terminal attempt(s), " +
                        "resolved together against this target. No extra overheat or activation.");
                RecordResolvedAttack(AttackResolution.Resolve(work.Attack, Method, CombatD6, work.Dice));
                work.Dice = null;
                swarm.GroupIndex++;
                if (RequestCriticalReview()) return true;
            }
            return false;
        }

        private int PickSwarmTarget(int count, out string selection)
        {
            if (count == 1)
            {
                selection = "only remaining candidate";
                return 0;
            }
            int space = 6;
            while (space < count) space *= 6;
            int bound = space - space % count;
            var dice = new List<int>();
            int value;
            do
            {
                value = 0;
                for (int possibilities = 1; possibilities < space; possibilities *= 6)
                {
                    int die = CombatD6();
                    dice.Add(die);
                    value = value * 6 + die - 1;
                }
            } while (value >= bound);
            int result = value % count;
            selection = $"selection dice [{string.Join(", ", dice)}], candidate {result + 1}/{count}";
            return result;
        }
    }
}
