using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static class MissionBoard
    {
        public static BattlefieldMap Create(MapSize size, MissionDefinition mission, BattlefieldEnvironment environment,
            out IReadOnlyList<MissionSite> sites, Func<Hex, Tile, Tile> surface = null)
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
            sites = PlaceSites(map, mission);
            return map;
        }

        internal static IReadOnlyList<MissionSite> PlaceSites(BattlefieldMap map, MissionDefinition mission)
        {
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
                var hex = Hex.FromOffset(cx, cy);
                if (map[hex].TerrainId == "water" || map.BuildingAt(hex) != null)
                    throw new ArgumentException("The existing mission's center site needs a free dry hex.");
                placed.Add(new MissionSite(id, name, hex, cargo: cargo));
            }

            void Structure(string id, string name, int column, int row, bool hidden = false, bool cargo = false, int count = 1)
            {
                var hex = Hex.FromOffset(column, row);
                var building = map.BuildingAt(hex);
                if (building == null)
                {
                    building = new BattlefieldBuilding(name, BuildingKind.Medium, 2, new[] { hex }, construction: 6);
                    map.AddBuilding(building);
                }
                else if (building.Name != name || building.IsWall || building.Footprint.Count != 1)
                    throw new ArgumentException($"The existing mission's {name} site conflicts with an authored structure.");
                placed.Add(new MissionSite(id, name, hex, building, hidden, cargo, count));
            }
        }

        internal static string ValidateComposition(MissionDefinition mission,
            IReadOnlyList<UnitDefinition> allied, IReadOnlyList<UnitDefinition> enemy)
        {
            if (allied.Count == 0 || enemy.Count == 0) return "Both forces need units.";
            if (mission.Kind == MissionKind.IndividualDuel && (allied.Count != 1 || enemy.Count != 1))
                return "Individual duels require exactly one unit on each side.";
            if (mission.Kind == MissionKind.TeamDuel && (allied.Count < 2 || enemy.Count < 2))
                return "Team duels require at least two units on each side.";
            if (mission.Kind == MissionKind.Pursuit)
            {
                var defenders = mission.Defender == Team.Allied ? allied : enemy;
                long allPv = defenders.Sum(unit => CombatPointValue.Adjust(unit.Profile.Pv, unit.Profile.Skill));
                long eligiblePv = defenders.Where(unit => Math.Max(unit.GroundMove, unit.JumpMove) <= 16)
                    .Sum(unit => CombatPointValue.Adjust(unit.Profile.Pv, unit.Profile.Skill));
                if (eligiblePv * 2 < allPv) return "Pursuit defenders need half their starting PV at 16 inches MV or less.";
            }
            return null;
        }

        public static string ValidateForces(MissionDefinition mission, BattlefieldMap map,
            IReadOnlyList<UnitDefinition> allied, IReadOnlyList<UnitDefinition> enemy)
        {
            string composition = ValidateComposition(mission, allied, enemy);
            if (composition != null) return composition;
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            {
                var force = side == Team.Allied ? allied : enemy;
                var groups = force.Select((unit, index) => (Unit: unit, Deployment: mission.Deployment(side, index - 1, force.Count)))
                    .GroupBy(item => (item.Deployment.Edge, item.Deployment.Turn, item.Deployment.ZoneDepth, item.Deployment.Standstill));
                foreach (var group in groups)
                {
                    var occupied = new HashSet<Hex>();
                    foreach (var item in group)
                    {
                        bool placed = false;
                        foreach (var hex in MissionBattle.DeploymentCells(map, item.Deployment))
                        {
                            if (occupied.Contains(hex) || !GroundMovement.CanOccupy(map[hex], item.Unit.Profile)) continue;
                            occupied.Add(hex);
                            placed = true;
                            break;
                        }
                        if (!placed) return $"{side} has insufficient legal deployment spaces.";
                    }
                }
                var exits = Enum.GetValues(typeof(HomeEdge)).Cast<HomeEdge>()
                    .Where(edge => mission.CanExit(side, edge, mission.TurnLimit)).ToArray();
                if (exits.Length > 0 && !force.Where((unit, index) => HasRoute(map, unit,
                    mission.Deployment(side, index - 1, force.Count), exits)).Any())
                    return $"{side} has no mobile unit with a legal route to the extraction edge.";
            }
            return null;
        }

        private static bool HasRoute(BattlefieldMap map, UnitDefinition unit, MissionDeployment deployment, HomeEdge[] exits)
        {
            if (Math.Max(unit.GroundMove, unit.JumpMove) < 2) return false;
            var open = new Queue<Hex>();
            var visited = new HashSet<Hex>();
            foreach (var hex in MissionBattle.DeploymentCells(map, deployment))
                if (GroundMovement.CanOccupy(map[hex], unit.Profile) && visited.Add(hex)) open.Enqueue(hex);
            while (open.Count > 0)
            {
                var current = open.Dequeue();
                var (col, row) = current.ToOffset();
                if (exits.Any(edge => edge switch
                {
                    HomeEdge.LowRow => row == 0, HomeEdge.HighRow => row == map.Height - 1,
                    HomeEdge.LowColumn => col == 0, _ => col == map.Width - 1
                })) return true;
                for (int direction = 0; direction < 6; direction++)
                {
                    var next = current.Neighbor((HexDirection)direction);
                    if (!map.Contains(next) || visited.Contains(next)) continue;
                    bool legal = unit.Profile.IsVtol ? unit.GroundMove >= 4 && VtolRoutes.SafeLanding(map[next], unit.Profile) :
                        GroundMovement.TryCost(map[current], map[next], unit.Profile, out int inches) && inches <= unit.GroundMove ||
                        unit.JumpMove >= 2 && CombatGeometry.CanJump(map, current, next, unit.JumpMove, unit.Profile);
                    if (legal && visited.Add(next)) open.Enqueue(next);
                }
            }
            return false;
        }
    }
}
