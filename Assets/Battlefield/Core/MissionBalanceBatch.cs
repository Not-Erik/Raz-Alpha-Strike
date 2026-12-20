using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static class MissionBalanceBatch
    {
        public const int CaseCount = 18 * 3 * 3 * 2;

        public static int Run(string output, uint seed)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            using var setupLog = new StreamWriter(Path.ChangeExtension(output, null) + "_setups.csv");
            using var objectiveLog = new StreamWriter(Path.ChangeExtension(output, null) + "_objectives.csv");
            setupLog.WriteLine("case,seed,mission,attacker,scale,terrain,source,allied_pv,enemy_pv,allied_count,enemy_count,allied_capacity,enemy_capacity,status");
            objectiveLog.WriteLine("case,seed,mission,side,role,objective,current,required,score,status");
            AutomatedBattle battle = null;
            int faults = 0;
            var batch = new AutomatedBatch(CaseCount, index =>
            {
                battle = null;
                battle = Create(index, seed);
                return battle;
            });
            batch.Run(output, (index, result) =>
            {
                var (kind, scale, terrain, attacker, battleSeed) = Case(index, seed);
                var mission = battle?.Turn.Mission;
                if (mission != null)
                    foreach (var objective in mission.FinalObjectives())
                        objectiveLog.WriteLine($"{index},{battleSeed},{kind},{objective.Side},{(objective.Side == attacker ? "Attacker" : "Defender")}," +
                            $"{objective.Id},{objective.Progress},{objective.Required},{objective.Score},{objective.Status}");
                var entries = mission?.Results;
                setupLog.WriteLine($"{index},{battleSeed},{kind},{attacker},{scale},{terrain},{(terrain == AiTerrain.Urban ? "Custom" : "Generated")}," +
                    $"{Pv(Team.Allied)},{Pv(Team.Enemy)},{Count(Team.Allied)},{Count(Team.Enemy)},{Capacity(Team.Allied)},{Capacity(Team.Enemy)}," +
                    $"{result.Status}");
                if (result.Status != AutomatedBattleStatus.Completed || result.RejectedCommands != 0) faults++;
                setupLog.Flush();
                objectiveLog.Flush();

                long Pv(Team team) => entries?.Where(item => item.Unit.Team == team).Sum(item => item.StartingPv) ?? 0;
                int Count(Team team) => entries?.Count(item => item.Unit.Team == team) ?? 0;
                int Capacity(Team team) => entries?.Where(item => item.Unit.Team == team)
                    .Sum(item => ForceScaleDefinition.UnitCapacity(item.Unit.Definition.Profile)) ?? 0;
            });
            return faults;
        }

        private static (MissionKind Kind, ForceScale Scale, AiTerrain Terrain, Team Attacker, uint Seed) Case(int index, uint seed) =>
            (MissionTemplates.All[index / 18], (ForceScale)(1 + index / 6 % 3), (AiTerrain)(index / 2 % 3),
                (Team)(index % 2), unchecked(seed + (uint)(index / 2)));

        internal static AutomatedBattle Create(int index, uint seed)
        {
            var (kind, scale, terrain, attacker, battleSeed) = Case(index, seed);
            var mission = MissionTemplates.Create(kind, attacker, scale, unchecked((int)battleSeed));
            var limits = ForceScaleDefinition.For(scale).Value;
            var offense = Generate(mission, mission.Attacker, limits, unchecked((int)battleSeed));
            var defense = Generate(mission, mission.Defender, limits, unchecked((int)battleSeed + 721));
            var allied = attacker == Team.Allied ? offense : defense;
            var enemy = attacker == Team.Enemy ? offense : defense;
            int mapSeed = unchecked((int)(battleSeed ^ 0x6571CD38u));
            var recipe = terrain switch
            {
                AiTerrain.Open => new MapGenerationSettings(mapSeed, elevation: 25, vegetation: 35, water: 0, roughness: 25, roads: 45, urban: 0),
                AiTerrain.Urban => new MapGenerationSettings(mapSeed, MapBiome.Urban, MapBiome.Industrial,
                    elevation: 30, water: 0, vegetation: 25, roads: 80, urban: 76),
                _ => new MapGenerationSettings(mapSeed, MapBiome.Grassland, MapBiome.Forest,
                    elevation: 40, water: 72, vegetation: 35, roads: 76, urban: 0)
            };
            const OptionalBattleRules rules = OptionalBattleRules.ForcedWithdrawal | OptionalBattleRules.PavedBonus;
            if (!ProceduralMapGenerator.TryGenerate(limits.DefaultMap, recipe, mission, out var board, out var error,
                allied.Units, enemy.Units, allied.Commander, enemy.Commander, rules))
                throw new ArgumentException(error);
            MapDocument edited = null;
            if (terrain == AiTerrain.Urban)
            {
                // Save an urban map independently of its current mission sites, then prepare that custom map again.
                var map = board.Create(null, null, out _, rules);
                edited = MapDocument.Capture(map, board.RoadPorts);
                var rebuilt = edited.Create(mission, null, out var sites, rules);
                string problem = ProceduralMapGenerator.ValidateEditedMap(rebuilt, mission, sites,
                    allied.Units, enemy.Units, allied.Commander, enemy.Commander);
                if (problem != null) throw new ArgumentException(problem);
            }
            return AutomatedBattleFactory.Create(limits.DefaultMap, mission, allied, enemy, battleSeed, AiDifficulty.Normal,
                AiDifficulty.Normal, (AttackMethod)((int)scale - 1), battlefieldSupport: false, optional: rules,
                generated: edited == null ? board : null, edited: edited);
        }

        private static SimulationForce Generate(MissionDefinition mission, Team side, ForceScaleDefinition limits, int seed)
        {
            var pool = new List<ForceRosterGenerator.Entry>();
            var purpose = mission.Purpose(side);
            bool chasing = mission.Kind is MissionKind.Pursuit or MissionKind.Retreat;
            bool pursuer = chasing && side == mission.Attacker;
            bool dueling = mission.Duel;
            bool cargo = mission.Kind is MissionKind.ObjectiveRaid or MissionKind.Escort or MissionKind.ConvoyInterception;
            bool cargoHandler = cargo && side == (mission.Kind == MissionKind.ConvoyInterception ? mission.Defender : mission.Attacker);
            for (int variant = 0; variant < 10; variant++)
            {
                bool infantry = !dueling && !chasing && variant == 9;
                bool vehicle = !dueling && !cargoHandler && variant is 6 or 7;
                int mv = infantry ? 6 : pursuer ? 18 + 2 * (variant % 3) :
                    chasing ? 12 + 2 * (variant % 3) : purpose == ForcePurpose.Raider ? 12 + 2 * (variant % 4) : 10 + 2 * (variant % 4);
                var kind = infantry ? UnitKind.BattleArmor : vehicle ? UnitKind.CombatVehicle : UnitKind.BattleMech;
                var motive = infantry ? GroundMotive.Foot : vehicle ? GroundMotive.Tracked : GroundMotive.Mech;
                var abilities = variant % 3 == 0 ? new[] { new AbilityTag("PRB", "Active probe") } :
                    variant == 7 ? new[] { new AbilityTag("IF1", "Indirect fire") } : Array.Empty<AbilityTag>();
                int pv = infantry ? 10 : 17 + variant % 5 * 2;
                var profile = new UnitProfile($"BAL-{variant}", kind, true, pv, 4, infantry ? 1 : 2, 1,
                    infantry ? "2" : "3", "2", pursuer || variant >= 4 ? "2" : "1", 0,
                    purpose == ForcePurpose.Garrison ? 5 : 4, infantry ? 2 : 4, abilities, motive: motive);
                pool.Add(new ForceRosterGenerator.Entry(new UnitDefinition($"balance-{purpose}-{variant}", $"Balance fixture {variant}",
                    mv, profile, jumpMove: !infantry && !vehicle && (pursuer || variant == 2) ? mv : 0), 1));
            }
            int count = mission.Kind == MissionKind.IndividualDuel ? 1 : limits.CapacityHalfUnits / 2;
            var generated = ForceRosterGenerator.Generate(pool, count, limits.CapacityHalfUnits, limits.TrackPv, 4,
                purpose, ForceExperience.Regular, cargoHandler || dueling ? ForceComposition.BattleMechOnly : ForceComposition.Random,
                pursuer ? ForceDoctrine.Mobile : purpose == ForcePurpose.Garrison ? ForceDoctrine.Defensive : ForceDoctrine.Flexible,
                new Random(seed));
            if (generated == null) throw new InvalidOperationException($"No fixture roster fits {mission.Title} {side}.");
            return new SimulationForce(generated.Units.Select(item => item.Definition).ToArray(), commander: 0);
        }
    }
}
