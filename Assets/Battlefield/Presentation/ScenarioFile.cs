using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class ScenarioFile
    {
        internal static readonly JsonSerializerSettings Format = new()
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            MissingMemberHandling = MissingMemberHandling.Error,
            Converters = { new StringEnumConverter { AllowIntegerValues = false } },
            MaxDepth = 32
        };

        public int Version = 1;
        [JsonProperty(Required = Required.Always)] public Guid Id = Guid.NewGuid();
        [JsonProperty(Required = Required.Always)] public Guid MapId = Guid.NewGuid();
        public string Name = "Untitled scenario", MapSource = "Existing";
        [JsonProperty(Required = Required.Always)] public JObject Map;
        public MissionKind Template;
        public Team Attacker;
        public ForceScale Scale;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public TacticalMode TacticalMode;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? SandboxSharedPv, SandboxSharedCapacity;
        public int Year = 3061, Turns, LayoutSeed = 1;
        public uint BattleSeed = 1;
        public bool Historical = true, Ammunition = true, PilotAbilities = true, BattlefieldSupport = true, Environment = true, Fire = true;
        public AttackMethod AttackMethod;
        public OptionalBattleRules Rules = OptionalBattleRules.All;
        public bool AlliedAi, EnemyAi;
        public AiDifficulty AlliedDifficulty = AiDifficulty.Normal, EnemyDifficulty = AiDifficulty.Normal;
        public ScenarioVictory Victory;
        public HomeEdge? AlliedHome, EnemyHome;
        public ArmyFile[] Forces = new ArmyFile[2];
        public List<ScenarioUnitFile> Units = new();
        public List<ScenarioZoneFile> Zones = new();
        public List<ScenarioSiteFile> Sites;
        public List<ScenarioObjectiveFile> Objectives;

        internal void SetMap(MapDocument document, string source = null)
        {
            if (source != null)
            {
                MapSource = source;
                MapId = Guid.TryParseExact(document.id, "N", out var identity) && identity != Guid.Empty ? identity : Guid.NewGuid();
            }
            Map = JObject.Parse(JsonUtility.ToJson(document));
        }

        internal MapDocument GetMap() => JsonUtility.FromJson<MapDocument>(Map.ToString(Formatting.None));
        internal ScenarioFile Copy() => JsonConvert.DeserializeObject<ScenarioFile>(Encode(), Format);
        internal string Encode() => JsonConvert.SerializeObject(this, Formatting.Indented, Format);

        internal MissionDefinition Definition(MapDocument map)
        {
            var template = MissionTemplates.Create(Template, Attacker, Scale, LayoutSeed, Turns == 0 ? null : Turns);
            var orders = Objectives?.Select(row => row.Create())?.ToArray();
            var starts = new List<(Team, int, ScenarioUnitStart)>();
            var pilots = new List<(Team, int, Guid)>();
            for (int side = 0; side < 2; side++)
            {
                var lookup = Forces[side]?.Units ?? Array.Empty<ArmyFileUnit>();
                for (int i = 0; i < lookup.Length; i++)
                {
                    var unit = Units.Find(row => row.Id == lookup[i].Id);
                    if (unit != null) starts.Add(((Team)side, i, unit.Create(map)));
                    pilots.Add(((Team)side, i, lookup[i].Pilot.Id));
                }
            }
            var layout = new ScenarioLayout(Zones.Select(row => row.Create(map)), starts, Victory, orders != null,
                Sites?.Select(row => row.Create(map)), AlliedHome, EnemyHome, pilots);
            return new MissionDefinition(Template, Attacker, Scale, template.TurnLimit,
                orders ?? template.Objectives, LayoutSeed, layout, Name);
        }

        internal void Validate(MapLibrary maps)
        {
            if (Version != 1 || Id == Guid.Empty || MapId == Guid.Empty || Map == null || MapSource is not ("Existing" or "Custom" or "Generated") ||
                Year is < 1 or > 9999 || Turns is < 0 or > 50 || (Rules & ~OptionalBattleRules.All) != 0 ||
                TacticalMode == TacticalMode.Skirmish || TacticalMode == TacticalMode.Sandbox && Scale != ForceScale.Custom ||
                SandboxSharedPv < 0 || SandboxSharedCapacity is < 0 or > ArmyDraft.MaxUnits * 2 ||
                Forces?.Length != 2 || Units == null || Zones == null || Units.Count > 384 || Zones.Count > 64 ||
                Sites?.Count > 64 || Objectives?.Count > 100)
                throw new InvalidDataException("Invalid or unsupported scenario document.");
            ArmyFile.CheckedSaveName(Name);
            var document = GetMap();
            maps.Check(document);
            var forceIds = new HashSet<Guid>();
            foreach (var force in Forces)
            {
                if (force == null) continue;
                force.Validate();
                if (force.Units.Any(unit => !forceIds.Add(unit.Id)))
                    throw new InvalidDataException("Scenario unit identities must be unique across both forces.");
            }
            var rowIds = new HashSet<Guid>();
            if (Units.Any(unit => unit == null || !forceIds.Contains(unit.Id) || !rowIds.Add(unit.Id)))
                throw new InvalidDataException("A deployment record is duplicated or refers to a missing force slot.");
            if (Zones.Any(zone => zone?.Cells == null || zone.Cells.Count == 0 || zone.Cells.Count > document.cells.Length ||
                zone.Cells.Any(cell => (uint)cell >= document.cells.Length)) ||
                Sites?.Any(site => site == null || (uint)site.Cell >= document.cells.Length) == true ||
                Units.Any(unit => unit.Cell is int cell && (uint)cell >= document.cells.Length) ||
                Objectives?.Any(objective => objective == null) == true)
                throw new InvalidDataException("A scenario marker is missing or outside the board.");
            // Incomplete objectives may be saved as drafts. Playtest runs the complete compatibility checks.
            foreach (var unit in Units) unit.Create(document);
            foreach (var zone in Zones) zone.Create(document);
            if (Sites != null) foreach (var site in Sites) site.Create(document);
            if (Objectives != null) foreach (var objective in Objectives) objective.Create();
        }
    }

    internal sealed class ScenarioUnitFile
    {
        public Guid Id;
        public int? Cell, Turn;
        public HexDirection? Facing;
        public int ArmorDamage, StructureDamage;
        public HeatStage Heat;

        internal ScenarioUnitStart Create(MapDocument map) => new(Cell is int cell ? map.HexAt(cell) : null, Facing, Turn,
            ArmorDamage, StructureDamage, Heat);
    }

    internal sealed class ScenarioZoneFile
    {
        public Team Side;
        public ScenarioZoneKind Kind;
        public int First, Last;
        public List<int> Cells = new();
        internal ScenarioZone Create(MapDocument map) => new(Side, Kind, First, Last, Cells.Select(map.HexAt));
    }

    internal sealed class ScenarioSiteFile
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "Objective site";
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string CatalogId;
        public int Cell, Height, Construction = 6, Cargo;
        public bool Hidden;
        internal ScenarioSite Create(MapDocument map) => new(Id, Name, map.HexAt(Cell), Height, Construction, Cargo, Hidden);
    }

    internal sealed class ScenarioObjectiveFile
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "New objective", Site, Dependency, Alternative, RaceGroup;
        public Team Side;
        public ObjectiveKind Kind = ObjectiveKind.Reach;
        public ObjectiveMeasure Measure;
        public MissionRace Race;
        public UnitKind? UnitType;
        public Guid[] EligiblePilots = Array.Empty<Guid>();
        public int Required = 1, Vp = 50, First = 1, Deadline, Consecutive = 1, Radius;
        public bool Hidden, Repeatable, AtDeadline;

        internal MissionObjective Create() => new(Id, Name, Side, Kind, Required, Vp, Measure, First, Deadline,
            Consecutive, Hidden, Repeatable, Site, Radius, Dependency, Race, RaceGroup, UnitType, AtDeadline, Alternative, EligiblePilots);

        internal static ScenarioObjectiveFile From(MissionObjective item) => new()
        {
            Id = item.Id, Name = item.Name, Site = item.Site, Dependency = item.Dependency, Alternative = item.Alternative,
            RaceGroup = item.RaceGroup, Side = item.Side, Kind = item.Kind, Measure = item.Measure, Race = item.Race, UnitType = item.UnitType,
            Required = item.Required, Vp = item.Vp, First = item.FirstTurn, Deadline = item.Deadline, Consecutive = item.ConsecutiveTurns,
            Radius = item.Radius, Hidden = item.Hidden, Repeatable = item.Repeatable, AtDeadline = item.AtDeadline,
            EligiblePilots = item.EligiblePilots.ToArray()
        };
    }
}
