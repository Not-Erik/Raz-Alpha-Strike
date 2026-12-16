using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }
    public enum PhysicalAttackIntent { None, Charge, Dfa, Standard, Mel }
    public enum MovementMode { None, Standstill, Ground, Minimum, Immobile, Sprint, Jump }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public int GroundMove { get; }
        public int JumpMove { get; }
        public UnitProfile Profile { get; }

        public UnitDefinition(string id, string displayName, int groundMove = 0, UnitProfile profile = null, int jumpMove = 0)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            if (groundMove < 0) throw new ArgumentOutOfRangeException(nameof(groundMove));
            if (jumpMove < 0) throw new ArgumentOutOfRangeException(nameof(jumpMove));
            GroundMove = groundMove;
            JumpMove = jumpMove;
            Profile = profile;
            Id = id;
            DisplayName = displayName;
        }
    }

    public sealed class UnitState
    {
        public UnitDefinition Definition { get; }
        public Team Team { get; }
        public Hex Position { get; private set; }
        public HexDirection Facing { get; private set; }
        public bool HasActed { get; private set; }
        public UnitReadout Readout { get; }
        public string PilotName { get; }
        public bool IsDestroyed => Definition.Profile != null && Definition.Profile.Structure > 0 && Readout.Structure == 0;
        internal bool CanMove => !IsDestroyed && Definition.GroundMove > 0 && Readout.Heat != HeatStage.Shutdown;
        public MovementMode Movement { get; private set; }
        public PhysicalAttackIntent MovementAttackIntent { get; private set; }

        internal void ResetActivation()
        {
            HasActed = false;
            Movement = MovementMode.None;
            MovementAttackIntent = PhysicalAttackIntent.None;
        }

        internal void ApplyMove(Hex hex, HexDirection facing, MovementMode mode, PhysicalAttackIntent intent = PhysicalAttackIntent.None)
        {
            Position = hex;
            Facing = facing;
            HasActed = true;
            Movement = mode;
            MovementAttackIntent = intent;
        }

        internal UnitState(UnitDefinition definition, Team team, Hex position, HexDirection facing, UnitReadout? snapshot, string pilotName)
        {
            Definition = definition;
            PilotName = pilotName ?? "";
            UnitProfile profile = definition.Profile;
            Readout = profile == null ? default : snapshot.HasValue
                ? new UnitReadout(profile, snapshot.Value.Armor, snapshot.Value.Structure, snapshot.Value.Heat,
                    snapshot.Value.Received(CriticalKind.Engine), snapshot.Value.Received(CriticalKind.FireControl),
                    snapshot.Value.Received(CriticalKind.Movement), snapshot.Value.Received(CriticalKind.Weapon))
                : new UnitReadout(profile, profile.Armor, profile.Structure);
            Team = team;
            Position = position;
            Facing = facing;
        }
    }

    public sealed class UnitRoster
    {
        private readonly BattlefieldMap map;
        private readonly Dictionary<Hex, UnitState> occupancy = new();
        public UnitState Selected { get; private set; }
        internal int Revision { get; private set; }
        private BattleTurn turn;
        internal IEnumerable<UnitState> Units => occupancy.Values;
        internal bool Owns(UnitState unit) => TryGet(unit.Position, out var occupant) && occupant == unit;

        internal void Attach(BattleTurn value)
        {
            if (turn != null) throw new InvalidOperationException("Roster already has a turn manager.");
            turn = value;
            Revision++;
        }

        internal void ResetActivations()
        {
            foreach (var unit in Units) unit.ResetActivation();
            Revision++;
        }

        internal bool Hold(UnitState unit)
        {
            if (!CanPlan(unit) || turn == null) return false;
            unit.ApplyMove(unit.Position, unit.Facing, MovementMode.Standstill);
            Revision++;
            turn.Moved(unit);
            return true;
        }

        public UnitRoster(BattlefieldMap map) => this.map = map ?? throw new ArgumentNullException(nameof(map));

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit, UnitReadout? snapshot = null, string pilotName = null)
        {
            unit = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            unit = new UnitState(definition, team, position, facing, snapshot, pilotName);
            occupancy.Add(position, unit);
            Revision++;
            return true;
        }

        internal BattlefieldMap Map => map;
        internal BattleTurn Turn => turn;

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        public string MovementReason(UnitState unit, MovementMode mode)
        {
            if (!CanPlan(unit)) return "Select an eligible unit on the acting side.";
            switch (mode)
            {
                case MovementMode.Standstill:
                case MovementMode.Ground: return null;
                case MovementMode.Sprint: return turn?.SprintingEnabled == true ? null : "Sprinting is disabled for this battle.";
                case MovementMode.Jump:
                    if (unit.Definition.JumpMove < 2) return "No jump allowance for a full hex.";
                    Tile start = map[unit.Position];
                    return start.TerrainId == "water" && start.Elevation < start.WaterSurface ? "Cannot jump out of depth-1 or deeper water." : null;
                default: return "This movement mode is unavailable.";
            }
        }

        public MovementPlan BeginMovement(UnitState unit, MovementMode mode = MovementMode.Ground)
        {
            if (mode == MovementMode.Standstill || MovementReason(unit, mode) != null) return null;
            int allowance = mode == MovementMode.Jump ? unit.Definition.JumpMove : unit.Definition.GroundMove;
            if (mode == MovementMode.Sprint) allowance += allowance / 2 + allowance % 2;
            return new MovementPlan(this, map, unit, allowance, mode);
        }

        internal bool CanPlan(UnitState unit) => unit != null && Owns(unit) && !unit.HasActed && unit.CanMove &&
            (turn != null ? turn.CanMove(unit) : unit.Team == Team.Allied);

        internal bool Commit(MovementPlan plan, Hex destination, HexDirection facing)
        {
            var unit = plan.Unit;
            if (!CanPlan(unit) || !plan.IsReachable(destination)) return false;
            if (plan.AttackIntent != PhysicalAttackIntent.None &&
                (turn == null || !plan.TryLockedAttack(facing, out var attack) ||
                    !turn.QueueMovementAttack(unit, plan.AttackTarget, attack))) return false;
            occupancy.Remove(unit.Position);
            unit.ApplyMove(destination, facing, plan.CommittedMode, plan.CommittedIntent);
            occupancy.Add(destination, unit);
            Revision++;
            turn?.Moved(unit);
            if (plan.AttackTarget != null) turn.RecordMovementAttack(unit, plan.AttackTarget);
            return true;
        }

        public bool Select(UnitState unit)
        {
            if (unit != null && (!TryGet(unit.Position, out var occupant) || occupant != unit)) return false;
            Selected = unit;
            return true;
        }
    }
}
