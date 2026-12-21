using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum AiTerrain { Open, Urban, Bridges }

    public static class AutomatedBattleFactory
    {
        public static AutomatedBattle Create(MapSize size, MissionDefinition mission, SimulationForce allied, SimulationForce enemy,
            uint seed, AiDifficulty alliedDifficulty, AiDifficulty enemyDifficulty, AttackMethod method = AttackMethod.Standard,
            bool ammunition = true, bool pilotAbilities = true, bool battlefieldSupport = true,
            OptionalBattleRules optional = OptionalBattleRules.All, bool environment = true, AiTerrain terrain = AiTerrain.Open,
            Func<UnitState, MovementPersonality> personality = null, int maxRounds = 30,
            MovementAiWeights movement = null, CombatAiWeights combat = null, HeatRiskWeights heat = null,
            CombinedArmsWeights special = null, MissionAiWeights objectives = null, ProceduralBoard generated = null, MapDocument edited = null,
            CampaignWeather? campaignWeather = null, bool fireRules = false)
        {
            IReadOnlyList<MissionSite> sites = null;
            var weather = campaignWeather?.Create(environment, fireRules) ?? new BattlefieldEnvironment(environment);
            int river = (int)size / 2 - 5;
            var map = edited != null ? edited.Create(mission, weather, out sites, optional) :
                generated != null ? generated.Create(mission, weather, out sites, optional) :
                mission == null ? BattlefieldMap.Create(size, hex => Surface(hex, new Tile("clear", 0)), weather) :
                MissionBoard.Create(size, mission, weather, out sites, Surface);
            if (edited == null && generated == null && terrain == AiTerrain.Urban)
            {
                for (int row = 5; row <= 11; row += 3)
                for (int column = 4; column < map.Width - 3; column += 5)
                {
                    var point = Hex.FromOffset(column, row);
                    if (map.BuildingAt(point) != null) continue;
                    map.AddBuilding(new BattlefieldBuilding("Benchmark building", BuildingKind.Medium, 2, new[] { point }));
                }
            }
            if (edited == null && generated == null && terrain == AiTerrain.Bridges)
            {
                for (int row = 4; row <= 12; row += 4)
                {
                    var a = Hex.FromOffset(river, row);
                    var b = Hex.FromOffset(river + 1, row);
                    map.AddBridge(new BattlefieldBridge("Benchmark bridge", 8, 1, new[] { a, b },
                        new BridgeAccess(a, Hex.FromOffset(river - 1, row)), new BridgeAccess(b, Hex.FromOffset(river + 2, row))));
                }
            }
            var roster = new UnitRoster(map);
            var turn = new BattleTurn(roster, seed, sprintingEnabled: true, method: method,
                alternateAmmunition: ammunition, pilotAbilities: pilotAbilities, battlefieldSupport: battlefieldSupport,
                alliedBsp: allied.SupportBudget, enemyBsp: enemy.SupportBudget, optionalRules: optional);
            var groups = new Dictionary<UnitState, MissionGroup>();
            BattleDeployment.Install(turn, allied, enemy, mission, sites, grouped: (unit, group) => groups.Add(unit, group));
            return new AutomatedBattle(turn, seed, alliedDifficulty, enemyDifficulty, maxRounds: maxRounds,
                personality: personality, groups: unit => groups.TryGetValue(unit, out var group) ? group : null,
                movement: movement, combat: combat, heat: heat, special: special, mission: objectives);

            Tile Surface(Hex point, Tile original)
            {
                int column = point.ToOffset().Column;
                return terrain == AiTerrain.Bridges && (column == river || column == river + 1)
                    ? new Tile("water", -2, waterSurface: 0) : original;
            }
        }

        public static AutomatedBattle Fixture(MissionKind kind, Team attacker, uint seed,
            AiDifficulty allied, AiDifficulty enemy, int totalUnits, AiTerrain terrain,
            AttackMethod method = AttackMethod.Standard, int? turnLimit = null)
        {
            int count = kind == MissionKind.IndividualDuel ? 1 : Math.Clamp(totalUnits / 2, 2, 40);
            var settings = MissionTemplates.Create(kind, attacker, ForceScale.Scale1, seed: unchecked((int)seed), turns: turnLimit);
            var force = FixtureForce(count, kind);
            var size = count <= 8 ? MapSize.Small : count <= 24 ? MapSize.Standard : MapSize.Large;
            // Benchmarks use the same scenario rules with disposable mirrored profiles.
            return Create(size, settings, force, force, seed, allied, enemy, method,
                battlefieldSupport: false, optional: OptionalBattleRules.ForcedWithdrawal | OptionalBattleRules.ActiveStealth,
                terrain: terrain);
        }

        private static SimulationForce FixtureForce(int count, MissionKind kind)
        {
            var definitions = new UnitDefinition[count];
            for (int i = 0; i < count; i++)
            {
                int variant = i % 5;
                UnitKind type = variant switch
                {
                    2 => UnitKind.CombatVehicle,
                    4 => UnitKind.BattleArmor,
                    _ => UnitKind.BattleMech
                };
                if (kind is MissionKind.Escort or MissionKind.ConvoyInterception or MissionKind.ObjectiveRaid)
                    type = i % 4 == 3 ? UnitKind.BattleArmor : UnitKind.BattleMech;
                if (kind == MissionKind.AssetCapture && i == count - 1) type = UnitKind.BattleArmor;
                GroundMotive motive = type switch
                {
                    UnitKind.CombatVehicle => GroundMotive.Tracked,
                    UnitKind.BattleArmor => GroundMotive.Foot,
                    _ => GroundMotive.Mech
                };
                var tags = variant switch
                {
                    1 => new[] { new AbilityTag("PRB", "Probe"), new AbilityTag("TAG", "Designator") },
                    2 => new[] { new AbilityTag("IF1", "Indirect fire") },
                    3 => new[] { new AbilityTag("LRM2/2/1", "Missiles"), new AbilityTag("FLK1/1/1", "Flak") },
                    _ => Array.Empty<AbilityTag>()
                };
                var profile = new UnitProfile("AUTO-" + variant, type, true, 20, 4,
                    type == UnitKind.BattleArmor ? 1 : variant == 0 ? 3 : 2, 1,
                    variant == 0 ? "4" : "3", "2", "1", type == UnitKind.BattleMech ? 1 : 0, 5, 4, tags, motive: motive);
                definitions[i] = new UnitDefinition("benchmark-" + i, "Benchmark " + (i + 1),
                    type == UnitKind.BattleArmor ? 8 : type == UnitKind.CombatVehicle ? 10 : 12,
                    profile, jumpMove: variant == 1 ? 12 : 0);
            }
            return new SimulationForce(definitions, commander: 0);
        }
    }
}
