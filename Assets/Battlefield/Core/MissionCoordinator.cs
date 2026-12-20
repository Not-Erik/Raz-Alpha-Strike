using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum MissionDuty { Advance, Flank, Screen, Defend, Escort, Scan, Recover, Extract, Preserve, Intercept, Capture, DestroyAsset }

    [Serializable]
    public sealed class MissionAiWeights
    {
        public float progress = 1.35f, secure = 2.4f, execute = 12f, preserve = 1.4f;
        public float routineFire = 0.42f, focus = 0.65f, congestion = 0.8f, reversal = 2f;
        public float urgency = 1.4f, groupFit = 0.35f, continuity = 0.3f;
        public int candidatesPerGoal = 6, detours = 3;
    }

    public readonly struct MissionGroup
    {
        public readonly Guid Id;
        public readonly TacticalRole Role;
        public MissionGroup(Guid id, TacticalRole role) { Id = id; Role = role; }
    }

    public sealed partial class MissionCoordinator
    {
        private readonly struct Task
        {
            internal readonly MissionDuty Duty;
            internal readonly Hex Point;
            internal readonly int Radius, Slots, LatestTurn;
            internal readonly double Priority;
            internal readonly string Id;
            internal readonly UnitState Partner;
            internal readonly bool SiteScan;
            internal readonly UnitKind? Type;

            internal Task(string id, MissionDuty duty, Hex point, int radius, int slots, double priority,
                UnitState partner = null, bool siteScan = false, UnitKind? type = null, int latestTurn = int.MaxValue)
            {
                Id = id; Duty = duty; Point = point; Radius = radius; Slots = slots; Priority = priority;
                Partner = partner; SiteScan = siteScan; Type = type;
                LatestTurn = latestTurn;
            }
        }

        private readonly struct Assignment
        {
            internal readonly Task Task;
            internal readonly Hex Anchor;
            internal readonly double Fit;
            internal Assignment(Task task, Hex anchor, double fit) { Task = task; Anchor = anchor; Fit = fit; }
        }

        private readonly BattleTurn turn;
        private readonly MissionBattle mission;
        private readonly BattlefieldMap map;
        private readonly Team side;
        private readonly MissionAiWeights weights;
        private Func<UnitState, MovementPersonality> personality;
        private Func<UnitState, MissionGroup?> groups;
        private readonly Func<UnitState, bool> visible;
        private readonly AiDepth depth;
        private readonly List<UnitState> friends = new(), foes = new();
        private Dictionary<UnitState, Assignment> assignments = new(), previousAssignments = new();
        private readonly Dictionary<Guid, string> groupOrders = new();
        private readonly Dictionary<UnitState, (Hex From, int Stall, int Round)> movements = new();
        private readonly Dictionary<Hex, UnitState> reservations = new();
        private readonly HashSet<Hex> entryLanes = new();
        private readonly List<Task> work = new();
        private int revision = -1, missionRevision = -1, round;
        private TurnPhase phase;
        private double allocationMilliseconds;

        public MissionCoordinator(BattleTurn turn, Team side, MissionAiWeights weights = null,
            Func<UnitState, MovementPersonality> personality = null, Func<UnitState, MissionGroup?> groups = null,
            Func<UnitState, bool> visible = null, AiDifficulty difficulty = AiDifficulty.Normal)
        {
            this.turn = turn ?? throw new ArgumentNullException(nameof(turn));
            mission = turn.Mission ?? throw new ArgumentException("Objective coordination requires a mission.", nameof(turn));
            map = turn.Roster.Map;
            this.side = side;
            this.weights = weights ?? new MissionAiWeights();
            this.personality = personality;
            this.groups = groups;
            this.visible = visible;
            depth = AiDepth.For(difficulty);
        }

        public void ReconnectCheckpoint(Func<UnitState, MovementPersonality> pilotPersonality, Func<UnitState, MissionGroup?> groupFor) =>
            (personality, groups) = (pilotPersonality, groupFor);

        public UnitState NextMover()
        {
            Refresh();
            UnitState best = null;
            double bestRank = double.NegativeInfinity;
            var normalPriority = MovementUtilityAi.NextMover(turn.Roster, side);
            foreach (var unit in friends)
            {
                if (!turn.CanMove(unit)) continue;
                var guidance = assignments[unit];
                double value = guidance.Task.Priority + guidance.Fit * 0.3;
                if (unit.Withdrawing) value += 18;
                if (entryLanes.Contains(unit.Position)) value += 7;
                if (guidance.Task.Duty is MissionDuty.Extract or MissionDuty.Recover) value += 2;
                if (guidance.Task.Duty == MissionDuty.Escort && turn.CanMove(guidance.Task.Partner)) value -= 3;
                if (unit == normalPriority && guidance.Task.Duty is (MissionDuty.Advance or MissionDuty.Flank or MissionDuty.Screen or MissionDuty.Escort))
                    value += 0.65;
                if (value <= bestRank) continue;
                best = unit; bestRank = value;
            }
            return best;
        }

        public UnitState NextAttacker()
        {
            Refresh();
            UnitState best = null;
            double bestRank = double.NegativeInfinity;
            foreach (var unit in friends)
            {
                if (!turn.IsCombatAttacker(unit)) continue;
                var task = assignments[unit].Task;
                double armament = unit.WeaponDamage(WeaponRange.Short).Points + unit.WeaponDamage(WeaponRange.Medium).Points +
                    unit.WeaponDamage(WeaponRange.Long).Points;
                double value = task.Priority + armament * 0.12;
                if (task.Duty is MissionDuty.Intercept or MissionDuty.Defend or MissionDuty.DestroyAsset) value += 2;
                if (task.Duty is MissionDuty.Preserve or MissionDuty.Extract) value -= 2;
                if (value <= bestRank) continue;
                best = unit; bestRank = value;
            }
            return best;
        }

        public MovementGuide Guidance(UnitState unit)
        {
            Refresh();
            if (!assignments.TryGetValue(unit, out var order)) return null;
            var history = movements.GetValueOrDefault(unit);
            List<Hex> detour = null;
            if (order.Task.Duty != MissionDuty.Preserve && history.Stall > 0 &&
                unit.GroundMove >= 2 && !unit.Definition.Profile.IsVtol &&
                unit.Position.Distance(order.Anchor) > order.Task.Radius && !unit.Withdrawing && !unit.IsInteriorInfantry)
            {
                var search = new MovementPlan(turn.Roster, map, unit, map.Count * 12, MovementMode.Ground);
                var route = new List<Hex>();
                int best = int.MaxValue;
                for (int i = -1; i < depth.Count(weights.detours, 0, 6); i++)
                {
                    var goal = i < 0 ? order.Anchor : order.Anchor.Neighbor((HexDirection)i);
                    if (!map.Contains(goal) || !search.TryRetreatPath(goal, route, out int cost) || cost >= best) continue;
                    best = cost; detour = new List<Hex>(route);
                }
            }
            return new MovementGuide(this, unit, order.Task.Duty, order.Anchor, order.Task.Radius, order.Task.Priority,
                order.Task.SiteScan, order.Task.Partner, order.Task.Id, history.Round > 0 ? history.From : (Hex?)null, detour);
        }

        public void RecordMovement(UnitState unit, Hex origin, MovementGuide guidance)
        {
            if (guidance == null) return;
            var previous = movements.GetValueOrDefault(unit);
            int stalled = guidance.Distance(unit.Position) >= guidance.Distance(origin) && !guidance.Secured(unit.Position)
                ? previous.Stall + 1 : 0;
            movements[unit] = (unit.Position.Equals(origin) && previous.Round != 0 ? previous.From : origin,
                Math.Min(3, stalled), turn.Number);
        }

        public bool TryScan(out UnitState scanner, out string decision)
        {
            Refresh();
            scanner = null;
            decision = null;
            double best = double.NegativeInfinity;
            UnitState target = null;
            Hex? point = null;
            var buildings = mission.KnownScanBuildings(side).ToArray();
            foreach (var unit in friends)
            {
                var assignment = assignments[unit];
                if (assignment.Task.Duty != MissionDuty.Scan || !unit.CanAttack) continue;
                if (assignment.Task.SiteScan)
                {
                    foreach (var hex in buildings)
                    {
                        if (mission.ScanReserved(side, null, hex) || !mission.CanScan(unit, hex)) continue;
                        double rank = assignment.Task.Priority - unit.Position.Distance(hex) * 0.18 +
                            (hex.Equals(assignment.Task.Point) ? 0.4 : 0);
                        if (rank <= best) continue;
                        best = rank; scanner = unit; target = null; point = hex;
                    }
                }
                else foreach (var other in foes)
                {
                    if (mission.ScanReserved(side, other) || !mission.CanScan(unit, other)) continue;
                    if (mission.Definition.Layout?.CustomObjectives == true &&
                        mission.Definition.Objectives.FirstOrDefault(goal => goal.Id == assignment.Task.Id) is { } objective &&
                        !objective.Includes(other.Definition.Profile?.Kind, other.Pilot?.Id)) continue;
                    double rank = assignment.Task.Priority - unit.Position.Distance(other.Position) * 0.18 +
                        (other == assignment.Task.Partner ? 0.4 : 0);
                    if (rank <= best) continue;
                    best = rank; scanner = unit; target = other; point = null;
                }
            }
            if (scanner == null)
            {
                // The planned scout may have lost contact during Movement. A nearby unassigned unit can still
                // take the legal scan now. The work list contains only this side’s known, pending objectives.
                foreach (var task in work.Where(candidate => candidate.Duty == MissionDuty.Scan))
                foreach (var unit in friends)
                {
                    if (!unit.CanAttack || task.Type.HasValue && unit.Definition.Profile.Kind != task.Type.Value) continue;
                    var objective = mission.Definition.Layout?.CustomObjectives == true
                        ? mission.Definition.Objectives.FirstOrDefault(rule => rule.Id == task.Id) : null;
                    if (objective is { CountsOpponents: false } && !objective.Includes(unit.Definition.Profile.Kind, unit.Pilot?.Id)) continue;
                    var other = task.Partner;
                    if (task.SiteScan ? mission.ScanReserved(side, null, task.Point) || !mission.CanScan(unit, task.Point) :
                        other == null || !foes.Contains(other) || mission.ScanReserved(side, other) || !mission.CanScan(unit, other)) continue;
                    double rank = task.Priority - unit.Position.Distance(other?.Position ?? task.Point) * .18;
                    if (rank <= best) continue;
                    best = rank;
                    scanner = unit;
                    target = other;
                    point = task.SiteScan ? task.Point : null;
                }
            }
            if (scanner == null || !(target != null ? mission.StartScan(scanner, target) : mission.StartScan(scanner, point.Value))) return false;
            decision = $"Scan {target?.Definition.DisplayName ?? point.Value.ToOffset().ToString()} · {Reason(scanner)}";
            return true;
        }

        public Hex? StructureTarget(UnitState unit)
        {
            Refresh();
            if (!assignments.TryGetValue(unit, out var order) || order.Task.Duty != MissionDuty.DestroyAsset) return null;
            return map.HasStructureAt(order.Task.Point) ? order.Task.Point : null;
        }

        public bool TryStructureAttack(UnitState unit, double competingUtility)
        {
            if (StructureTarget(unit) is not { } point || map.BuildingAt(point) is not { Collapsed: false } structure) return false;
            double assigned = 0;
            foreach (var shot in turn.PendingAttacks)
            {
                if (shot.Attacker.Team != side || shot.Building is not { } target || !target.Equals(point)) continue;
                assigned += shot.Physical is { } physical
                    ? physical.Hits / 36.0 * (physical.MinimumDamageOnHit + physical.TargetDamage) / 2
                    : shot.Weapon.Outcome(turn.Method).ExpectedDamage;
            }
            double capacity = Math.Max(0, structure.Cf - assigned);
            var fire = turn.PreviewBuilding(unit, point);
            double expected = fire.Legal ? fire.Outcome(turn.Method).ExpectedDamage : 0;
            bool melee = turn.PreviewBuildingMelee(unit, point, out var contact);
            double meleeDamage = melee ? contact.Hits / 36.0 * (contact.MinimumDamageOnHit + contact.TargetDamage) / 2 : 0;
            double scale = 1 + Math.Min(2, assignments[unit].Task.Priority / 4);
            return scale * Math.Min(capacity, Math.Max(expected, meleeDamage)) > Math.Max(0.15, competingUtility) &&
                (expected >= meleeDamage ? turn.DeclareBuildingAttack(unit, point) : turn.DeclareBuildingMelee(unit, point));
        }

        public bool ProtectsSite(Hex point)
        {
            foreach (var (rule, _) in mission.KnownGoals(side))
                if (rule.Kind == ObjectiveKind.ProtectAsset && mission.KnownGoalSites(side, rule.Site).Contains(point)) return true;
            return false;
        }

        public double AttackPriority(UnitState attacker, UnitState target)
        {
            if (!assignments.TryGetValue(attacker, out var order)) return 1;
            var task = order.Task;
            double priority = 1 + (task.Partner == target ? Math.Clamp(task.Priority / 6, 0, 1) * weights.focus : 0);
            if (mission.CargoOn(target) > 0 && task.Duty is (MissionDuty.Defend or MissionDuty.Intercept or MissionDuty.Escort))
                priority += weights.focus;
            if (mission.Definition.Kind == MissionKind.Retreat && mission.ScanReserved(side, target))
                priority *= .35;
            if (task.Duty is (MissionDuty.Defend or MissionDuty.Preserve or MissionDuty.Extract or MissionDuty.Scan or MissionDuty.Escort) &&
                target.Position.Distance(order.Anchor) > 8 && target.Position.Distance(attacker.Position) > 6)
                priority *= 0.65;
            return priority;
        }

        public string Reason(UnitState unit)
        {
            if (!assignments.TryGetValue(unit, out var entry)) return "";
            var role = MovementUtilityAi.InferRole(unit.Definition);
            string group = groups?.Invoke(unit) is { } membership ? $", group {membership.Role}" : "";
            return FormattableString.Invariant(
                $"{entry.Task.Duty} · {entry.Task.Id} · hex {entry.Anchor.ToOffset()} · {role}{group}, priority {entry.Task.Priority:F2}, fit {entry.Fit:F2}, allocation {allocationMilliseconds:F2} ms");
        }

        private void Refresh()
        {
            if (revision == turn.Roster.Revision && missionRevision == mission.TacticalRevision &&
                round == turn.Number && phase == turn.Phase) return;
            using var profile = AiProfile.Measure(AiOperation.Objective);
            long started = Stopwatch.GetTimestamp();
            revision = turn.Roster.Revision; missionRevision = mission.TacticalRevision;
            round = turn.Number; phase = turn.Phase;
            friends.Clear(); foes.Clear(); reservations.Clear(); entryLanes.Clear(); work.Clear();
            foreach (var unit in turn.Roster.AllUnits)
            {
                if (unit.Carrier != null || unit.Withdrawn || unit.IsDestroyed || unit.Definition.Profile == null) continue;
                if (unit.Team == side) friends.Add(unit);
                else if (visible == null || visible(unit)) foes.Add(unit);
            }
            if (friends.Count == 0) { assignments.Clear(); previousAssignments.Clear(); return; }
            if (mission.Definition.Layout != null)
                foreach (var hex in mission.FriendlyArrivalCells(side, round + 1))
                    entryLanes.Add(hex);
            else
                foreach (var edge in mission.FriendlyArrivals(side, round + 1))
                    foreach (var hex in MissionBattle.DeploymentCells(map, new MissionDeployment(edge, round)).Take(3))
                        entryLanes.Add(hex);
            AddWork();
            (assignments, previousAssignments) = (previousAssignments, assignments);
            assignments.Clear();
            groupOrders.Clear();
            foreach (var unit in friends)
            {
                if (mission.CargoOn(unit) > 0 && ExitGoal(unit.Position, out var exit))
                    Assign(unit, new Task("deliver cargo", MissionDuty.Extract, exit, 0, 1, 11), 4);
                else if (mission.ContinuingScan(unit, out var point, out var target))
                    Assign(unit, new Task("finish scan", MissionDuty.Scan, point, mission.ScanRange(unit), 1, 10,
                        target, siteScan: target == null), 4);
            }
            foreach (var task in work.OrderByDescending(task => task.Priority))
            {
                for (int slot = 0; slot < task.Slots; slot++)
                {
                    UnitState best = null;
                    double bestFit = double.NegativeInfinity;
                    foreach (var unit in friends)
                    {
                        if (assignments.ContainsKey(unit) || unit.Withdrawing || !unit.CanMove &&
                            task.Duty is (MissionDuty.Extract or MissionDuty.Recover or MissionDuty.Capture)) continue;
                        double fit = Fit(unit, task);
                        if (previousAssignments.TryGetValue(unit, out var old) && old.Task.Id == task.Id && old.Task.Point.Equals(task.Point))
                            fit += weights.continuity;
                        var group = groups?.Invoke(unit);
                        if (group.HasValue && groupOrders.TryGetValue(group.Value.Id, out string assigned) && assigned == task.Id)
                            fit += weights.groupFit;
                        if (fit <= bestFit) continue;
                        best = unit; bestFit = fit;
                    }
                    if (best == null) break;
                    Assign(best, task, bestFit);
                }
            }
            foreach (var unit in friends)
            {
                if (assignments.ContainsKey(unit)) continue;
                var nearest = Nearest(foes, unit.Position);
                var specialist = Nearest(friends, unit.Position, other => other != unit &&
                    assignments.TryGetValue(other, out var order) &&
                    order.Task.Duty is (MissionDuty.Scan or MissionDuty.Recover or MissionDuty.Extract));
                if (specialist != null && nearest != null)
                {
                    var front = Toward(specialist.Position, nearest.Position, 2);
                    var duty = MovementUtilityAi.InferRole(unit.Definition) == TacticalRole.Sniper ? MissionDuty.Screen : MissionDuty.Escort;
                    Assign(unit, new Task("cover specialist", duty, front, 2, 1, 3.1, specialist), 1);
                    continue;
                }
                bool safe = unit.Withdrawing || !unit.CanAttack || Durability(unit) < 0.35 ||
                    mission.Score(side) > mission.Score(BattleTurn.Other(side)) && round >= mission.Definition.TurnLimit - 1;
                var point = safe ? Toward(unit.Position, HomePoint(side, unit.Position), 4) :
                    nearest == null ? Center : Toward(Center, nearest.Position, 2);
                Assign(unit, new Task("reserve", safe ? MissionDuty.Preserve : MissionDuty.Screen, point, 3, 1, 1.5, nearest), 1);
            }
            allocationMilliseconds = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;

            void Assign(UnitState unit, Task task, double fit)
            {
                var anchor = task.Duty == MissionDuty.Extract ? task.Point : ReserveAnchor(task, unit);
                assignments.Add(unit, new Assignment(task, anchor, fit));
                if (!reservations.ContainsKey(anchor)) reservations.Add(anchor, unit);
                var group = groups?.Invoke(unit);
                if (group.HasValue && !groupOrders.ContainsKey(group.Value.Id)) groupOrders.Add(group.Value.Id, task.Id);
            }
        }
    }
}
