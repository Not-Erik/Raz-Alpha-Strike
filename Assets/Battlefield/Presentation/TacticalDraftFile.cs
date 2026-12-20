using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal enum TacticalMode { Legacy, Skirmish, Sandbox }

    internal sealed class TacticalDraftFile
    {
        [JsonProperty(Required = Required.Always)] public int Version = 1;
        public TacticalMode Mode;
        public int Year, LayoutSeed, BatchCount;
        public int? Budget, Capacity, Turns;
        public bool Historical, Faction, Pv, CapacityEnforced, Procedural, AlliedAi, EnemyAi;
        public ForceScale Scale;
        public MapSize? Size;
        public MissionKind Mission;
        public Team Attacker;
        public ArmyPlayback Playback;
        public AiDifficulty AlliedDifficulty, EnemyDifficulty;
        public uint BattleSeed;
        public ArmyFile[] Forces;
        public JObject Map;
        public Recipe MapRecipe;
        public Dictionary<string, int> VictoryPoints;
        public AttackMethod? Attack;
        public bool? Ammo, Pilots, Support, Environment, Fire;
        public OptionalBattleRules? Options;

        internal MapDocument GetMap() => Map == null ? null : JsonUtility.FromJson<MapDocument>(Map.ToString(Formatting.None));

        internal static TacticalDraftFile Read(string path, TacticalMode mode, MapLibrary maps)
        {
            if (new FileInfo(path).Length > ScenarioLibrary.Limit) throw new InvalidDataException("Battle setup exceeds 4 MiB.");
            var file = JsonConvert.DeserializeObject<TacticalDraftFile>(File.ReadAllText(path), ScenarioFile.Format);
            if (file == null || file.Version != 1 || file.Mode != mode || file.Forces?.Length != 2 ||
                file.MapRecipe == null || file.Year is < 1 or > 9999 || file.Budget < 0 ||
                file.Capacity is < 0 or > ArmyDraft.MaxUnits * 2 || file.Turns is < 1 or > 50 ||
                file.Options is { } options && (options & ~OptionalBattleRules.All) != 0 ||
                (mode == TacticalMode.Skirmish && file.Scale == ForceScale.Custom) ||
                (mode == TacticalMode.Sandbox && file.Scale != ForceScale.Custom))
                throw new InvalidDataException("Invalid or unsupported battle setup.");
            foreach (var army in file.Forces)
                (army ?? throw new InvalidDataException("Missing force in battle setup.")).Validate();
            if (file.Map != null) (maps ?? throw new InvalidDataException("The map library is unavailable.")).Check(file.GetMap());
            return file;
        }

        internal void Write(string path)
        {
            var bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(this, Formatting.Indented, ScenarioFile.Format) + "\n");
            if (bytes.Length > ScenarioLibrary.Limit) throw new InvalidDataException("Battle setup exceeds 4 MiB.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ArmyLibrary.WriteAtomic(path, bytes, File.Exists(path));
        }

        internal sealed class Recipe
        {
            public int Seed, Elevation, Vegetation, Water, Roughness, Roads, Urban, Clustering;
            public MapBiome Biome;
            public MapBiome? Transition;

            internal static Recipe Capture(MapGenerationSettings value) => new()
            {
                Seed = value.Seed, Biome = value.Biome, Transition = value.Transition,
                Elevation = value.Elevation, Vegetation = value.Vegetation, Water = value.Water, Roughness = value.Roughness,
                Roads = value.Roads, Urban = value.Urban, Clustering = value.Clustering
            };

            internal MapGenerationSettings Create() => new(Seed, Biome, Transition, Elevation, Vegetation, Water, Roughness, Roads, Urban, Clustering);
        }
    }
}
