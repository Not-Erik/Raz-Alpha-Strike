using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public int GroundMove { get; }

        public UnitDefinition(string id, string displayName, int groundMove = 0)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            if (groundMove < 0) throw new ArgumentOutOfRangeException(nameof(groundMove));
            GroundMove = groundMove;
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

        internal void ApplyMove(Hex hex, HexDirection facing)
        {
            Position = hex;
            Facing = facing;
            HasActed = true;
        }

        internal UnitState(UnitDefinition definition, Team team, Hex position, HexDirection facing)
        {
            Definition = definition;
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

        public UnitRoster(BattlefieldMap map) => this.map = map ?? throw new ArgumentNullException(nameof(map));

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit)
        {
            unit = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            unit = new UnitState(definition, team, position, facing);
            occupancy.Add(position, unit);
            Revision++;
            return true;
        }

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        public MovementPlan BeginMovement(UnitState unit)
        {
            if (unit == null || unit.Team != Team.Allied || unit.HasActed || unit.Definition.GroundMove == 0 ||
                !TryGet(unit.Position, out var occupant) || occupant != unit) return null;
            return new MovementPlan(this, map, unit, unit.Definition.GroundMove);
        }

        internal bool Commit(MovementPlan plan, Hex destination, HexDirection facing)
        {
            var unit = plan.Unit;
            if (unit.HasActed || !plan.IsReachable(destination)) return false;
            occupancy.Remove(unit.Position);
            unit.ApplyMove(destination, facing);
            occupancy.Add(destination, unit);
            Revision++;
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
