using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum ScenarioZoneKind { Deployment, Reinforcement, Extraction }
    public enum ScenarioVictory { Template, Objectives, Points, Elimination }

    public sealed class ScenarioSite
    {
        public string Id { get; }
        public string Name { get; }
        public Hex Hex { get; }
        public int Height { get; }
        public int Construction { get; }
        public int Cargo { get; }
        public bool Hidden { get; }

        public ScenarioSite(string id, string name, Hex hex, int height, int construction, int cargo, bool hidden)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || height is < 0 or > 8 ||
                construction is < 0 or > 100 || height > 0 && construction == 0 || cargo is < 0 or > 20)
                throw new ArgumentException("Invalid scenario objective site.");
            Id = id; Name = name; Hex = hex; Height = height; Construction = construction; Cargo = cargo; Hidden = hidden;
        }
    }

    public sealed class ScenarioZone
    {
        public Team Side { get; }
        public ScenarioZoneKind Kind { get; }
        public int FirstTurn { get; }
        public int LastTurn { get; }
        public IReadOnlyList<Hex> Cells { get; }

        public ScenarioZone(Team side, ScenarioZoneKind kind, int firstTurn, int lastTurn, IEnumerable<Hex> cells)
        {
            if (!Enum.IsDefined(typeof(Team), side) || !Enum.IsDefined(typeof(ScenarioZoneKind), kind) ||
                firstTurn < 0 || lastTurn > 50 || lastTurn < firstTurn ||
                kind == ScenarioZoneKind.Deployment && firstTurn != 0 ||
                kind != ScenarioZoneKind.Deployment && firstTurn == 0)
                throw new ArgumentException("Invalid scenario zone or turn window.");
            Side = side; Kind = kind; FirstTurn = firstTurn; LastTurn = lastTurn;
            Cells = Array.AsReadOnly(cells.Distinct().ToArray());
        }
    }

    public readonly struct ScenarioUnitStart
    {
        public readonly Hex? Position;
        public readonly HexDirection? Facing;
        public readonly int? Turn;
        public readonly int ArmorDamage, StructureDamage;
        public readonly HeatStage Heat;
        [CheckpointOptional] public readonly bool FreeEntry;

        public ScenarioUnitStart(Hex? position = null, HexDirection? facing = null, int? turn = null,
            int armorDamage = 0, int structureDamage = 0, HeatStage heat = HeatStage.Cool, bool freeEntry = false)
        {
            if (facing.HasValue && (uint)facing.Value >= 6 || turn is < 0 or > 50 ||
                armorDamage < 0 || structureDamage < 0 || (uint)heat > 4)
                throw new ArgumentException("Invalid starting position, facing, turn, damage or heat.");
            Position = position; Facing = facing; Turn = turn; ArmorDamage = armorDamage;
            StructureDamage = structureDamage; Heat = heat; FreeEntry = freeEntry;
        }

        public UnitReadout? Readout(UnitDefinition unit)
        {
            if (ArmorDamage == 0 && StructureDamage == 0 && Heat == HeatStage.Cool) return null;
            var profile = unit.Profile;
            if (ArmorDamage > profile.Armor || StructureDamage >= profile.Structure || Heat != HeatStage.Cool && !profile.TracksHeat)
                throw new ArgumentException($"{unit.DisplayName} cannot start with the specified damage or heat.");
            return new UnitReadout(profile, profile.Armor - ArmorDamage, profile.Structure - StructureDamage, Heat);
        }
    }

    public sealed class ScenarioLayout
    {
        private readonly Dictionary<(Team Side, int Slot), ScenarioUnitStart> units;
        private readonly Dictionary<(Team Side, int Slot), Guid> pilots;
        public IReadOnlyList<ScenarioZone> Zones { get; }
        public IReadOnlyList<ScenarioSite> Sites { get; }
        public ScenarioVictory Victory { get; }
        public bool CustomObjectives { get; }
        public HomeEdge? AlliedHome { get; }
        public HomeEdge? EnemyHome { get; }

        public ScenarioLayout(IEnumerable<ScenarioZone> zones, IEnumerable<(Team Side, int Slot, ScenarioUnitStart Start)> units,
            ScenarioVictory victory, bool customObjectives, IEnumerable<ScenarioSite> sites = null,
            HomeEdge? alliedHome = null, HomeEdge? enemyHome = null,
            IEnumerable<(Team Side, int Slot, Guid Id)> pilots = null)
        {
            if (!Enum.IsDefined(typeof(ScenarioVictory), victory)) throw new ArgumentException("Invalid victory condition.");
            Zones = Array.AsReadOnly(zones.ToArray());
            Sites = sites == null ? null : Array.AsReadOnly(sites.ToArray());
            this.units = units.ToDictionary(item => (item.Side, item.Slot), item => item.Start);
            this.pilots = (pilots ?? Array.Empty<(Team Side, int Slot, Guid Id)>()).ToDictionary(item => (item.Side, item.Slot), item => item.Id);
            Victory = victory;
            CustomObjectives = customObjectives;
            AlliedHome = alliedHome;
            EnemyHome = enemyHome;
        }

        public ScenarioUnitStart Start(Team side, int slot) => units.GetValueOrDefault((side, slot));
        internal Guid? Pilot(Team side, int slot) => pilots.TryGetValue((side, slot), out var id) ? id : null;

        internal MissionDeployment Deployment(ScenarioUnitStart setup, MissionDeployment template)
        {
            if (!setup.Turn.HasValue) return template;
            return new MissionDeployment(template.Edge, setup.Turn.Value, template.ZoneDepth,
                standstill: template.Standstill && setup.Turn.Value == template.Turn,
                startingForce: template.StartingForce && setup.Turn.Value == template.Turn);
        }

        internal IEnumerable<Hex> Candidates(Team side, MissionDeployment plan, ScenarioUnitStart start, IEnumerable<Hex> fallback)
        {
            if (start.Position is { } hex) return new[] { hex };
            var zones = Zones.Where(zone => zone.Side == side &&
                zone.Kind == (plan.Turn <= 1 && plan.StartingForce ? ScenarioZoneKind.Deployment : ScenarioZoneKind.Reinforcement)).ToArray();
            var reserved = units.Values.Where(item => item.Position.HasValue).Select(item => item.Position.Value).ToHashSet();
            var options = zones.Length == 0 ? fallback :
                zones.Where(zone => zone.Kind == ScenarioZoneKind.Deployment || plan.Turn >= zone.FirstTurn && plan.Turn <= zone.LastTurn)
                    .SelectMany(zone => zone.Cells).Distinct();
            return options.Where(point => !reserved.Contains(point));
        }

        internal bool HasExtractions(Team side) => Zones.Any(zone => zone.Side == side && zone.Kind == ScenarioZoneKind.Extraction);

        internal IEnumerable<Hex> Exits(Team side, int first, int last) => Zones
            .Where(zone => zone.Side == side && zone.Kind == ScenarioZoneKind.Extraction &&
                zone.FirstTurn <= last && zone.LastTurn >= first).SelectMany(zone => zone.Cells).Distinct();
    }
}
