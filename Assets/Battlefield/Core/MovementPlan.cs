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

        public UnitState Unit { get; }
        public MovementMode Mode { get; }
        private bool IsJump => Mode == MovementMode.Jump;
        public Hex Destination => locked[^1];
        public HexDirection ArrivalFacing(IReadOnlyList<Hex> preview = null)
        {
            var route = preview != null && preview.Count > 1 ? preview : lockedView;
            if (route.Count < 2) return Unit.Facing;
            Hex from = route[route.Count - 2], to = route[route.Count - 1];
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

        internal MovementPlan(UnitRoster roster, BattlefieldMap map, UnitState unit, int allowance, MovementMode mode)
        {
            this.roster = roster;
            this.map = map;
            this.allowance = allowance;
            Mode = mode;
            revision = roster.Revision;
            Unit = unit;
            distance = new int[map.Count];
            parent = new int[map.Count];
            visited = new bool[map.Count];
            minimum = new bool[map.Count];
            lockedView = locked.AsReadOnly();
            locked.Add(unit.Position);
            if (!IsJump) Search();
        }

        public bool IsReachable(Hex hex) =>
            Active && map.Contains(hex) && CanStop(hex) && (IsJump ?
                !hex.Equals(Unit.Position) && 2 * Unit.Position.Distance(hex) <= allowance &&
                CombatGeometry.CanJump(map, Unit.Position, hex, allowance) : distance[Index(hex)] != int.MaxValue);

        public bool Preview(Hex destination, List<Hex> output)
        {
            output.Clear();
            if (ChoosingFacing || !IsReachable(destination)) return false;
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
            if (target.Equals(Destination) || !Preview(target, segment)) return false;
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
            if (!Active || ChoosingFacing || (Mode != MovementMode.Ground && locked.Count == 1)) return false;
            ChoosingFacing = true;
            return true;
        }

        public bool Undo()
        {
            if (!Active) return false;
            if (ChoosingFacing)
            {
                ChoosingFacing = false;
                if (AttackTarget == null) return true;
                AttackTarget = null;
            }
            if (history.Count == 0) return false;
            var previous = history.Pop();
            locked.RemoveRange(previous.Count, locked.Count - previous.Count);
            spent = previous.Spent;
            usedMinimum = previous.Minimum;
            if (!IsJump) Search();
            return true;
        }

        public void Cancel() => cancelled = true;

        public PhysicalAttackIntent AttackIntent { get; private set; }
        internal PhysicalAttackIntent CommittedIntent => CommittedMode == Mode && !Destination.Equals(Unit.Position)
            ? AttackIntent : PhysicalAttackIntent.None;

        public UnitState AttackTarget { get; private set; }

        public bool PreviewAttack(UnitState target, out PhysicalAttackPreview best)
        {
            best = default;
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ChoosingFacing ||
                roster.Turn?.CanTargetWithMovement(Unit, target) != true) return false;
            bool found = false;
            for (int side = 0; side < 6; side++)
            {
                var endpoint = target.Position.Neighbor((HexDirection)side);
                if (PreviewAttack(target, endpoint, out var preview) && (!found || preview.Cost < best.Cost))
                {
                    best = preview;
                    found = true;
                }
            }
            return found;
        }

        public bool PreviewAttack(UnitState target, Hex endpoint, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ChoosingFacing ||
                roster.Turn?.CanTargetWithMovement(Unit, target) != true ||
                endpoint.Distance(target.Position) != 1 || endpoint.Equals(Unit.Position) ||
                !IsReachable(endpoint) || (!IsJump && minimum[Index(endpoint)])) return false;

            int cost = IsJump ? 2 * Unit.Position.Distance(endpoint) : distance[Index(endpoint)];
            for (int side = 0; side < 6; side++)
            {
                var facing = (HexDirection)side;
                if (endpoint.Neighbor(facing).Equals(target.Position))
                    return PhysicalCombat.TryPreview(map, Unit, target, AttackIntent, endpoint, facing, cost, out preview);
            }
            return false;
        }

        public bool LockAttack(UnitState target) =>
            PreviewAttack(target, out var preview) && LockAttack(target, preview.Destination);

        public bool LockAttack(UnitState target, Hex endpoint)
        {
            if (AttackTarget != null || !PreviewAttack(target, endpoint, out _) || !LockWaypoint(endpoint)) return false;
            AttackTarget = target;
            return LockDestination();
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
            if (!Active || (ChoosingFacing && AttackTarget == null)) return false;
            if (intent == PhysicalAttackIntent.None && AttackTarget != null)
            {
                AttackTarget = null;
                ChoosingFacing = false;
            }
            if (intent != PhysicalAttackIntent.None &&
                (Unit.Definition.Profile?.Kind != UnitKind.BattleMech || !(intent switch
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
                        !GroundMovement.TryCost(map[from], map[next], out int step) || step > remaining - best)
                        continue;
                    int index = Index(next);
                    if (best + step >= distance[index]) continue;
                    distance[index] = best + step;
                    parent[index] = current;
                }
            }

            // Minimum movement is a whole activation. It never extends a normal route.
            if (history.Count != 0 || Mode != MovementMode.Ground) return;
            for (int direction = 0; direction < 6; direction++)
            {
                var next = Destination.Neighbor((HexDirection)direction);
                if (!map.Contains(next) || !CanStop(next) ||
                    !GroundMovement.TryCost(map[Destination], map[next], out _)) continue;
                int index = Index(next);
                if (distance[index] != int.MaxValue) continue;
                distance[index] = allowance;
                parent[index] = start;
                minimum[index] = true;
            }
        }

        private bool CanTraverse(Hex hex) => !roster.TryGet(hex, out var occupant) || occupant.Team == Unit.Team;
        private bool CanStop(Hex hex) => !roster.TryGet(hex, out var occupant) || occupant == Unit;
        private int Index(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return row * map.Width + column;
        }

        private Hex HexAt(int index) => Hex.FromOffset(index % map.Width, index / map.Width);
    }
}
