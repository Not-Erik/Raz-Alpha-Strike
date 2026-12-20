using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class MissionCoordinator
    {
        public sealed class MovementGuide
        {
            private readonly MissionCoordinator owner;
            private readonly UnitState unit;
            private readonly Hex anchor;
            private readonly Hex start;
            private readonly int radius;
            private readonly double priority;
            private readonly Hex? previous;
            private readonly UnitState scanTarget;
            private readonly Hex? scanLead;
            private readonly bool siteScan;
            private readonly Dictionary<Hex, int> path;
            private readonly Dictionary<(Hex, MovementMode, int), bool> scanContacts = new();
            public MissionDuty Duty { get; }
            public string ObjectiveId { get; }
            public Hex Anchor => anchor;
            internal double FireScale => Duty is MissionDuty.Intercept or MissionDuty.DestroyAsset ? 0.85 :
                Duty is MissionDuty.Extract or MissionDuty.Recover or MissionDuty.Preserve or MissionDuty.Scan ? owner.weights.routineFire : 0.62;
            internal double Safety => 1 + (Duty is MissionDuty.Extract or MissionDuty.Preserve or MissionDuty.Scan ?
                owner.weights.preserve * 0.35 / Math.Max(0.4, Durability(unit)) : 0);
            internal bool AllowBoarding => Duty is MissionDuty.Advance or MissionDuty.Flank or MissionDuty.Screen or MissionDuty.Escort;
            internal bool AllowContact => Duty is MissionDuty.Advance or MissionDuty.Flank or MissionDuty.Intercept;

            internal MovementGuide(MissionCoordinator owner, UnitState unit, MissionDuty duty, Hex anchor, int radius,
                double priority, bool siteScan, UnitState scanTarget, string objective, Hex? previous, List<Hex> route)
            {
                this.owner = owner; this.unit = unit; Duty = duty; this.anchor = anchor; this.priority = priority; start = unit.Position;
                this.previous = previous; ObjectiveId = objective;
                this.siteScan = siteScan; this.scanTarget = scanTarget;
                if (duty == MissionDuty.Scan && scanTarget != null && owner.mission.Definition.Kind == MissionKind.Retreat)
                {
                    var exit = owner.HomePoint(scanTarget.Team, scanTarget.Position);
                    int lead = Math.Clamp(Math.Max(scanTarget.GroundMove, scanTarget.JumpMove) / 2, 1, 5);
                    scanLead = owner.Toward(scanTarget.Position, exit, lead);
                }
                this.radius = duty == MissionDuty.Scan ? siteScan && unit.Definition.Profile.IsInfantry ? 0 :
                    owner.mission.ScanRange(unit) : radius;
                if (route != null)
                {
                    path = new Dictionary<Hex, int>();
                    for (int i = 0; i < route.Count; i++) path[route[i]] = Math.Max(0, route.Count - 1 - i - this.radius);
                }
            }

            internal int Distance(Hex point)
            {
                if (Duty == MissionDuty.Extract && owner.mission.ExitAt(unit.Team, point, owner.round)) return 0;
                if (path != null)
                {
                    if (path.TryGetValue(point, out int remaining)) return remaining;
                    if (path.TryGetValue(start, out int from)) return from + Math.Max(1, point.Distance(start));
                }
                return Math.Max(0, point.Distance(anchor) - radius);
            }

            internal bool Secured(Hex point) => Distance(point) == 0;

            internal double Position(Hex point, MovementMode mode)
            {
                double value = Math.Clamp(Distance(start) - Distance(point), -5, 6) *
                    owner.weights.progress * Math.Clamp(priority / 3.5, 0.5, 2);
                if (Secured(point)) value += owner.weights.secure * Math.Clamp(priority / 4, 0.5, 2);
                if (point.Equals(anchor) && Duty != MissionDuty.Extract) value += 0.25;
                if (scanLead is { } lead)
                    value += Math.Clamp(start.Distance(lead) - point.Distance(lead), -4, 5) * owner.weights.progress * .65;
                if (mode == MovementMode.Sprint && Duty is (MissionDuty.Scan or MissionDuty.Recover or MissionDuty.Defend or MissionDuty.DestroyAsset))
                    value -= 3;
                if (owner.reservations.TryGetValue(point, out var reserved) && reserved != unit)
                    value -= owner.weights.congestion * 1.6;
                if (owner.entryLanes.Contains(point)) value -= owner.weights.congestion * 2.2;
                if (previous.HasValue && !point.Equals(unit.Position) && point.Equals(previous.Value)) value -= owner.weights.reversal;
                return value;
            }

            internal MissionMove? Action(MovementPlan plan)
            {
                var action = Duty switch
                {
                    MissionDuty.Extract => MissionMove.Extract,
                    MissionDuty.Recover => MissionMove.Load,
                    MissionDuty.Capture => MissionMove.Capture,
                    _ => (MissionMove?)null
                };
                if (action.HasValue && owner.turn.CanMissionMove(plan, action.Value)) return action;
                if (Duty == MissionDuty.Extract && owner.mission.CargoOn(unit) > 0 &&
                    owner.mission.DeliverySiteFor(unit.Team) is { } delivery && delivery.Equals(plan.Destination) &&
                    owner.turn.CanMissionMove(plan, MissionMove.Unload)) return MissionMove.Unload;
                return null;
            }

            internal double ExecuteBonus => owner.weights.execute + priority;

            internal double ScanPosition(UnitState projected)
            {
                if (Duty != MissionDuty.Scan || !Secured(projected.Position) || !siteScan && scanTarget == null) return 0;
                var key = (projected.Position, projected.Movement, projected.LevelOn(owner.map[projected.Position]));
                if (!scanContacts.TryGetValue(key, out bool legal))
                {
                    legal = owner.mission.ProjectedScan(projected, scanTarget, anchor);
                    scanContacts.Add(key, legal);
                }
                return legal ? owner.weights.secure : -owner.weights.secure;
            }
        }
    }
}
