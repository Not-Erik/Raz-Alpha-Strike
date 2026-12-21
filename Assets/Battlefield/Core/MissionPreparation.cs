using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public readonly struct MissionPlacement
    {
        public readonly UnitDefinition Unit;
        public readonly Team Side;
        public readonly Hex Hex;
        public readonly MissionDeployment Deployment;
        public readonly Guid? PilotId;

        internal MissionPlacement(UnitDefinition unit, Team side, Hex hex, MissionDeployment deployment, Guid? pilotId = null)
        { Unit = unit; Side = side; Hex = hex; Deployment = deployment; PilotId = pilotId; }
    }

    public static class MissionPreparation
    {
        public static string ScheduleIssue(MissionDefinition mission)
        {
            foreach (var objective in mission.Objectives)
            {
                int deadline = objective.Deadline == 0 ? mission.TurnLimit : objective.Deadline;
                if (deadline > mission.TurnLimit || objective.FirstTurn > deadline ||
                    objective.ConsecutiveTurns > deadline - objective.FirstTurn + 1 ||
                    objective.Measure != ObjectiveMeasure.Count && objective.Required > 100)
                    return $"{objective.Name} has an impossible deadline or threshold.";
            }
            return null;
        }

        public static string Plan(BattlefieldMap map, MissionDefinition mission, IReadOnlyList<MissionSite> sites,
            IReadOnlyList<UnitDefinition> allied, IReadOnlyList<UnitDefinition> enemy, int alliedCommander, int enemyCommander,
            List<MissionPlacement> positions)
        {
            positions.Clear();
            if (allied?.Count > 0 && enemy?.Count > 0)
            {
                var error = MissionBoard.ValidateComposition(mission, allied, enemy);
                if (error != null) return error;
            }
            var occupied = new Dictionary<(int Turn, bool Standstill), HashSet<Hex>>();
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            {
                var units = side == Team.Allied ? allied : enemy;
                if (units == null || units.Count == 0) continue;
                int commander = side == Team.Allied ? alliedCommander : enemyCommander;
                if (commander < 0) commander = Enumerable.Range(0, units.Count).OrderBy(i => units[i].Profile.Skill).First();
                int ordinal = 0;
                for (int i = 0; i < units.Count; i++)
                {
                    var unit = units[i];
                    var deployment = mission.Deployment(side, i == commander ? -1 : ordinal++, units.Count);
                    var start = mission.Layout?.Start(side, i) ?? default;
                    if (mission.Layout != null) deployment = mission.Layout.Deployment(start, deployment);
                    try { start.Readout(unit); }
                    catch (ArgumentException error) { return error.Message; }
                    if (deployment.Turn > mission.TurnLimit)
                        return $"{side}'s turn {deployment.Turn} reinforcement arrives after the mission ends.";
                    var key = (deployment.Turn, deployment.Standstill);
                    if (!occupied.TryGetValue(key, out var cells)) occupied[key] = cells = new HashSet<Hex>();
                    var candidates = start.FreeEntry ? FreeEntryCells(map) : MissionBoard.DeploymentCells(map, mission, side, deployment, sites);
                    if (mission.Layout != null) candidates = mission.Layout.Candidates(side, deployment, start, candidates);
                    var destination = candidates
                        .Where(hex => MissionBoard.CanDeploy(map, hex, unit.Profile) && !cells.Contains(hex) &&
                            (mission.Layout == null || deployment.Turn != 1 || deployment.Standstill ||
                                !occupied.TryGetValue((0, false), out var initial) || !initial.Contains(hex)))
                        .Select(hex => (Hex?)hex).FirstOrDefault();
                    if (!destination.HasValue)
                        return $"{side} has no legal deployment space for {unit.DisplayName} (turn {deployment.Turn}).";
                    cells.Add(destination.Value);
                    positions.Add(new MissionPlacement(unit, side, destination.Value, deployment, mission.Layout?.Pilot(side, i)));
                }
            }
            return null;
        }

        internal static IEnumerable<Hex> FreeEntryCells(BattlefieldMap map) => Enumerable.Range(0, map.Count)
            .Select(index => Hex.FromOffset(index % map.Width, index / map.Width))
            .OrderBy(hex => hex.Distance(Hex.FromOffset(map.Width / 2, map.Height / 2)));

        // Forecast is unopposed. It uses actual terrain costs and legal stops but does not predict an enemy's moves.
        public static IReadOnlyList<string> TimingWarnings(BattlefieldMap map, MissionDefinition mission,
            IReadOnlyList<MissionSite> sites, IReadOnlyList<MissionPlacement> positions)
        {
            var warnings = new List<string>();
            var all = Enumerable.Range(0, map.Count).Select(i => Hex.FromOffset(i % map.Width, i / map.Width)).ToArray();
            var movement = positions.Select(position => new Transit(map, position)).ToArray();
            foreach (var rule in mission.Objectives.Where(item => !item.Hidden))
            {
                if (rule.Kind is not (ObjectiveKind.Reach or ObjectiveKind.Hold or ObjectiveKind.Extract or
                    ObjectiveKind.RecoverCargo or ObjectiveKind.DeliverCargo or ObjectiveKind.CaptureUnit)) continue;
                int last = Math.Min(mission.TurnLimit, rule.Deadline == 0 ? mission.TurnLimit : rule.Deadline);
                int by = last - rule.ConsecutiveTurns + 1;
                var force = movement.Where(entry => entry.Position.Side == rule.Side &&
                    (mission.Layout?.CustomObjectives == true
                        ? rule.CountsOpponents || rule.Includes(entry.Position.Unit.Profile.Kind, entry.Position.PilotId)
                        : rule.UnitType == null || entry.Position.Unit.Profile.Kind == rule.UnitType)).ToArray();
                if (force.Length == 0) continue;
                var ownEdge = mission.Home(rule.Side);
                var opposingEdge = mission.Home(BattleTurn.Other(rule.Side));
                bool extracting = rule.Kind is ObjectiveKind.Extract or ObjectiveKind.DeliverCargo;
                var exitCells = extracting ? mission.ExitCells(map, rule.Side, rule.FirstTurn, last).ToArray() : Array.Empty<Hex>();
                bool pv = rule.Measure is ObjectiveMeasure.StartingPvPercent or ObjectiveMeasure.SurvivingPvPercent;
                bool useStarting = rule.Measure is ObjectiveMeasure.StartingPvPercent or ObjectiveMeasure.StartingCountPercent;
                long total = force.Where(unit => !useStarting || unit.Position.Deployment.StartingForce).Sum(Weight);
                long needed = rule.Measure == ObjectiveMeasure.Count ? rule.Required : Math.Max(1, (total * rule.Required + 99) / 100);
                long eligible = 0;
                foreach (var unit in force)
                {
                    if (useStarting && !unit.Position.Deployment.StartingForce) continue;
                    if (rule.Site == "slow" && Math.Max(unit.Position.Unit.GroundMove, unit.Position.Unit.JumpMove) > 16) continue;
                    bool cargo = rule.Kind is ObjectiveKind.DeliverCargo or ObjectiveKind.RecoverCargo;
                    bool possible = rule.Kind switch
                    {
                        ObjectiveKind.Extract => unit.Reaches(exitCells, by, exit: true),
                        ObjectiveKind.CaptureUnit => unit.Position.Unit.Profile.IsInfantry,
                        ObjectiveKind.DeliverCargo or ObjectiveKind.RecoverCargo =>
                            unit.CanCarry && (unit.Position.Unit.Profile.IsMech || force.Any(other => other.Position.Unit.Profile.IsInfantry)) &&
                            unit.CanRecover(all.Where(hex => map.BuildingAt(hex) == null &&
                                sites.Any(site => site.Cargo && hex.Distance(site.Hex) <= 1)), exitCells, by, extracting),
                        _ => unit.Reaches(all.Where(Within), by)
                    };
                    if (possible) eligible += cargo ? unit.CargoCapacity : Weight(unit);
                    if (eligible >= needed) break;
                }
                if (eligible < needed)
                    warnings.Add($"{rule.Side} · {rule.Name}: only {eligible}/{needed} eligible {(pv ? "PV" : "units or components")} by turn {Math.Max(0, by)} in the unopposed route forecast.");

                long Weight(Transit unit) => pv ? CombatPointValue.Adjust(unit.Position.Unit.Profile.Pv, unit.Position.Unit.Profile.Skill) : 1;

                bool Within(Hex hex)
                {
                    int home = MissionBoard.EdgeDistance(map, hex, ownEdge), away = MissionBoard.EdgeDistance(map, hex, opposingEdge);
                    return rule.Site switch
                    {
                        "enemyHalf" => away < home,
                        "ownHalf" => home < away,
                        "farEdge" => away <= rule.Radius,
                        "centerLine" => Math.Abs(home - away) <= rule.Radius * 2 + 1,
                        "cargo" => sites.Any(site => site.Cargo && hex.Distance(site.Hex) <= rule.Radius),
                        "sites" => sites.Any(site => site.Structure != null && hex.Distance(site.Hex) <= rule.Radius),
                        _ => sites.Any(site => site.Id == rule.Site && hex.Distance(site.Hex) <= rule.Radius)
                    };
                }
            }
            return warnings.AsReadOnly();
        }

        private sealed class Transit
        {
            internal readonly MissionPlacement Position;
            private readonly BattlefieldMap map;
            private readonly UnitState unit;
            private readonly UnitRoster roster;
            private readonly bool loaded;
            private readonly List<FlightStep> path = new();
            private BridgeRoutes ground;
            private VtolRoutes flight;
            private Dictionary<Hex, int> jumps;

            internal Transit(BattlefieldMap map, MissionPlacement position, bool loaded = false)
            {
                this.map = map;
                this.loaded = loaded;
                Position = position;
                roster = new UnitRoster(map);
                roster.TryPlace(position.Unit, position.Side, position.Hex, MissionBoard.EntryFacing(position.Deployment.Edge), out unit);
            }

            internal int CargoCapacity => MissionBattle.CargoCapacity(Position.Unit);
            internal bool CanCarry => CargoCapacity > 0;
            private int FirstMove => Math.Max(1, Position.Deployment.Turn) + (Position.Deployment.Standstill ? 1 : 0);

            internal bool CanRecover(IEnumerable<Hex> contacts, Hex[] exits, int deadline, bool deliver)
            {
                foreach (var contact in contacts.OrderBy(point => point.Distance(Position.Hex)))
                {
                    for (int pickup = FirstMove; pickup <= deadline - (deliver ? 1 : 0); pickup++)
                    {
                        if (!Reaches(new[] { contact }, pickup)) continue;
                        if (!deliver) return true;
                        var start = new MissionDeployment(Position.Deployment.Edge, pickup + 1);
                        var carrier = new Transit(map, new MissionPlacement(Position.Unit, Position.Side, contact, start), loaded: true);
                        if (carrier.Reaches(exits, deadline, exit: true)) return true;
                        break;
                    }
                }
                return false;
            }

            internal bool Reaches(IEnumerable<Hex> points, int deadline, bool exit = false)
            {
                int turns = deadline - FirstMove + 1;
                if (unit == null || turns < 0) return false;
                int exitCost = exit ? 2 : 0;
                int mv = Math.Max(0, unit.GroundMove - (loaded ? 2 : 0));
                foreach (var point in points.OrderBy(point => point.Distance(Position.Hex)))
                {
                    if (point.Equals(Position.Hex) && (!exit || turns > 0 && mv >= exitCost)) return true;
                    if (turns == 0) continue;
                    var end = new FlightStep(point, null);
                    if (unit.Definition.Profile.IsVtol)
                    {
                        if (mv < 4 || point.Distance(Position.Hex) * 2 + exitCost > (long)turns * mv) continue;
                        if (flight == null)
                        {
                            flight = new VtolRoutes(map, roster, unit);
                            flight.Search(new FlightStep(Position.Hex, null), map.Count * 16, verticalOnly: false);
                        }
                        if (VtolRoutes.SafeLanding(map[point], unit.Definition.Profile) &&
                            flight.TryCost(end, map.Count * 16, out _, out int cost) && cost + exitCost <= (long)turns * mv)
                            return true;
                        continue;
                    }
                    if (mv >= 2 && point.Distance(Position.Hex) <= (long)turns * Math.Max(1, mv / 2))
                    {
                        if (ground == null)
                        {
                            ground = new BridgeRoutes(map, roster, unit, Cost);
                            ground.Search(new FlightStep(Position.Hex, null), map.Count * 16, false, true);
                        }
                        if (Walk(end, mv, turns, exitCost)) return true;
                        if (map.RoofLevel(point) is int roof && Walk(new FlightStep(point, roof), mv, turns, exitCost)) return true;
                        foreach (var bridge in map.BridgesAt(point))
                            if (!bridge.Collapsed && Walk(new FlightStep(point, bridge.DeckLevel), mv, turns, exitCost)) return true;
                    }
                    if (unit.JumpMove >= 2 && point.Distance(Position.Hex) * 2L + exitCost <= (long)turns * unit.JumpMove &&
                        JumpReaches(point, turns, exitCost)) return true;
                }
                return false;
            }

            private bool Cost(Hex from, Hex to, out int cost) => GroundMovement.TryUnitCost(map[from], map[to], unit, out cost);

            private bool Walk(FlightStep end, int allowance, int turns, int exitCost)
            {
                path.Clear();
                if (!ground.TryPath(end, path, out _, out _)) return false;
                var previous = new FlightStep(Position.Hex, null);
                int used = 1, spent = 0;
                foreach (var step in path)
                {
                    if (step.Equals(previous)) continue;
                    if (!ground.TryEdge(previous, step, out int cost)) return false;
                    // A single otherwise legal ground edge can use a minimum move, but leaves no exit allowance.
                    if (spent > 0 && cost > allowance - spent) { used++; spent = 0; }
                    spent = Math.Min(allowance, spent + cost);
                    previous = step;
                }
                if (exitCost > allowance - spent) used++;
                return used <= turns;
            }

            private bool JumpReaches(Hex end, int turns, int exitCost)
            {
                if (CombatGeometry.CanJump(map, Position.Hex, end, unit.JumpMove - exitCost, unit.Definition.Profile))
                    return true;
                if (turns < 2) return false;
                if (jumps == null)
                {
                    jumps = new Dictionary<Hex, int> { [Position.Hex] = 0 };
                    var queue = new Queue<Hex>();
                    queue.Enqueue(Position.Hex);
                    int radius = Math.Min(map.Width, unit.JumpMove / 2);
                    while (queue.TryDequeue(out var from))
                    {
                        var (col, row) = from.ToOffset();
                        for (int y = Math.Max(0, row - radius); y <= Math.Min(map.Height - 1, row + radius); y++)
                        for (int x = Math.Max(0, col - radius); x <= Math.Min(map.Width - 1, col + radius); x++)
                        {
                            var next = Hex.FromOffset(x, y);
                            if (jumps.ContainsKey(next) || !CombatGeometry.CanJump(map, from, next, unit.JumpMove, unit.Definition.Profile)) continue;
                            jumps.Add(next, jumps[from] + 1);
                            queue.Enqueue(next);
                        }
                    }
                }
                return jumps.TryGetValue(end, out int time) && (time < turns || time == turns && exitCost == 0) ||
                    exitCost > 0 && jumps.Any(entry => entry.Value < turns &&
                        CombatGeometry.CanJump(map, entry.Key, end, unit.JumpMove - exitCost, unit.Definition.Profile));
            }
        }
    }
}
