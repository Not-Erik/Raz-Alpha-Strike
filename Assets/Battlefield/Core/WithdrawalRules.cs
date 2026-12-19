using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum HomeEdge { LowRow, HighRow, LowColumn, HighColumn }

    public sealed partial class BattleTurn
    {
        private readonly HomeEdge?[] homeEdges = new HomeEdge?[2];
        private readonly List<UnitState> withdrawn = new();
        public IReadOnlyList<UnitState> WithdrawnUnits => withdrawn.AsReadOnly();
        public event Action<UnitState> UnitWithdrawn;

        public bool SetHomeEdges(HomeEdge allied, HomeEdge enemy)
        {
            if (Phase != TurnPhase.Initiative || Number != 1 || allied == enemy ||
                !Enum.IsDefined(typeof(HomeEdge), allied) || !Enum.IsDefined(typeof(HomeEdge), enemy)) return false;
            homeEdges[0] = allied;
            homeEdges[1] = enemy;
            return true;
        }

        private int DistanceToEdge(Hex hex, HomeEdge edge)
        {
            var (column, row) = hex.ToOffset();
            var map = roster.Map;
            return edge switch
            {
                HomeEdge.LowRow => row,
                HomeEdge.HighRow => map.Height - 1 - row,
                HomeEdge.LowColumn => column,
                _ => map.Width - 1 - column
            };
        }

        private int RetreatDistance(UnitState unit, Hex point, HomeEdge home)
        {
            if (!HasCommand(unit.Team, CommandAbility.FastWithdrawal)) return DistanceToEdge(point, home);
            int best = DistanceToEdge(point, home);
            HomeEdge? forbidden = homeEdges[(int)Opposite(unit.Team)];
            foreach (var edge in Enum.GetValues(typeof(HomeEdge)))
                if ((HomeEdge)edge != forbidden) best = Math.Min(best, DistanceToEdge(point, (HomeEdge)edge));
            return best;
        }

        private bool AtRetreatExit(UnitState unit)
        {
            if (homeEdges[(int)unit.Team] is not { } edge) return false;
            return DistanceToEdge(unit.Position, edge) == 0 || HasCommand(unit.Team, CommandAbility.FastWithdrawal) &&
                AtPermittedFastExit(unit);
        }

        private bool AtPermittedFastExit(UnitState unit)
        {
            if (homeEdges[(int)Opposite(unit.Team)] is not { } forbidden || DistanceToEdge(unit.Position, forbidden) == 0) return false;
            var (column, row) = unit.Position.ToOffset();
            return column == 0 || row == 0 || column == roster.Map.Width - 1 || row == roster.Map.Height - 1;
        }

        public bool CanWithdrawVoluntarily(UnitState unit) => CanMove(unit) &&
            HasCommand(unit.Team, CommandAbility.FastWithdrawal) && AtPermittedFastExit(unit);

        public bool WithdrawVoluntarily(UnitState unit)
        {
            if (!CanWithdrawVoluntarily(unit)) return false;
            WithdrawUnit(unit, MissionDeparture.Withdrawn);
            CompleteMovementSlot(unit);
            CheckConclusion(true);
            return true;
        }

        private void WithdrawUnit(UnitState unit, MissionDeparture departure = MissionDeparture.ForcedWithdrawal)
        {
            var passengers = new List<UnitState>(unit.Passengers);
            foreach (var passenger in passengers) Remove(passenger);
            Remove(unit);

            void Remove(UnitState leaving)
            {
                Mission?.RecordDeparture(leaving, departure);
                if (!roster.RemoveWithdrawn(leaving)) return;
                withdrawn.Add(leaving);
                Log($"{BattleDamage.Name(leaving)} withdraws at {unit.Position.ToOffset()}.",
                    detail: "Removed alive. Passengers leave with their carrier. No destruction or damage is applied.");
                UnitWithdrawn?.Invoke(leaving);
            }
        }

        internal bool PrepareRetreat(MovementPlan plan)
        {
            var unit = plan.Unit;
            if (!RequiresWithdrawal(unit)) return true;
            if (homeEdges[(int)unit.Team] is not { } edge || AtRetreatExit(unit) || plan.VerticalOnly) return false;
            var map = roster.Map;
            Hex? goal = null;
            var route = new List<Hex>();
            var longest = new List<Hex>();
            if (plan.Mode == MovementMode.Jump || plan.IsFlight)
            {
                int bestDistance = RetreatDistance(unit, unit.Position, edge), bestCost = -1;
                for (int index = 0; index < map.Count; index++)
                {
                    var hex = Hex.FromOffset(index % map.Width, index / map.Width);
                    int distance = RetreatDistance(unit, hex, edge);
                    if (distance > bestDistance || hex.Equals(unit.Position) || !plan.IsReachable(hex) || !RetreatSafe(unit, hex)) continue;
                    int cost = plan.IsFlight ? plan.FlightCost(hex) : 2 * unit.Position.Distance(hex);
                    if (distance == bestDistance && (goal == null || cost <= bestCost)) continue;
                    bestDistance = distance;
                    bestCost = cost;
                    goal = hex;
                }
            }
            else
            {
                var search = new MovementPlan(roster, map, unit, map.Count * 12, plan.Mode);
                if (unit.BuildingPosition == BuildingPosition.Interior)
                {
                    search.SetBuildingEntry(false);
                    plan.SetBuildingEntry(false);
                }
                int bestCost = int.MaxValue, bestRisk = int.MaxValue;
                for (int index = 0; index < map.Count; index++)
                {
                    var hex = Hex.FromOffset(index % map.Width, index / map.Width);
                    if (RetreatDistance(unit, hex, edge) != 0 || !search.TryRetreatPath(hex, route, out int cost)) continue;
                    int risk = 0;
                    foreach (var step in route)
                        if (!step.Equals(unit.Position) && !RetreatSafe(unit, step)) risk++;
                    if (risk > bestRisk || risk == bestRisk && cost >= bestCost) continue;
                    bestRisk = risk;
                    bestCost = cost;
                    longest.Clear();
                    longest.AddRange(route);
                }
                for (int index = longest.Count - 1; index > 0; index--)
                    if (plan.IsReachable(longest[index]) && !RoutedContact(unit, longest[index])) { goal = longest[index]; break; }
            }
            if (!goal.HasValue || !plan.LockWaypoint(goal.Value)) return false;
            plan.RequireRetreatDestination(goal.Value);
            return true;
        }

        internal double MovementAiRetreatRank(UnitState unit, MovementPlan plan, double utility)
        {
            if (homeEdges[(int)unit.Team] is not { } home) return utility;
            // Compare the routes already prescribed by withdrawal validation across movement modes.
            return -RetreatDistance(unit, plan.Destination, home) + Math.Clamp(utility, -100, 100) * 0.001;
        }

        private bool RetreatSafe(UnitState unit, Hex destination)
        {
            var tile = roster.Map[destination];
            if (tile.TerrainId is "magma-crust" or "magma-liquid" or "quicksand" || tile.WaterDepth >= 11 ||
                (Environment?.At(destination) & (EnvironmentalHex.Fire | EnvironmentalHex.CorrosivePool)) is
                    EnvironmentalHex.Fire or EnvironmentalHex.CorrosivePool or (EnvironmentalHex.Fire | EnvironmentalHex.CorrosivePool)) return false;
            return !RoutedContact(unit, destination);
        }

        private bool RoutedContact(UnitState unit, Hex destination)
        {
            if (!unit.Routed) return false;
            foreach (var enemy in roster.Units)
                if (enemy.Team != unit.Team && enemy.Carrier == null && !enemy.IsDestroyed &&
                    enemy.Position.Distance(destination) <= 1 && enemy.Position.Distance(unit.Position) > 1) return true;
            return false;
        }

        private bool CompleteRetreatIfAtExit(UnitState unit)
        {
            if (!RequiresWithdrawal(unit) || !AtRetreatExit(unit)) return false;
            WithdrawUnit(unit);
            CompleteMovementSlot(unit);
            CheckConclusion(true);
            return true;
        }
    }
}
