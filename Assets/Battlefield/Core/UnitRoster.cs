using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }

        public UnitDefinition(string id, string displayName)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            Id = id;
            DisplayName = displayName;
        }
    }

    public sealed class UnitState
    {
        public UnitDefinition Definition { get; }
        public Team Team { get; }
        public Hex Position { get; }
        public HexDirection Facing { get; }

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

        public UnitRoster(BattlefieldMap map) => this.map = map ?? throw new ArgumentNullException(nameof(map));

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit)
        {
            unit = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            unit = new UnitState(definition, team, position, facing);
            occupancy.Add(position, unit);
            return true;
        }

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        public bool Select(UnitState unit)
        {
            if (unit != null && (!TryGet(unit.Position, out var occupant) || occupant != unit)) return false;
            Selected = unit;
            return true;
        }
    }
}
