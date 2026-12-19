using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum MissionMove { Extract, Load, Unload, Capture }

    public sealed partial class BattleTurn
    {
        public MissionBattle Mission { get; private set; }
        internal static Team Other(Team side) => Opposite(side);
        internal int MissionEdgeDistance(Hex hex, HomeEdge edge) => DistanceToEdge(hex, edge);
        internal void MissionLog(string message) => Log(message);
        internal bool HasDeclaredPhysical(UnitState unit) => attacks.Exists(order => order.Attacker == unit && order.Physical.HasValue);

        public MissionBattle ConfigureMission(MissionDefinition definition, IReadOnlyList<MissionSite> sites)
        {
            if (Mission != null || Phase != TurnPhase.Initiative || Number != 1)
                throw new InvalidOperationException("A mission must be configured before initiative.");
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            Mission = new MissionBattle(this, definition, sites ?? Array.Empty<MissionSite>());
            SetHomeEdges(definition.Home(Team.Allied), definition.Home(Team.Enemy));
            return Mission;
        }

        public bool CanMissionMove(MovementPlan plan, MissionMove action)
        {
            if (Mission == null || plan == null || !plan.Active || !CanMove(plan.Unit) || plan.Dismounting ||
                plan.AttackIntent != PhysicalAttackIntent.None || plan.Mode == MovementMode.Sprint && action != MissionMove.Extract ||
                plan.DestinationBuildingLevel > 0 && !plan.DestinationBridgeLevel.HasValue || !plan.CanCommit(plan.Destination)) return false;
            var unit = plan.Unit;
            return action switch
            {
                MissionMove.Extract => plan.Remaining >= 2 && !plan.RetreatGoal.HasValue && CanMissionExit(unit, plan.Destination),
                MissionMove.Load => plan.Mode != MovementMode.Jump && plan.FlightDestination?.Altitude.HasValue != true &&
                    Mission.CanLoad(unit, plan.Destination),
                MissionMove.Unload => Mission.CargoOn(unit) > 0 && plan.FlightDestination?.Altitude.HasValue != true,
                MissionMove.Capture => MissionCaptureTarget(unit, plan.Destination) != null,
                _ => false
            };
        }

        public bool CommitMissionMove(MovementPlan plan, MissionMove action, HexDirection facing)
        {
            if (!CanMissionMove(plan, action) || !plan.ChoosingFacing && !plan.LockDestination()) return false;
            plan.MissionAction = action;
            if (plan.Confirm(facing)) return true;
            plan.MissionAction = null;
            return false;
        }

        private bool CanMissionExit(UnitState unit, Hex destination)
        {
            foreach (HomeEdge edge in Enum.GetValues(typeof(HomeEdge)))
                if (DistanceToEdge(destination, edge) == 0 && Mission.Definition.CanExit(unit.Team, edge, Number)) return true;
            return false;
        }

        private UnitState MissionCaptureTarget(UnitState captor, Hex destination)
        {
            if (Mission.Definition.Kind != MissionKind.AssetCapture || captor.Team != Mission.Definition.Attacker ||
                captor.Definition.Profile?.IsInfantry != true || captor.Airborne) return null;
            foreach (var enemy in roster.Units)
            {
                if (enemy.Team == captor.Team || enemy.IsDestroyed || enemy.Airborne || !Crippled(enemy) ||
                    destination.Distance(enemy.Position) != 1) continue;
                int captorLevel = GroundMovement.Level(roster.Map[destination], captor.Definition.Profile);
                if (Math.Abs(enemy.LevelOn(roster.Map[enemy.Position]) - captorLevel) <= 1) return enemy;
            }
            return null;
        }

        internal bool ResolveMissionMove(MovementPlan plan)
        {
            var unit = plan.Unit;
            if (Mission == null || plan.MissionAction == null || unit.IsDestroyed || unit.Withdrawn || plan.TerrainInterrupted ||
                !unit.Position.Equals(plan.Destination)) return false;
            switch (plan.MissionAction)
            {
                case MissionMove.Extract when CanMissionExit(unit, unit.Position):
                    WithdrawUnit(unit, MissionDeparture.Extracted);
                    CompleteMovementSlot(unit);
                    return true;
                case MissionMove.Load:
                    Mission.Load(unit);
                    break;
                case MissionMove.Unload:
                    Mission.Unload(unit);
                    break;
                case MissionMove.Capture:
                    if (MissionCaptureTarget(unit, unit.Position) is { } captive)
                    {
                        if (movers.Remove(captive) && quota[(int)captive.Team] > 0) quota[(int)captive.Team]--;
                        WithdrawUnit(captive, MissionDeparture.Captured);
                    }
                    break;
            }
            return false;
        }
    }
}
