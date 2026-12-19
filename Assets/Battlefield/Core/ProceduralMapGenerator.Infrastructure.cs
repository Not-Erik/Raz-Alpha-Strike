using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static partial class ProceduralMapGenerator
    {
        private sealed partial class Layout
        {
            private bool RoadNetwork(bool river)
            {
                var west = Hex.FromOffset(0, Height / 2);
                var east = Hex.FromOffset(width - 1, Height / 2);
                if (river)
                {
                    if (!FindCrossing(out var before, out var after, out var left, out var right)) return false;
                    streetLevel = tiles[Index(left)].Elevation == 0 && tiles[Index(right)].Elevation == 0 ? 0 : 1;
                    if (!BuildRoad(west, before) || !BuildRoad(after, east)) return false;
                    Join(before, left);
                    Join(left, span[0]);
                    for (int i = 1; i < span.Length; i++) Join(span[i - 1], span[i]);
                    Join(span[^1], right);
                    Join(right, after);
                }
                else if (!BuildRoad(west, east)) return false;

                for (int branch = 0; branch < (settings.Roads + 29) / 30; branch++)
                {
                    var start = Hex.FromOffset(center + (branch / 2) * (width / 8), branch % 2 == 0 ? 0 : Height - 1);
                    BuildRoad(start, null);
                }
                foreach (var point in roads.Keys)
                    if (tiles[Index(point)].TerrainId != "water")
                        tiles[Index(point)] = new Tile("paved", streetLevel);
                return true;
            }

            private bool FindCrossing(out Hex before, out Hex after, out Hex left, out Hex right)
            {
                for (int step = 0; step < 7; step++)
                {
                    int row = 8 + (step % 2 == 0 ? step / 2 : -(step + 1) / 2);
                    for (int candidate = 0; candidate < 2; candidate++)
                    {
                        var heading = (key + (uint)candidate) % 2 == 0 ? HexDirection.NorthEast : HexDirection.SouthEast;
                        var reverse = (HexDirection)(((int)heading + 3) % 6);
                        for (int col = riverColumn - 2; col <= riverColumn; col++)
                        {
                            left = Hex.FromOffset(col, row);
                            before = left.Neighbor(reverse);
                            var cells = new List<Hex>(3);
                            right = left.Neighbor(heading);
                            while (Contains(right) && tiles[Index(right)].TerrainId == "water" && cells.Count < 3)
                            { cells.Add(right); right = right.Neighbor(heading); }
                            after = right.Neighbor(heading);
                            if (cells.Count == 0 || !Dry(before) || !Dry(left) || !Dry(right) || !Dry(after) ||
                                objectiveApproach.Contains(left) || objectiveApproach.Contains(right) ||
                                protectedLand[Index(left)] || protectedLand[Index(right)]) continue;
                            span = cells.ToArray();
                            access = new[] { new BridgeAccess(span[0], left), new BridgeAccess(span[^1], right) };
                            return true;
                        }
                    }
                }
                before = after = left = right = default;
                return false;
            }

            private bool Dry(Hex hex) => Contains(hex) && tiles[Index(hex)].TerrainId != "water";

            private bool BuildRoad(Hex start, Hex? destination)
            {
                if (!Dry(start)) return false;
                var frontier = new SortedSet<(int Cost, int Order)> { (0, 0) };
                var queue = new List<Hex> { start };
                var travel = new Dictionary<Hex, (int Cost, Hex Parent)> { [start] = (0, start) };
                while (frontier.Count > 0)
                {
                    var priority = frontier.Min;
                    frontier.Remove(priority);
                    var cell = queue[priority.Order];
                    if (travel[cell].Cost != priority.Cost) continue;
                    if (destination.HasValue ? destination.Value.Equals(cell) : roads.ContainsKey(cell))
                    {
                        for (var at = cell; !at.Equals(start); at = travel[at].Parent) Join(at, travel[at].Parent);
                        return true;
                    }
                    for (int side = 0; side < 6; side++)
                    {
                        var next = cell.Neighbor((HexDirection)side);
                        if (!Dry(next) || objectiveApproach.Contains(next) || IsBridgeApproach(next)) continue;
                        var tile = tiles[Index(next)];
                        int cost = priority.Cost + 4 + Math.Abs(tile.Elevation - streetLevel) * 2 +
                            (AdvancedTerrain.Density(tile.TerrainId) > 0 ? 2 : 0);
                        if (travel.TryGetValue(next, out var earlier) && earlier.Cost <= cost) continue;
                        travel[next] = (cost, cell);
                        frontier.Add((cost, queue.Count));
                        queue.Add(next);
                    }
                }
                return false;
            }

            private bool IsBridgeApproach(Hex point) =>
                access != null && (access[0].Approach.Equals(point) || access[1].Approach.Equals(point));

            private void Join(Hex first, Hex second)
            {
                for (int direction = 0; direction < 6; direction++)
                {
                    if (!first.Neighbor((HexDirection)direction).Equals(second)) continue;
                    roads[first] = roads.GetValueOrDefault(first) | (1 << direction);
                    roads[second] = roads.GetValueOrDefault(second) | (1 << ((direction + 3) % 6));
                    return;
                }
                throw new ArgumentException("Road edges must be adjacent.");
            }

            private void Neighborhood()
            {
                int count = Math.Max(1, settings.Urban * width / 175);
                var centerPoint = Hex.FromOffset(width * 2 / 3, Height / 2);
                var anchors = new List<Hex>();
                for (int row = 2; row < Height - 2; row++)
                for (int column = 2; column < width - 2; column++)
                {
                    var cell = Hex.FromOffset(column, row);
                    if (Suitable(cell) && cell.Distance(centerPoint) <= 3 + settings.Clustering / 14) anchors.Add(cell);
                }
                var occupied = new HashSet<Hex>();
                foreach (var cell in anchors.OrderBy(cell => cell.Distance(centerPoint) * 92 -
                    Field(cell.ToOffset().Column, cell.ToOffset().Row, 5, 51)))
                {
                    if (!occupied.Add(cell)) continue;
                    var cells = new List<Hex> { cell };
                    var (x, y) = cell.ToOffset();
                    int choice = Sample(x, y, 53);
                    if (choice % 3 != 0)
                        for (int i = 0; i < 6; i++)
                        {
                            var neighbor = cell.Neighbor((HexDirection)((choice + i) % 6));
                            if (!Suitable(neighbor) || tiles[Index(neighbor)].Elevation != tiles[Index(cell)].Elevation ||
                                !occupied.Add(neighbor)) continue;
                            cells.Add(neighbor);
                            break;
                        }
                    foreach (var hex in cells) tiles[Index(hex)] = new Tile("clear", tiles[Index(cell)].Elevation);
                    var style = cells.Count == 2 ? GeneratedBuildingStyle.Apartments :
                        settings.Biome == MapBiome.Industrial || choice % 5 == 0 ? GeneratedBuildingStyle.Works : GeneratedBuildingStyle.Townhouse;
                    buildings.Add(new GeneratedBuilding(style, cells.Count == 2 ? BuildingKind.Medium : BuildingKind.Light,
                        cells.Count == 2 ? 2 : 1, cells.ToArray()));
                    if (buildings.Count >= count) return;
                }

                bool Suitable(Hex point)
                {
                    if (!Dry(point) || roads.ContainsKey(point) || objectiveApproach.Contains(point) || protectedLand[Index(point)]) return false;
                    var (column, row) = point.ToOffset();
                    return !Backbone(column, row) && row is >= 2 and <= 14 && column >= 2 && column < width - 2 &&
                        tiles[Index(point)].TerrainId is not ("magma-liquid" or "quicksand" or "thin-ice");
                }
            }
        }
    }
}
