using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementPlan
    {
        private readonly UnitRoster roster;
        private readonly BattlefieldMap map;
        private readonly int revision;
        private readonly int allowance;
        private readonly int[] distance, parent;
        private readonly bool[] visited, minimum;
        private readonly List<Hex> locked = new();
        private readonly List<Hex> segment = new();
        private readonly Stack<(int Count, int Spent, bool Minimum)> history = new();
        private int spent;
        private bool usedMinimum, cancelled;
        private readonly IReadOnlyList<Hex> lockedView;
        private readonly VtolRoutes flight;
        private readonly List<FlightStep> lockedFlight = new(), flightSegment = new();
        private readonly IReadOnlyList<FlightStep> lockedFlightView;
        public bool IsFlight => flight != null;
        public bool VerticalOnly { get; }
        internal bool Dismounting { get; }
        public IReadOnlyList<FlightStep> LockedFlight => lockedFlightView;
        public FlightStep? FlightDestination => IsFlight ? lockedFlight[^1] : null;
        public int? FlightAltitude { get; private set; }
        public int FlightLevel => FlightAltitude ?? (FlightDestination is { } step ? VtolRoutes.Surface(map[step.Hex]) : 0);
        public bool CrashLanding => WaypointCount > 0 && FlightDestination is { Altitude: null } step && !VtolRoutes.SafeLanding(map[step.Hex], Unit.Definition.Profile);

        private int FlightBudget => Mode == MovementMode.Ground && history.Count == 0 ? Math.Max(2, Remaining) : Remaining;

        public bool CanSetFlightAltitude(int? altitude)
        {
            if (!Active || !IsFlight || ChoosingFacing || (CrashLanding && !VerticalOnly)) return false;
            var at = VerticalOnly ? lockedFlight[0] : lockedFlight[^1];
            int surface = VtolRoutes.Surface(map[at.Hex]);
            if (!VerticalOnly)
                return !altitude.HasValue || Math.Abs((long)altitude.Value - (at.Altitude ?? surface)) <= FlightBudget / 2;
            if (altitude < surface) return false;
            var tile = map[at.Hex];
            bool landing = !altitude.HasValue || altitude == surface;
            var destination = new FlightStep(at.Hex, landing ? null : altitude);
            return destination.Equals(at) ||
                (at.Altitude.HasValue || VtolRoutes.SafeLanding(tile, Unit.Definition.Profile)) &&
                (landing ? tile.BuildingHeight == 0 : altitude > VtolRoutes.Clearance(tile)) &&
                Math.Abs((long)(altitude ?? surface) - (at.Altitude ?? surface)) <= Math.Max(2, allowance) / 2;
        }

        public bool SetFlightAltitude(int? altitude)
        {
            if (!CanSetFlightAltitude(altitude)) return false;
            if (VerticalOnly && WaypointCount > 0) Undo();
            FlightAltitude = altitude;
            return true;
        }

        public int NextFlightLevel(int direction)
        {
            int next = FlightLevel + direction;
            if (VerticalOnly && direction < 0)
            {
                var tile = map[Unit.Position];
                if (next <= VtolRoutes.Clearance(tile)) return VtolRoutes.Surface(tile);
            }
            return next;
        }

        public bool MatchesDestination(Hex hex) => hex.Equals(Destination) &&
            (!IsFlight || SelectedFlight(hex).Equals(FlightDestination.Value));
        public bool IsLandingDestination(Hex hex) => IsFlight && map.Contains(hex) &&
            (!FlightAltitude.HasValue || FlightAltitude == VtolRoutes.Surface(map[hex]));
        private FlightStep SelectedFlight(Hex hex) => new FlightStep(hex, IsLandingDestination(hex) ? null : FlightAltitude);

        public bool CanPreviewFlight(Hex hex) => Active && IsFlight && map.Contains(hex) &&
            (!VerticalOnly || hex.Equals(Unit.Position)) && CanStop(hex) &&
            (!CrashLanding || MatchesDestination(hex)) && flight.TryCost(SelectedFlight(hex), FlightBudget, out _, out _);
        public int FlightCost(Hex hex) => IsFlight && flight.TryCost(SelectedFlight(hex), FlightBudget, out _, out int cost)
            ? spent + cost : spent;
        public int LockedCost => spent;
        public bool IsUnsafeFlightLanding(Hex hex) => IsLandingDestination(hex) &&
            !VtolRoutes.SafeLanding(map[hex], Unit.Definition.Profile);
        internal bool CanCommit(Hex destination) => IsFlight ? Destination.Equals(destination) && CanStop(destination) : IsReachable(destination);

        public UnitState Unit { get; }
        public MovementMode Mode { get; }
        private bool IsJump => Mode == MovementMode.Jump;
        public Hex Destination => locked[^1];
        public HexDirection ArrivalFacing(IReadOnlyList<Hex> preview = null)
        {
            if (Unit.Definition.Profile?.HasFacing == false) return Unit.Facing;
            var route = preview != null && preview.Count > 1 ? preview : lockedView;
            if (route.Count < 2) return Unit.Facing;
            Hex to = route[^1];
            int previous = route.Count - 2;
            while (previous >= 0 && route[previous].Equals(to)) previous--;
            if (previous < 0) return Unit.Facing;
            Hex from = route[previous];
            for (int index = 0; index < 6; index++)
                if (from.Neighbor((HexDirection)index).Equals(to)) return (HexDirection)index;
            if (IsJump)
            {
                var (x, z) = from.ToPlane();
                var (tx, tz) = to.ToPlane();
                return GroundMovement.SnapFacing(tx - x, tz - z, Unit.Facing, 0);
            }
            return Unit.Facing;
        }
        public IReadOnlyList<Hex> LockedPath => lockedView;
        public int WaypointCount => history.Count;
        internal MovementMode CommittedMode => usedMinimum ? MovementMode.Minimum :
            locked.Count > 1 ? Mode : MovementMode.Standstill;
        public int Remaining => usedMinimum ? 0 : allowance - spent;
        public bool ChoosingFacing { get; private set; }
        public bool Active => !cancelled && roster.Revision == revision && roster.CanPlan(Unit);
        public bool CanUndo => ChoosingFacing || history.Count != 0;

        internal MovementPlan(UnitRoster roster, BattlefieldMap map, UnitState unit, int allowance, MovementMode mode, bool verticalOnly = false, bool dismounting = false)
        {
            this.roster = roster;
            this.map = map;
            this.allowance = allowance;
            Mode = mode;
            VerticalOnly = verticalOnly;
            Dismounting = dismounting;
            revision = roster.Revision;
            Unit = unit;
            distance = new int[map.Count];
            parent = new int[map.Count];
            visited = new bool[map.Count];
            minimum = new bool[map.Count];
            lockedView = locked.AsReadOnly();
            lockedFlightView = lockedFlight.AsReadOnly();
            locked.Add(unit.Position);
            if (unit.Definition.Profile?.IsVtol == true)
            {
                FlightAltitude = unit.Altitude ?? VtolRoutes.Surface(map[unit.Position]) + (verticalOnly ? 0 : 1);
                lockedFlight.Add(new FlightStep(unit.Position, unit.Altitude));
                flight = new VtolRoutes(map, roster, unit);
            }
            if (!IsJump) Search();
        }

        public bool IsReachable(Hex hex) =>
            Active && map.Contains(hex) && CanStop(hex) && (IsFlight ?
                CanPreviewFlight(hex) && !IsUnsafeFlightLanding(hex) : IsJump ?
                !hex.Equals(Unit.Position) && 2 * Unit.Position.Distance(hex) <= allowance &&
                CombatGeometry.CanJump(map, Unit.Position, hex, allowance, Unit.Definition.Profile) : distance[Index(hex)] != int.MaxValue);

        public bool Preview(Hex destination, List<Hex> output, List<FlightStep> flightOutput = null)
        {
            output.Clear();
            flightOutput?.Clear();
            if (ChoosingFacing || ApproachStaged) return false;
            if (IsFlight)
            {
                if (!CanPreviewFlight(destination) || (IsUnsafeFlightLanding(destination) && roster.Turn == null)) return false;
                if (!flight.Preview(SelectedFlight(destination), FlightBudget, flightSegment, out _)) return false;
                foreach (var step in flightSegment) output.Add(step.Hex);
                flightOutput?.AddRange(flightSegment);
                return true;
            }
            if (!IsReachable(destination)) return false;
            if (IsJump)
            {
                output.Add(Unit.Position);
                output.Add(destination);
                return true;
            }
            for (int index = Index(destination); index >= 0; index = parent[index])
                output.Add(HexAt(index));
            output.Reverse();
            return true;
        }

        public bool LockWaypoint(Hex target)
        {
            if (MatchesDestination(target) || !Preview(target, segment)) return false;
            if (IsFlight)
            {
                if (!flight.TryCost(SelectedFlight(target), FlightBudget, out _, out int cost)) return false;
                history.Push((locked.Count, spent, usedMinimum));
                spent += cost;
                usedMinimum = spent > allowance;
                for (int i = 1; i < flightSegment.Count; i++)
                {
                    locked.Add(segment[i]);
                    lockedFlight.Add(flightSegment[i]);
                }
                Search();
                return true;
            }
            if (IsJump)
            {
                if (locked.Count > 1) locked.RemoveAt(1);
                history.Clear();
                history.Push((1, 0, false));
                locked.Add(target);
                spent = 2 * Unit.Position.Distance(target);
                return true;
            }
            history.Push((locked.Count, spent, usedMinimum));
            int index = Index(target);
            usedMinimum = minimum[index];
            spent += distance[index];
            for (int i = 1; i < segment.Count; i++) locked.Add(segment[i]);
            Search();
            return true;
        }

        public bool LockDestination()
        {
            if (!Active || ChoosingFacing || AttackIntent != PhysicalAttackIntent.None ||
                (VerticalOnly && !MatchesDestination(Unit.Position)) ||
                ((Dismounting || Mode != MovementMode.Ground) && locked.Count == 1)) return false;
            ChoosingFacing = true;
            return true;
        }

        public bool Undo()
        {
            if (!Active || ApproachStaged) return false;
            if (ChoosingFacing)
            {
                ChoosingFacing = false;
                return true;
            }
            if (history.Count == 0) return false;
            var previous = history.Pop();
            locked.RemoveRange(previous.Count, locked.Count - previous.Count);
            if (IsFlight)
            {
                lockedFlight.RemoveRange(previous.Count, lockedFlight.Count - previous.Count);
                FlightAltitude = lockedFlight[^1].Altitude;
            }
            spent = previous.Spent;
            usedMinimum = previous.Minimum;
            if (!IsJump) Search();
            return true;
        }

        public void Cancel()
        {
            if (!ApproachStaged) cancelled = true;
        }

        public PhysicalAttackIntent AttackIntent { get; private set; }
        internal PhysicalAttackIntent CommittedIntent => CommittedMode == Mode && !Destination.Equals(Unit.Position)
            ? AttackIntent : PhysicalAttackIntent.None;

        internal UnitState AttackTarget { get; private set; }
        public bool ApproachStaged { get; private set; }

        public void CollectAttackDestinations(List<Hex> destinations)
        {
            destinations.Clear();
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ApproachStaged) return;
            foreach (var target in roster.Units)
            {
                if (roster.Turn?.CanTargetWithMovement(Unit, target) != true) continue;
                for (int side = 0; side < 6; side++)
                {
                    var endpoint = target.Position.Neighbor((HexDirection)side);
                    if (!destinations.Contains(endpoint) && PreviewAttack(target, endpoint, out _))
                        destinations.Add(endpoint);
                }
            }
        }

        public bool PreviewAttack(UnitState target, Hex endpoint, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (!Active || AttackIntent == PhysicalAttackIntent.None ||
                roster.Turn?.CanTargetWithMovement(Unit, target) != true ||
                endpoint.Distance(target.Position) != 1 || endpoint.Equals(Unit.Position)) return false;
            if (ApproachStaged ? !endpoint.Equals(Destination) :
                !IsReachable(endpoint) || (!IsJump && minimum[Index(endpoint)])) return false;

            int cost = ApproachStaged ? spent : IsJump ? 2 * Unit.Position.Distance(endpoint) : spent + distance[Index(endpoint)];
            for (int side = 0; side < 6; side++)
            {
                var facing = (HexDirection)side;
                if (endpoint.Neighbor(facing).Equals(target.Position))
                    return PhysicalCombat.TryPreview(map, Unit, target, AttackIntent, endpoint, facing, cost, out preview);
            }
            return false;
        }

        public bool StageAttackApproach(Hex endpoint)
        {
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ApproachStaged) return false;
            foreach (var target in roster.Units)
            {
                if (!PreviewAttack(target, endpoint, out _)) continue;
                if (!LockWaypoint(endpoint)) return false;
                if (!roster.ReserveApproach(this))
                {
                    Undo();
                    return false;
                }
                ApproachStaged = true;
                return true;
            }
            return false;
        }

        public bool CompleteAttack(UnitState target)
        {
            if (!ApproachStaged || !PreviewAttack(target, Destination, out var attack)) return false;
            AttackTarget = target;
            if (roster.Commit(this, Destination, attack.Facing)) return true;
            AttackTarget = null;
            return false;
        }

        internal bool TryLockedAttack(HexDirection facing, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (AttackTarget == null || roster.Turn?.CanTargetWithMovement(Unit, AttackTarget) != true ||
                !Destination.Neighbor(facing).Equals(AttackTarget.Position)) return false;
            return PhysicalCombat.TryPreview(map, Unit, AttackTarget, AttackIntent, Destination, facing, spent, out preview);
        }

        public bool SetAttackIntent(PhysicalAttackIntent intent)
        {
            if (!Active || ChoosingFacing || ApproachStaged) return false;
            if (intent != PhysicalAttackIntent.None &&
                (Dismounting || Unit.Definition.Profile?.AllowsPhysical(intent) != true || !(intent switch
                {
                    PhysicalAttackIntent.Charge => Mode == MovementMode.Ground,
                    PhysicalAttackIntent.Dfa => Mode == MovementMode.Jump,
                    _ => false
                }))) return false;
            AttackIntent = intent;
            return true;
        }

        public bool Confirm(HexDirection facing) =>
            Active && ChoosingFacing && (uint)facing < 6 &&
            roster.Commit(this, Destination, facing);

        private void Search()
        {
            if (IsFlight)
            {
                flight.Search(lockedFlight[^1], FlightBudget, VerticalOnly);
                return;
            }
            Array.Fill(distance, int.MaxValue);
            Array.Fill(parent, -1);
            Array.Clear(visited, 0, visited.Length);
            Array.Clear(minimum, 0, minimum.Length);
            int start = Index(Destination);
            distance[start] = 0;
            int remaining = Remaining;

            // On these small maps a stable row-major scan gives a deterministic tie break.
            while (true)
            {
                int current = -1;
                int best = int.MaxValue;
                for (int index = 0; index < distance.Length; index++)
                    if (!visited[index] && distance[index] < best)
                    {
                        current = index;
                        best = distance[index];
                    }
                if (current < 0) break;
                visited[current] = true;
                var from = HexAt(current);
                for (int direction = 0; direction < 6; direction++)
                {
                    var next = from.Neighbor((HexDirection)direction);
                    if (!map.Contains(next) || !CanTraverse(next) ||
                        !GroundMovement.TryCost(map[from], map[next], Unit.Definition.Profile, out int step) || step > remaining - best)
                        continue;
                    int index = Index(next);
                    if (best + step >= distance[index]) continue;
                    distance[index] = best + step;
                    parent[index] = current;
                }
            }

            // Minimum movement is a whole activation. It never extends a normal route.
            if (Dismounting || history.Count != 0 || Mode != MovementMode.Ground) return;
            for (int direction = 0; direction < 6; direction++)
            {
                var next = Destination.Neighbor((HexDirection)direction);
                if (!map.Contains(next) || !CanStop(next) ||
                    !GroundMovement.TryCost(map[Destination], map[next], Unit.Definition.Profile, out _)) continue;
                int index = Index(next);
                if (distance[index] != int.MaxValue) continue;
                distance[index] = allowance;
                parent[index] = start;
                minimum[index] = true;
            }
        }

        private bool CanTraverse(Hex hex) => !roster.TryGet(hex, out var occupant) || occupant.Team == Unit.Team ||
            occupant.Airborne && occupant.LevelOn(map[hex]) != GroundMovement.Level(map[hex], Unit.Definition.Profile);
        private bool CanStop(Hex hex) => !roster.TryGet(hex, out var occupant) || occupant == Unit;
        private int Index(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return row * map.Width + column;
        }

        private Hex HexAt(int index) => Hex.FromOffset(index % map.Width, index / map.Width);
    }
}
