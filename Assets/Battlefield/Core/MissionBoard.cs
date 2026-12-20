using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static class MissionBoard
    {
        public static BattlefieldMap Create(MapSize size, MissionDefinition mission, BattlefieldEnvironment environment,
            out IReadOnlyList<MissionSite> sites, Func<Hex, Tile, Tile> surface = null, OptionalBattleRules optional = OptionalBattleRules.All)
        {
            int width = (int)size;
            int cx = width / 2, cy = 8;
            int seed = mission.Seed;
            var map = BattlefieldMap.Create(size, hex =>
            {
                var (column, row) = hex.ToOffset();
                // Open approaches and edge exits remain available to every supported ground motive.
                bool lane = Math.Abs(row - cy) <= 2 || Math.Abs(column - cx) <= 3 ||
                    row < 3 || row > 13 || column < 3 || column >= width - 3;
                uint mix = unchecked((uint)(column * 73856093 ^ row * 19349663 ^ seed * 83492791));
                var tile = new Tile(lane ? "clear" : mix % 9 == 0 ? "woods" : mix % 11 == 0 ? "rough" : "clear", 0);
                return surface?.Invoke(hex, tile) ?? tile;
            }, environment);
            map.OptionalRules = optional;
            sites = PlaceSites(map, mission);
            return map;
        }

        internal static IReadOnlyList<MissionSite> PlaceSites(BattlefieldMap map, MissionDefinition mission)
        {
            if (mission.Layout?.Sites is { } authored)
                return PlaceAuthoredSites(map, authored);
            int cx = map.Width / 2, cy = map.Height / 2;
            int seed = mission.Seed;
            var placed = new List<MissionSite>();
            switch (mission.Kind)
            {
                case MissionKind.ObjectiveRaid:
                    Structure("cache-a", "Supply site A", cx - 2, cy - 2, cargo: true, count: 2);
                    Structure("cache-b", "Supply site B", cx + 2, cy + 2, cargo: true, count: 2);
                    break;
                case MissionKind.Strike:
                    int headquarters = (int)((uint)seed % 3);
                    for (int i = 0; i < 3; i++)
                        Structure(i == headquarters ? "hq" : "facility-" + i, "Facility " + (i + 1),
                            cx - 3 + i * 3, cy + (i == 1 ? -2 : 1), hidden: i == headquarters);
                    break;
                case MissionKind.Flank:
                    Structure("outpost-a", "Holdfast A", cx - 2, cy + 3);
                    Structure("outpost-b", "Holdfast B", cx + 2, cy + 3);
                    break;
                case MissionKind.Escort:
                case MissionKind.ConvoyInterception:
                    GroundSite("depot", "Component depot", cargo: true);
                    break;
                case MissionKind.FacilityProtection:
                    Structure("asset", "Protected facility", cx, cy);
                    break;
                case MissionKind.AssetCapture:
                    GroundSite("asset", "Capture site", cargo: false);
                    break;
            }
            return placed.AsReadOnly();

            void GroundSite(string id, string name, bool cargo)
            {
                var hex = FindSite(name, cx, cy, false);
                placed.Add(new MissionSite(id, name, hex, cargo: cargo));
            }

            void Structure(string id, string name, int column, int row, bool hidden = false, bool cargo = false, int count = 1)
            {
                var hex = FindSite(name, column, row, true);
                var building = map.BuildingAt(hex);
                if (building == null)
                {
                    building = new BattlefieldBuilding(name, BuildingKind.Medium, 2, new[] { hex }, construction: 6);
                    map.AddBuilding(building);
                }
                placed.Add(new MissionSite(id, name, hex, building, hidden, cargo, count));
            }

            Hex FindSite(string name, int column, int row, bool structure)
            {
                var anchor = Hex.FromOffset(column, row);
                int radius = mission.Kind == MissionKind.ObjectiveRaid && mission.Scale is ForceScale.Scale2 or ForceScale.Scale3 ? 6 : 4;
                var center = Hex.FromOffset(cx, cy);
                var alternatives = Enumerable.Range(0, map.Count).Select(i => Hex.FromOffset(i % map.Width, i / map.Width))
                    .Where(hex => hex.Distance(center) <= radius && !placed.Any(site => site.Hex.Equals(hex)))
                    .OrderBy(hex => hex.Distance(anchor));
                foreach (var hex in alternatives)
                {
                    var tile = map[hex];
                    if (map.LiveBridgeAt(hex) != null || tile.TerrainId is "water" or "magma-liquid" or "quicksand" ||
                        structure && tile.TerrainId is "paved" or "rails") continue;
                    var building = map.BuildingAt(hex);
                    if (building != null && (!structure || building.Name != name || building.IsWall || building.Footprint.Count != 1)) continue;
                    if (structure && !GroundApproach(hex, tile)) continue;
                    return hex;
                }
                throw new ArgumentException($"{name} needs a suitable unoccupied hex near the center of the map.");
            }

            bool GroundApproach(Hex point, Tile tile)
            {
                for (int i = 0; i < 6; i++)
                {
                    var neighbor = point.Neighbor((HexDirection)i);
                    if (map.Contains(neighbor) && map.BuildingAt(neighbor) == null && map[neighbor].TerrainId != "water" &&
                        Math.Abs(map[neighbor].SurfaceElevation - tile.SurfaceElevation) <= 1) return true;
                }
                return false;
            }
        }

        private static IReadOnlyList<MissionSite> PlaceAuthoredSites(BattlefieldMap map, IReadOnlyList<ScenarioSite> sites)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var placed = new List<MissionSite>();
            var occupied = new HashSet<Hex>();
            foreach (var site in sites)
            {
                if (!map.Contains(site.Hex) || !ids.Add(site.Id) || !occupied.Add(site.Hex) ||
                    map.LiveBridgeAt(site.Hex) != null || map[site.Hex].TerrainId is "water" or "magma-liquid" or "quicksand")
                    throw new ArgumentException($"Invalid or duplicate objective site {site.Name}.");
                var building = map.BuildingAt(site.Hex);
                if (site.Height > 0 && building == null)
                {
                    building = new BattlefieldBuilding(site.Name, BuildingKind.Medium, site.Height, new[] { site.Hex },
                        construction: site.Construction);
                    map.AddBuilding(building);
                }
                if (building?.IsWall == true) throw new ArgumentException($"{site.Name} cannot use a wall as an objective building.");
                placed.Add(new MissionSite(site.Id, site.Name, site.Hex, building, site.Hidden, site.Cargo > 0, site.Cargo));
            }
            return placed.AsReadOnly();
        }

        public static IEnumerable<Hex> DeploymentCells(BattlefieldMap map, MissionDefinition mission, Team side,
            MissionDeployment deployment, IReadOnlyList<MissionSite> sites)
        {
            if (mission != null && side == mission.Defender && deployment.Turn == 0 && sites?.Count > 0 &&
                mission.Kind is MissionKind.ObjectiveRaid or MissionKind.Strike)
            {
                var home = mission.Home(side);
                var far = mission.Home(mission.Attacker);
                return Enumerable.Range(0, map.Count).Select(i => Hex.FromOffset(i % map.Width, i / map.Width))
                    .Where(hex => EdgeDistance(map, hex, home) <= EdgeDistance(map, hex, far) &&
                        sites.Any(site => hex.Distance(site.Hex) <= (mission.Kind == MissionKind.Strike ? 3 : 6)))
                    .OrderBy(hex => sites.Min(site => hex.Distance(site.Hex))).ThenBy(hex => EdgeDistance(map, hex, home));
            }
            return MissionBattle.DeploymentCells(map, deployment);
        }

        internal static int EdgeDistance(BattlefieldMap map, Hex hex, HomeEdge edge)
        {
            var (column, row) = hex.ToOffset();
            return edge switch { HomeEdge.LowRow => row, HomeEdge.HighRow => map.Height - 1 - row,
                HomeEdge.LowColumn => column, _ => map.Width - 1 - column };
        }

        internal static HexDirection EntryFacing(HomeEdge edge) => edge switch
        {
            HomeEdge.LowColumn => HexDirection.NorthEast, HomeEdge.HighColumn => HexDirection.SouthWest,
            HomeEdge.LowRow => HexDirection.North, _ => HexDirection.South
        };

        public static bool CanDeploy(BattlefieldMap map, Hex hex, UnitProfile profile) =>
            map.Contains(hex) && map.BuildingAt(hex) == null && GroundMovement.CanOccupy(map[hex], profile) &&
            map.HasBridgeClearance(hex, GroundMovement.Level(map[hex], profile), profile.Height);

        internal static string ValidateComposition(MissionDefinition mission,
            IReadOnlyList<UnitDefinition> allied, IReadOnlyList<UnitDefinition> enemy)
        {
            if (allied.Count == 0 || enemy.Count == 0) return "Both forces need units.";
            if (mission.Layout?.CustomObjectives == true) return null;
            if (mission.Kind == MissionKind.IndividualDuel && (allied.Count != 1 || enemy.Count != 1))
                return "Individual duels require exactly one unit on each side.";
            if (mission.Kind == MissionKind.TeamDuel && (allied.Count < 2 || enemy.Count < 2))
                return "Team duels require at least two units on each side.";
            return ValidateMissionRole(mission, Team.Allied, allied) ?? ValidateMissionRole(mission, Team.Enemy, enemy);
        }

        public static string ValidateMissionRole(MissionDefinition mission, Team side, IReadOnlyList<UnitDefinition> force, int? skill = null)
        {
            var handler = mission.Kind == MissionKind.ConvoyInterception ? mission.Defender : mission.Attacker;
            if (side == handler && mission.Kind is MissionKind.ObjectiveRaid or MissionKind.Escort or MissionKind.ConvoyInterception &&
                !force.Any(unit => MissionBattle.CargoCapacity(unit) > 0 && unit.Profile.IsMech) &&
                !(force.Any(unit => unit.Profile.IsInfantry) && force.Any(unit => MissionBattle.CargoCapacity(unit) > 0)))
                return $"{side}'s cargo force needs a BattleMech or a carrier with infantry or battle armor to load it.";
            if (mission.Kind != MissionKind.Pursuit || side != mission.Defender) return null;
            long allPv = force.Sum(Pv);
            long eligiblePv = force.Where(unit => Math.Max(unit.GroundMove, unit.JumpMove) <= 16).Sum(Pv);
            return eligiblePv * 2 < allPv ? "Pursuit defenders need half their starting PV at 16 inches MV or less." : null;

            long Pv(UnitDefinition unit) => CombatPointValue.Adjust(unit.Profile.Pv, skill ?? unit.Profile.Skill);
        }

        public static string ValidateForces(MissionDefinition mission, BattlefieldMap map,
            IReadOnlyList<UnitDefinition> allied, IReadOnlyList<UnitDefinition> enemy) =>
            ValidateComposition(mission, allied, enemy) ?? MissionPreparation.Plan(map, mission, Array.Empty<MissionSite>(),
                allied, enemy, -1, -1, new List<MissionPlacement>());
    }
}
