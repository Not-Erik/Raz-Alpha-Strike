using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static partial class ProceduralMapGenerator
    {
        private readonly struct Deployment
        {
            internal readonly UnitDefinition Unit;
            internal readonly Team Side;
            internal readonly Hex Hex;
            internal Deployment(UnitDefinition unit, Team side, Hex hex) { Unit = unit; Side = side; Hex = hex; }
        }

        public static string ValidateEditedMap(BattlefieldMap map, MissionDefinition mission, IReadOnlyList<MissionSite> sites,
            IReadOnlyList<UnitDefinition> allied = null, IReadOnlyList<UnitDefinition> enemy = null,
            int alliedCommander = -1, int enemyCommander = -1)
        {
            var positions = new List<Deployment>();
            if (!DeploymentSlots(map, mission, new[] { allied, enemy }, new[] { alliedCommander, enemyCommander }, positions, out string error))
                return error;
            Validate(map, mission, sites, positions, out error);
            return error;
        }

        private static readonly UnitDefinition AccessProbe = new("map-access-probe", "Map access probe", 8,
            new UnitProfile("MAP", UnitKind.CombatVehicle, true, 0, 4, 2, 1, "1", "1", "0", 0, 2, 2, motive: GroundMotive.Wheeled));

        private static bool DeploymentSlots(BattlefieldMap map, MissionDefinition mission, IReadOnlyList<UnitDefinition>[] forces,
            int[] commanders, List<Deployment> positions, out string error)
        {
            error = null;
            if (mission != null && forces[0]?.Count > 0 && forces[1]?.Count > 0)
            {
                error = MissionBoard.ValidateComposition(mission, forces[0], forces[1]);
                if (error != null) return false;
            }
            var taken = new Dictionary<int, HashSet<Hex>>();
            for (int side = 0; side < 2; side++)
            {
                var force = forces[side];
                if (force == null || force.Count == 0) continue;
                int commander = commanders[side];
                if (commander < 0) commander = Enumerable.Range(0, force.Count).OrderBy(i => force[i].Profile.Skill).First();
                int ordinal = 0;
                for (int slot = 0; slot < force.Count; slot++)
                {
                    var unit = force[slot];
                    var deployment = mission?.Deployment((Team)side, slot == commander ? -1 : ordinal++, force.Count);
                    int turn = deployment?.Turn ?? 0;
                    if (!taken.TryGetValue(turn, out var cells)) taken.Add(turn, cells = new HashSet<Hex>());
                    var options = deployment.HasValue ? MissionBattle.DeploymentCells(map, deployment.Value) :
                        new[] { BattleDeployment.DeploymentHex(map, (Team)side, slot, force.Count) };
                    bool placed = false;
                    foreach (var hex in options)
                    {
                        if (!map.Contains(hex) || map.BuildingAt(hex) != null ||
                            !GroundMovement.CanOccupy(map[hex], unit.Profile) ||
                            !map.HasBridgeClearance(hex, GroundMovement.Level(map[hex], unit.Profile), unit.Profile.Height) ||
                            !cells.Add(hex)) continue;
                        positions.Add(new Deployment(unit, (Team)side, hex));
                        placed = true;
                        break;
                    }
                    if (!placed)
                    {
                        error = $"{(Team)side} exceeds deployment capacity for {(turn == 0 ? "the starting zone" : $"turn {turn}")}.";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool Validate(BattlefieldMap map, MissionDefinition mission, IReadOnlyList<MissionSite> sites,
            List<Deployment> positions, out string error)
        {
            var center = Hex.FromOffset(map.Width / 2, map.Height / 2);
            var edges = (HomeEdge[])Enum.GetValues(typeof(HomeEdge));
            var start = MissionBattle.DeploymentCells(map, new MissionDeployment(HomeEdge.LowColumn, 0))
                .Where(hex => map.BuildingAt(hex) == null && GroundMovement.CanOccupy(map[hex], AccessProbe.Profile) &&
                    map.HasBridgeClearance(hex, map[hex].Elevation, AccessProbe.Profile.Height))
                .Select(hex => (Hex?)hex).FirstOrDefault();
            if (!start.HasValue)
            { error = "No legal ground entry on the west edge."; return false; }
            var edgeProbe = Reach(map, new Deployment(AccessProbe, Team.Allied, start.Value));
            foreach (var edge in edges)
                if (!edgeProbe.Any(cell => OnEdge(map, cell, edge)))
                { error = "The dry approach network does not connect all four edges."; return false; }

            var sideAccess = new[] { new HashSet<Hex>(), new HashSet<Hex>() };
            foreach (var position in positions)
            {
                var surface = map[position.Hex];
                if (map.BuildingAt(position.Hex) != null || !GroundMovement.CanOccupy(surface, position.Unit.Profile) ||
                    !map.HasBridgeClearance(position.Hex, GroundMovement.Level(surface, position.Unit.Profile), position.Unit.Profile.Height))
                { error = $"{position.Side}'s deployment or reinforcement lane is obstructed."; return false; }
                if (Math.Max(position.Unit.GroundMove, position.Unit.JumpMove) < 2) continue;
                var reached = Reach(map, position);
                if (!reached.Any(cell => cell.Distance(center) <= 2))
                { error = $"{position.Unit.DisplayName} has no legal route from deployment to the center."; return false; }
                sideAccess[(int)position.Side].UnionWith(reached);
            }

            for (int i = 0; i < 2; i++)
            {
                Team side = (Team)i;
                bool hasUnits = positions.Any(position => position.Side == side);
                var reachable = hasUnits ? sideAccess[i] : edgeProbe;
                foreach (var site in sites)
                    if (!reachable.Any(cell => cell.Distance(site.Hex) <= (site.Structure == null ? 0 : 1)))
                    { error = $"{side} has no legal approach to a mission site."; return false; }
                if (mission != null)
                    foreach (var edge in edges)
                        if (Enumerable.Range(1, mission.TurnLimit).Any(turn => mission.CanExit(side, edge, turn)) &&
                            !reachable.Any(cell => OnEdge(map, cell, edge)))
                        { error = $"{side} has no legal route to the extraction edge."; return false; }
            }
            error = null;
            return true;
        }

        private static bool OnEdge(BattlefieldMap map, Hex point, HomeEdge edge)
        {
            var (column, row) = point.ToOffset();
            return edge switch
            {
                HomeEdge.LowColumn => column == 0, HomeEdge.HighColumn => column == map.Width - 1,
                HomeEdge.LowRow => row == 0, _ => row == map.Height - 1
            };
        }

        private static HashSet<Hex> Reach(BattlefieldMap map, Deployment position)
        {
            var result = new HashSet<Hex>();
            var roster = new UnitRoster(map);
            if (!roster.TryPlace(position.Unit, position.Side, position.Hex, HexDirection.North, out var unit)) return result;
            int range = unit.GroundMove;
            var profile = position.Unit.Profile;
            var origin = new FlightStep(position.Hex, null);
            int transit = map.Count * 16;
            VtolRoutes flight = null;
            BridgeRoutes ground = null;
            if (profile.IsVtol && range >= 4)
            {
                flight = new VtolRoutes(map, roster, unit);
                flight.Search(origin, transit, verticalOnly: false);
            }
            else if (!profile.IsVtol && range >= 2)
            {
                ground = new BridgeRoutes(map, roster, unit, EdgeCost);
                // Each legal ground edge is usable over successive activations, including minimum movement.
                ground.Search(origin, transit, false, true);
            }

            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                var step = new FlightStep(hex, null);
                if (flight?.TryCost(step, transit, out _, out _) == true ||
                    ground?.TryPath(step, null, out _, out _) == true ||
                    hex.Equals(position.Hex)) result.Add(hex);
            }
            // Ground and flight are normally sufficient. A jumper can use an isolated ground region as a staging point.
            if (unit.JumpMove >= 2 && result.Count < map.Count / 4)
            {
                var queue = new Queue<Hex>(result);
                while (queue.TryDequeue(out var from))
                {
                    int hops = Math.Min(12, unit.JumpMove / 2);
                    var (col, row) = from.ToOffset();
                    for (int y = Math.Max(0, row - hops); y <= Math.Min(map.Height - 1, row + hops); y++)
                    for (int x = Math.Max(0, col - hops); x <= Math.Min(map.Width - 1, col + hops); x++)
                    {
                        var next = Hex.FromOffset(x, y);
                        if (result.Contains(next) || !CombatGeometry.CanJump(map, from, next, unit.JumpMove, profile)) continue;
                        result.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            return result;

            bool EdgeCost(Hex from, Hex to, out int cost)
            {
                cost = 0;
                if (map.BuildingAt(to) != null ||
                    unit.Definition.SwimMove > 0 && map[from].TerrainId == "water" && map[to].TerrainId == "water") return false;
                return GroundMovement.TryUnitCost(map[from], map[to], unit, out cost);
            }
        }
    }
}
