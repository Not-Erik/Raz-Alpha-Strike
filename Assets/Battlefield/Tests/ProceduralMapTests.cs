using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class ProceduralMapTests
    {
        private static readonly HashSet<string> Catalog = new(StringComparer.Ordinal)
        {
            "clear", "woods", "rough", "paved", "water", "ice", "rubble", "planted-fields", "ultra-rubble",
            "light-woods", "heavy-woods", "ultra-woods", "light-jungle", "heavy-jungle", "ultra-jungle", "thin-ice",
            "snow", "mud", "swamp", "quicksand", "tundra", "sand", "magma-crust", "magma-liquid", "ultra-rough",
            "gravel", "rails", "crater"
        };

        [TestCase(MapSize.Small)]
        [TestCase(MapSize.Standard)]
        [TestCase(MapSize.Large)]
        public void SameRecipeRebuildsTheSameFreshMap(MapSize size)
        {
            var settings = new MapGenerationSettings(-248231, MapBiome.Mountain, MapBiome.Forest, water: 80);
            var first = Make(size, settings);
            var second = Make(size, settings);
            var other = Make(size, new MapGenerationSettings(93811, MapBiome.Mountain, MapBiome.Forest, water: 80));
            Assert.That(Signature(first), Is.EqualTo(Signature(second)));
            Assert.That(Signature(first), Is.Not.EqualTo(Signature(other)));
            var map = first.Create(null, null, out _);
            var fresh = first.Create(null, null, out _);
            Assert.That(map.Count, Is.EqualTo((int)size * 17));
            Assert.That(map.Bridges, Has.Count.EqualTo(1));
            Assert.That(map.Bridges[0], Is.Not.SameAs(fresh.Bridges[0]));
            Assert.That(map.Buildings, Is.Not.Empty);
            Assert.That(map.Buildings[0], Is.Not.SameAs(fresh.Buildings[0]));
            CheckInfrastructure(first, map);
        }

        [Test]
        public void EveryExistingTerrainCanBeGeneratedWithExistingMovementAndDepthData()
        {
            var generated = new HashSet<string>();
            foreach (MapBiome biome in Enum.GetValues(typeof(MapBiome)))
            for (int seed = 0; seed < 7; seed++)
            {
                var board = Make(MapSize.Standard, new MapGenerationSettings(seed * 163, biome,
                    elevation: 90, vegetation: 100, water: 80, roughness: 100, roads: 0, urban: 0));
                var map = board.Create(null, null, out _);
                foreach (var hex in Hexes(map))
                {
                    var tile = map[hex];
                    generated.Add(tile.TerrainId);
                    Assert.That(Catalog, Does.Contain(tile.TerrainId));
                    if (tile.TerrainId == "water")
                    {
                        Assert.That(tile.WaterDepth, Is.Positive);
                        Assert.That(tile.SurfaceElevation, Is.Zero);
                    }
                }
            }
            Assert.That(Catalog.Except(generated).ToArray(), Is.Empty);
        }

        [TestCase(MapSize.Small)]
        [TestCase(MapSize.Standard)]
        [TestCase(MapSize.Large)]
        public void EveryMissionAcceptsGeneratedLayoutsInBothRoles(MapSize size)
        {
            foreach (var missionType in MissionTemplates.All)
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            {
                var mission = MissionTemplates.Create(missionType, side, ForceScale.Scale1, seed: 182);
                var settings = new MapGenerationSettings(5557 + (int)missionType * 1103, MapBiome.Grassland, MapBiome.Forest, water: 63);
                var force = Force(missionType == MissionKind.IndividualDuel ? 1 : 3);
                Assert.That(ProceduralMapGenerator.TryGenerate(size, settings, mission, out var board, out string issue, force, force),
                    Is.True, $"{size} {missionType} {side}: {issue}");
                var map = board.Create(mission, null, out var sites);
                var roster = new UnitRoster(map);
                var turn = new BattleTurn(roster, 1u, battlefieldSupport: false);
                BattleDeployment.Install(turn, new SimulationForce(force), new SimulationForce(force), mission, sites, reserveSupport: false);
                Assert.That(turn.Mission.Definition, Is.SameAs(mission));
                Assert.That(turn.RollInitiative(), Is.True);
                MissionBoard.Create(size, mission, null, out var expected);
                Assert.That(sites.Select(site => (site.Id, site.Hex, site.Hidden)),
                    Is.EqualTo(expected.Select(site => (site.Id, site.Hex, site.Hidden))));
                CheckInfrastructure(board, map);
            }
        }

        [Test]
        public void GeneratedCrossingIsUsableBothWaysByTheExistingMovementPlanner()
        {
            var board = Make(MapSize.Standard, new MapGenerationSettings(84192, MapBiome.Urban, MapBiome.Industrial,
                water: 85, roads: 85));
            for (int side = 0; side < 2; side++)
            {
                var map = board.Create(null, null, out _);
                var bridge = map.Bridges.Single();
                var roster = new UnitRoster(map);
                var definition = new UnitDefinition("crossing", "Crossing vehicle", 16, Force(2)[1].Profile);
                Assert.That(roster.TryPlace(definition, Team.Allied, bridge.Accesses[side].Approach,
                    HexDirection.North, out var unit), Is.True);
                var plan = roster.BeginMovement(unit);
                Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Deck), Is.True);
                var deck = bridge.Accesses[1 - side].Deck;
                Assert.That(plan.LockWaypoint(deck), Is.True);
                Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
                Assert.That(unit.OnBridgeDeck, Is.True);
                Assert.That(unit.LevelOn(map[deck]), Is.EqualTo(bridge.DeckLevel));
            }
        }

        [Test]
        public void ZeroDensitiesAndInvalidDeploymentRequestsAreHandledExplicitly()
        {
            var recipe = new MapGenerationSettings(int.MaxValue, elevation: 0, vegetation: 0, water: 0, roughness: 0, roads: 0, urban: 0);
            var board = Make(MapSize.Small, recipe);
            var map = board.Create(null, null, out _);
            Assert.That(board.RoadPorts, Is.Empty);
            Assert.That(map.Bridges, Is.Empty);
            Assert.That(map.Buildings, Is.Empty);
            Assert.That(Hexes(map).Select(point => map[point].Elevation).Distinct(), Is.EqualTo(new[] { 1 }));
            var force = Force(65);
            Assert.That(ProceduralMapGenerator.TryGenerate(MapSize.Small, recipe, null, out _, out string blocked, force, force), Is.False);
            Assert.That(blocked, Does.Contain("deployment capacity"));
        }

        internal static UnitDefinition[] Force(int count) => Enumerable.Range(0, count).Select(index =>
        {
            var kind = index % 3 == 1 ? UnitKind.CombatVehicle : index % 3 == 2 ? UnitKind.BattleArmor : UnitKind.BattleMech;
            var movement = kind == UnitKind.CombatVehicle ? GroundMotive.Wheeled :
                kind == UnitKind.BattleArmor ? GroundMotive.Foot : GroundMotive.Mech;
            return new UnitDefinition("GEN-" + index, "Generated fixture " + index, 8,
                new UnitProfile("G-" + index, kind, true, 16, 4, 2, 1, "2", "2", "1", 0, 4, 3, motive: movement));
        }).ToArray();

        private static ProceduralBoard Make(MapSize size, MapGenerationSettings recipe)
        {
            Assert.That(ProceduralMapGenerator.TryGenerate(size, recipe, null, out var board, out string issue), Is.True, issue);
            return board;
        }

        private static IEnumerable<Hex> Hexes(BattlefieldMap map) =>
            Enumerable.Range(0, map.Height).SelectMany(row => Enumerable.Range(0, map.Width).Select(column => Hex.FromOffset(column, row)));

        private static string Signature(ProceduralBoard board)
        {
            var map = board.Create(null, null, out _);
            return string.Join("|", Hexes(map).Select(hex =>
            {
                var tile = map[hex];
                return $"{tile.TerrainId},{tile.Elevation},{tile.WaterDepth},{tile.BuildingHeight}," +
                    $"{(board.RoadPorts.TryGetValue(hex, out int bits) ? bits : 0)},{map.BridgeAt(hex)?.DeckLevel}";
            }));
        }

        private static void CheckInfrastructure(ProceduralBoard board, BattlefieldMap map)
        {
            foreach (var (hex, mask) in board.RoadPorts)
            {
                Assert.That(mask, Is.InRange(1, 63));
                for (int side = 0; side < 6; side++)
                    if ((mask & (1 << side)) != 0)
                    {
                        var other = hex.Neighbor((HexDirection)side);
                        Assert.That(board.RoadPorts.TryGetValue(other, out var ports), Is.True);
                        Assert.That(ports & (1 << ((side + 3) % 6)), Is.Not.Zero);
                    }
            }
            foreach (var bridge in map.Bridges)
            {
                Assert.That(bridge.Accesses, Has.Count.EqualTo(2));
                foreach (var cell in bridge.Footprint)
                {
                    Assert.That(map[cell].WaterDepth, Is.Positive);
                    Assert.That(bridge.DeckLevel, Is.GreaterThan(map[cell].SurfaceElevation));
                    int ports = board.RoadPorts[cell];
                    Assert.That(ports, Is.EqualTo(9).Or.EqualTo(18).Or.EqualTo(36));
                }
                foreach (var access in bridge.Accesses)
                {
                    Assert.That(map[access.Approach].TerrainId, Is.EqualTo("paved"));
                    Assert.That(Math.Abs(bridge.DeckLevel - map[access.Approach].Elevation), Is.LessThanOrEqualTo(1));
                    int ports = board.RoadPorts[access.Approach];
                    Assert.That(ports, Is.EqualTo(9).Or.EqualTo(18).Or.EqualTo(36));
                }
            }
            foreach (var building in map.Buildings)
            {
                Assert.That(building.Footprint.Select(cell => map[cell].Elevation).Distinct().Count(), Is.EqualTo(1));
                Assert.That(building.Footprint.All(cell => map[cell].TerrainId != "water" && !board.RoadPorts.ContainsKey(cell)), Is.True);
            }
        }
    }
}
