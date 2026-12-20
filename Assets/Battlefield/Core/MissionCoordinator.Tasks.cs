using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class MissionCoordinator
    {
        private void AddWork()
        {
            int limit = depth.Count(weights.candidatesPerGoal, 1, 12);
            double averagePv = Math.Max(1, friends.Average(unit => (double)unit.Definition.Profile.Pv));
            bool ahead = mission.Score(side) > mission.Score(BattleTurn.Other(side));
            foreach (var (rule, remaining) in mission.KnownGoals(side))
            {
                int until = (rule.Deadline == 0 ? mission.Definition.TurnLimit : rule.Deadline) - round;
                if (until < 0) continue;
                double urgency = 1 + weights.urgency / (1 + until);
                double priority = (1.2 + Math.Min(5.5, Math.Sqrt(rule.Vp) / 3.5)) * urgency;
                priority *= rule.Kind switch
                {
                    ObjectiveKind.Scan => 1.65,
                    ObjectiveKind.DeliverCargo or ObjectiveKind.RecoverCargo => 1.5,
                    ObjectiveKind.Extract or ObjectiveKind.ProtectAsset => 1.25,
                    _ => 1
                };
                if (round < rule.FirstTurn) priority /= 1 + (rule.FirstTurn - round) * 0.22;
                if (ahead && until < 2 && rule.Kind is (ObjectiveKind.Eliminate or ObjectiveKind.Damage or ObjectiveKind.Engage))
                    priority *= 0.43;
                else if (!ahead) priority *= 1.12;
                int need = rule.Measure is ObjectiveMeasure.StartingPvPercent or ObjectiveMeasure.SurvivingPvPercent
                    ? (int)Math.Ceiling(remaining / averagePv) : remaining;
                int slots = Math.Clamp(need, 1, Math.Max(1, (friends.Count + 1) / 2));
                string id = rule.Id;
                switch (rule.Kind)
                {
                    case ObjectiveKind.Scan when until > 0:
                        if (rule.Site == "sites")
                        {
                            foreach (var hex in mission.KnownScanBuildings(side).OrderBy(DistanceToForce).Take(limit))
                                if (!mission.ScanReserved(side, null, hex)) Add(MissionDuty.Scan, hex, 2, 1, siteScan: true);
                        }
                        else
                        {
                            if (rule.Site == "units-or-line" && round <= Math.Min(4, mission.Definition.TurnLimit))
                            {
                                var crossing = Toward(Center, HomePoint(BattleTurn.Other(side), Center), 3);
                                work.Add(new Task(id, MissionDuty.Advance, crossing, 1, (friends.Count + 1) / 2,
                                    priority * .77, latestTurn: Math.Min(4, mission.Definition.TurnLimit)));
                            }
                            foreach (var target in foes.Where(unit => !mission.AlreadyScanned(side, unit) &&
                                !mission.ScanReserved(side, unit) && Qualifies(unit)).OrderBy(unit => DistanceToForce(unit.Position)).Take(limit))
                                Add(MissionDuty.Scan, target.Position, 2, 1, target);
                        }
                        break;
                    case ObjectiveKind.Scan:
                        break;
                    case ObjectiveKind.Extract:
                        if (ExitGoal(Center, out var exit)) Add(MissionDuty.Extract, exit, 0, slots);
                        break;
                    case ObjectiveKind.DeliverCargo:
                    case ObjectiveKind.RecoverCargo:
                        foreach (var cargo in mission.GroundCargo().OrderBy(item => DistanceToForce(item.Hex)).Take(limit))
                            Add(MissionDuty.Recover, cargo.Hex, 1, 1);
                        break;
                    case ObjectiveKind.CaptureUnit:
                        var captive = Nearest(foes, Center, unit => BattleTurn.Crippled(unit) && Qualifies(unit));
                        if (captive != null) Add(MissionDuty.Capture, captive.Position, 1, 1, captive);
                        break;
                    case ObjectiveKind.DestroyAsset:
                        foreach (var hex in mission.KnownGoalSites(side, rule.Site).Take(limit))
                            Add(MissionDuty.DestroyAsset, hex, 3, slots);
                        break;
                    case ObjectiveKind.Hold:
                    case ObjectiveKind.Reach:
                    case ObjectiveKind.ProtectAsset:
                        var sites = mission.KnownGoalSites(side, rule.Site).Take(limit).ToArray();
                        bool defend = rule.Kind != ObjectiveKind.Reach || side == mission.Definition.Defender;
                        if (sites.Length > 0)
                            foreach (var hex in sites) Add(defend ? MissionDuty.Defend : MissionDuty.Advance, hex,
                                rule.Kind == ObjectiveKind.ProtectAsset ? 2 : Math.Min(3, rule.Radius), slots);
                        else if (rule.Site is "enemyHalf" or "ownHalf" or "centerLine" or "farEdge")
                        {
                            var destination = rule.Site == "farEdge" ? HomePoint(BattleTurn.Other(side), Center) :
                                rule.Site == "centerLine" ? Center : Toward(Center,
                                HomePoint(rule.Site == "ownHalf" ? side : BattleTurn.Other(side), Center), 4);
                            var duty = defend ? MissionDuty.Defend : mission.Definition.Kind == MissionKind.Flank ? MissionDuty.Flank : MissionDuty.Advance;
                            Add(duty, destination, rule.Site == "farEdge" ? Math.Min(3, rule.Radius) : 2, slots);
                        }
                        break;
                    case ObjectiveKind.Deny:
                        var rival = Nearest(foes, Center, unit => mission.CargoOn(unit) > 0);
                        if (rival != null) Add(MissionDuty.Intercept, rival.Position, 3, slots, rival);
                        else if (mission.Definition.Kind == MissionKind.Pursuit &&
                            Nearest(foes, HomePoint(mission.Definition.Defender, Center)) is { } runner)
                        {
                            var exitEdge = HomePoint(runner.Team, runner.Position);
                            var interception = Toward(runner.Position, exitEdge, Math.Clamp(
                                Math.Max(runner.GroundMove, runner.JumpMove) / 2, 2, 6));
                            Add(MissionDuty.Intercept, interception, 1, Math.Min(3, friends.Count), runner);
                        }
                        else if (mission.Definition.Kind == MissionKind.Recon)
                            Add(MissionDuty.Screen, Toward(Center, HomePoint(side, Center), 3), 3, slots);
                        else Add(MissionDuty.Defend, Toward(HomePoint(BattleTurn.Other(side), Center), Center, 2), 3, slots);
                        break;
                    case ObjectiveKind.Survive:
                        var commander = rule.Site == "commander" ? mission.Commander(side) : null;
                        Add(MissionDuty.Preserve, commander == null ? Toward(Center, HomePoint(side, Center), 4) :
                            Toward(commander.Position, HomePoint(side, commander.Position), 3), 3, slots, commander);
                        break;
                    default:
                        var targetUnit = rule.Kind == ObjectiveKind.Commander ? mission.Commander(BattleTurn.Other(side)) :
                            Nearest(foes, Center, unit => mission.CargoOn(unit) > 0 && Qualifies(unit)) ?? Nearest(foes, Center, Qualifies);
                        if (targetUnit != null && foes.Contains(targetUnit))
                            Add(rule.Kind == ObjectiveKind.Engage ? MissionDuty.Advance : MissionDuty.Intercept,
                                targetUnit.Position, rule.Radius > 0 ? Math.Min(6, rule.Radius) : 3, slots, targetUnit);
                        break;
                }

                void Add(MissionDuty duty, Hex point, int radius, int quantity, UnitState partner = null, bool siteScan = false) =>
                    work.Add(new Task(id, duty, point, radius, quantity, priority, partner, siteScan,
                        mission.Definition.Layout?.CustomObjectives == true && rule.CountsOpponents ? null : rule.UnitType,
                        round + until - (duty == MissionDuty.Scan ? 1 : 0)));

                bool Qualifies(UnitState target) => mission.Definition.Layout?.CustomObjectives != true ||
                    !rule.CountsOpponents || rule.Includes(target.Definition.Profile?.Kind, target.Pilot?.Id);
            }
        }

        private double Fit(UnitState unit, Task task)
        {
            var profile = unit.Definition.Profile;
            if (task.Type.HasValue && task.Type.Value != profile.Kind) return double.NegativeInfinity;
            if (mission.Definition.Layout?.CustomObjectives == true &&
                mission.Definition.Objectives.FirstOrDefault(goal => goal.Id == task.Id) is { CountsOpponents: false } objective &&
                !objective.Includes(profile.Kind, unit.Pilot?.Id)) return double.NegativeInfinity;
            int mv = Math.Max(unit.GroundMove, unit.JumpMove);
            int acceptable = task.Duty == MissionDuty.Scan ? mission.ScanRange(unit) : task.Radius;
            int optimisticTravel = Math.Max(mv, turn.SprintingEnabled ? unit.SprintAllowance : 0) / 2 + 1;
            if (task.LatestTurn != int.MaxValue && unit.Position.Distance(task.Point) - acceptable >
                (task.LatestTurn - round + 1) * optimisticTravel) return double.NegativeInfinity;
            var group = groups?.Invoke(unit);
            var role = MovementUtilityAi.InferRole(unit.Definition);
            var disposition = personality?.Invoke(unit) ?? MovementPersonality.Balanced;
            bool careful = disposition == MovementPersonality.Defensive;
            double capability;
            switch (task.Duty)
            {
                case MissionDuty.Scan:
                    if (!unit.CanAttack || task.SiteScan && profile.IsInfantry && mv < 2) return double.NegativeInfinity;
                    capability = mission.ScanRange(unit) + (role == TacticalRole.Scout ? 1.2 : 0) +
                        (task.SiteScan && profile.IsInfantry ? -2 : 0);
                    if (mission.ContinuingScan(unit, out _, out _)) capability += 3;
                    break;
                case MissionDuty.Recover:
                    if (!profile.IsMech && !profile.IsInfantry && !mission.CanLoad(unit, task.Point)) return double.NegativeInfinity;
                    capability = profile.IsMech ? 4 + profile.Size * 0.45 : 1;
                    break;
                case MissionDuty.Capture:
                    if (!profile.IsInfantry) return double.NegativeInfinity;
                    capability = 4;
                    break;
                case MissionDuty.Extract:
                case MissionDuty.Flank:
                    if (mv < 2 || task.Duty == MissionDuty.Extract && mission.Definition.Kind is (MissionKind.Escort or MissionKind.ConvoyInterception) &&
                        mission.CargoOn(unit) == 0) return double.NegativeInfinity;
                    capability = mv * 0.25 + (unit.Airborne ? 1 : 0) - Durability(unit) * 0.45;
                    break;
                case MissionDuty.Preserve:
                    capability = (1 - Durability(unit)) * 2.5 + (careful ? 1 : 0) + (task.Partner == unit ? 5 : 0);
                    break;
                default:
                    capability = unit.WeaponDamage(WeaponRange.Medium).Points * 0.45 + Durability(unit);
                    if (task.Duty == MissionDuty.Defend && careful || task.Duty == MissionDuty.Intercept &&
                        disposition == MovementPersonality.Aggressive) capability += 0.85;
                    break;
            }
            if (group.HasValue && Matches(group.Value.Role, task.Duty)) capability += weights.groupFit;
            return capability - 1.7 * unit.Position.Distance(task.Point) / Math.Max(2.0, mv / 2.0);
        }

        private static bool Matches(TacticalRole role, MissionDuty duty) => duty switch
        {
            MissionDuty.Scan or MissionDuty.Flank => role == TacticalRole.Scout,
            MissionDuty.Recover or MissionDuty.Extract => role == TacticalRole.Transport,
            MissionDuty.Defend or MissionDuty.Screen => role is TacticalRole.Sniper or TacticalRole.Support,
            _ => role is TacticalRole.Brawler or TacticalRole.Generalist
        };

        private int DistanceToForce(Hex hex)
        {
            int best = int.MaxValue;
            foreach (var unit in friends) best = Math.Min(best, hex.Distance(unit.Position));
            return best;
        }

        private Hex ReserveAnchor(Task task, UnitState unit)
        {
            if (task.Radius == 0 || task.Duty is MissionDuty.Scan or MissionDuty.Recover or MissionDuty.Capture) return task.Point;
            var best = task.Point;
            double cost = double.PositiveInfinity;
            for (int i = -1; i < 6; i++)
            {
                var point = i < 0 ? task.Point : task.Point.Neighbor((HexDirection)i);
                if (!map.Contains(point) || reservations.ContainsKey(point) || entryLanes.Contains(point) ||
                    turn.Roster.TryGet(point, out var occupant) && occupant != unit ||
                    !GroundMovement.CanOccupy(map[point], unit.Definition.Profile)) continue;
                double value = unit.Position.Distance(point) + CombinedArmsAi.TerrainRisk(map, point) * 2;
                if (value >= cost) continue;
                cost = value; best = point;
            }
            return best;
        }

        private bool ExitGoal(Hex origin, out Hex exit)
        {
            if (mission.DeliverySiteFor(side) is { } delivery)
            {
                exit = delivery;
                return true;
            }
            int minimum = int.MaxValue;
            exit = default;
            int end = Math.Min(mission.Definition.TurnLimit, mission.Definition.Kind == MissionKind.Pushback ? 8 : mission.Definition.TurnLimit);
            if (end < round) return false;
            foreach (var point in mission.Definition.ExitCells(map, side, round, end))
            {
                if (entryLanes.Contains(point) || reservations.ContainsKey(point)) continue;
                int d = point.Distance(origin);
                if (d >= minimum) continue;
                exit = point; minimum = d;
            }
            return minimum < int.MaxValue;
        }

        private Hex Center => Hex.FromOffset(map.Width / 2, map.Height / 2);

        private Hex HomePoint(Team team, Hex at)
        {
            var (column, row) = at.ToOffset();
            return mission.Definition.Home(team) switch
            {
                HomeEdge.LowRow => Hex.FromOffset(column, 0),
                HomeEdge.HighRow => Hex.FromOffset(column, map.Height - 1),
                HomeEdge.LowColumn => Hex.FromOffset(0, row),
                _ => Hex.FromOffset(map.Width - 1, row)
            };
        }

        private Hex Toward(Hex source, Hex target, int steps)
        {
            while (steps-- > 0 && !source.Equals(target))
                for (int d = 0; d < 6; d++)
                {
                    var hex = source.Neighbor((HexDirection)d);
                    if (!map.Contains(hex) || hex.Distance(target) >= source.Distance(target)) continue;
                    source = hex; break;
                }
            return source;
        }

        private static UnitState Nearest(List<UnitState> units, Hex point, Func<UnitState, bool> accepts = null)
        {
            UnitState best = null;
            int distance = int.MaxValue;
            foreach (var unit in units)
            {
                int candidate = unit.Position.Distance(point);
                if (candidate >= distance || accepts != null && !accepts(unit)) continue;
                best = unit; distance = candidate;
            }
            return best;
        }

        private static double Durability(UnitState unit) => Math.Clamp(((long)unit.Readout.Armor + unit.Readout.Structure) /
            (double)Math.Max(1, (long)unit.MaxArmor + unit.MaxStructure), 0, 1);
    }
}
