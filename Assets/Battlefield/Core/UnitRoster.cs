using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }
    public enum MovementMode { None, Standstill, Ground, Minimum, Immobile }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public int GroundMove { get; }
        public UnitProfile Profile { get; }

        public UnitDefinition(string id, string displayName, int groundMove = 0, UnitProfile profile = null)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            if (groundMove < 0) throw new ArgumentOutOfRangeException(nameof(groundMove));
            GroundMove = groundMove;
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
        internal bool CanMove => Definition.GroundMove > 0 && Readout.Heat != HeatStage.Shutdown;
        public MovementMode Movement { get; private set; }
        internal void ResetActivation()
        {
            HasActed = false;
            Movement = MovementMode.None;
        }

        internal void ApplyMove(Hex hex, HexDirection facing, MovementMode mode)
        {
            Position = hex;
            Facing = facing;
            HasActed = true;
            Movement = mode;
        }

        internal UnitState(UnitDefinition definition, Team team, Hex position, HexDirection facing, UnitReadout? snapshot)
        {
            Definition = definition;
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

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit, UnitReadout? snapshot = null)
        {
            unit = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            unit = new UnitState(definition, team, position, facing, snapshot);
            occupancy.Add(position, unit);
            Revision++;
            return true;
        }

        internal BattlefieldMap Map => map;

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        public MovementPlan BeginMovement(UnitState unit)
        {
            if (!CanPlan(unit)) return null;
            return new MovementPlan(this, map, unit, unit.Definition.GroundMove);
        }

        internal bool CanPlan(UnitState unit) => unit != null && Owns(unit) && !unit.HasActed && unit.CanMove &&
            (turn != null ? turn.CanMove(unit) : unit.Team == Team.Allied);

        internal bool Commit(MovementPlan plan, Hex destination, HexDirection facing)
        {
            var unit = plan.Unit;
            if (!CanPlan(unit) || !plan.IsReachable(destination)) return false;
            occupancy.Remove(unit.Position);
            unit.ApplyMove(destination, facing, plan.CommittedMode);
            occupancy.Add(destination, unit);
            Revision++;
            turn?.Moved(unit);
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
