using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum MapBrush { Terrain, Elevation, WaterDepth, Road, Fieldwork, Erase }
    public enum MapEraseLayer { All, Objects, Infrastructure }

    public sealed class MapEditHistory
    {
        private const int HistoryLimit = 64;
        private readonly List<MapDocument> history = new();
        private MapDocument saved, working;
        private int cursor;
        private bool changed;

        public MapDocument Document => working ?? history[cursor];
        public bool Dirty => !ReferenceEquals(history[cursor], saved) || working != null && changed;
        public bool Editing => working != null;
        public bool CanUndo => cursor > 0 && !Editing;
        public bool CanRedo => cursor < history.Count - 1 && !Editing;

        public MapEditHistory(MapDocument document, bool clean = true)
        {
            history.Add(document.Copy());
            if (clean) saved = Document;
        }

        public bool RenameDraft(string name)
        {
            if (name == Document.name) return false;
            Begin();
            Document.name = name;
            changed = true;
            return Finish(out _);
        }

        public void RenameSaved(string name)
        {
            foreach (var entry in history) entry.name = name;
            saved = history[cursor];
        }
        public bool Undo() { if (!CanUndo) return false; cursor--; return true; }
        public bool Redo() { if (!CanRedo) return false; cursor++; return true; }

        public void Begin()
        {
            if (working != null) return;
            working = history[cursor].Copy();
            changed = false;
        }

        public void Cancel() { working = null; changed = false; }

        public bool Finish(out string error)
        {
            error = null;
            if (working == null) return false;
            var next = working;
            working = null;
            if (!changed) return false;
            changed = false;
            try { next.Create(null, null, out _); }
            catch (ArgumentException issue) { error = issue.Message; return false; }
            if (CanRedo) history.RemoveRange(cursor + 1, history.Count - cursor - 1);
            history.Add(next);
            cursor++;
            if (history.Count > HistoryLimit) { history.RemoveAt(0); cursor--; }
            return true;
        }

        public IEnumerable<Hex> BrushCells(Hex center, int radius)
        {
            radius = Math.Clamp(radius, 0, 8);
            for (int q = -radius; q <= radius; q++)
            for (int r = Math.Max(-radius, -q - radius); r <= Math.Min(radius, -q + radius); r++)
            {
                var hex = new Hex(center.Q + q, center.R + r);
                if (Document.Contains(hex)) yield return hex;
            }
        }

        public void Line(Hex from, Hex to, int radius, MapBrush brush, string terrain, int value,
            MapEraseLayer erase = MapEraseLayer.All, bool roundedWoods = false)
        {
            Begin();
            int steps = Math.Max(1, from.Distance(to));
            var (x, z) = from.ToPlane();
            var (endX, endZ) = to.ToPlane();
            for (int i = 0; i <= steps; i++)
            {
                var point = Hex.FromPlane(x + (endX - x) * i / steps, z + (endZ - z) * i / steps);
                foreach (var hex in BrushCells(point, radius)) Paint(hex, brush, terrain, value, erase, roundedWoods);
            }
            if (changed && brush is MapBrush.Road or MapBrush.Erase or MapBrush.Elevation or MapBrush.Terrain)
                ConnectRoads();
        }

        public void Fill(Hex start, string terrain, int waterDepth, bool roundedWoods = false)
        {
            if (!Document.Contains(start) || string.IsNullOrEmpty(terrain)) return;
            Begin();
            var region = Region(start, cell => cell.terrain == Document.cells[Document.Index(start)].terrain);
            foreach (var point in region) Paint(point, MapBrush.Terrain, terrain, waterDepth, MapEraseLayer.All, roundedWoods);
            if (changed) ConnectRoads();
        }

        public bool Place(MapFeature feature, out string error, bool fieldwork = false)
        {
            Begin();
            if (feature.cells.Any(cell => (uint)cell >= Document.cells.Length))
            { Cancel(); error = "The footprint extends beyond the map."; return false; }
            bool decoration = feature.height == 0 && !feature.bridge;
            if (!feature.bridge && (feature.cells.Select(i => Document.cells[i].elevation).Distinct().Count() != 1 ||
                feature.cells.Any(i => Document.cells[i].terrain == "water" || Document.cells[i].road)))
            { Cancel(); error = "The footprint needs level dry terrain without roads."; return false; }
            if (!feature.bridge && Document.features.Any(other => !other.bridge &&
                other.cells.Intersect(feature.cells).Any() && (decoration || other.height == 0)))
            { Cancel(); error = "The footprint overlaps another asset."; return false; }
            var placed = feature.Copy();
            placed.fieldwork = fieldwork;
            Document.features = Document.features.Append(placed).ToArray();
            if (fieldwork)
                foreach (int cell in feature.cells) Document.cells[cell].fieldwork = true;
            changed = true;
            ConnectRoads();
            return Finish(out error);
        }

        public bool TransformFeature(int index, MapFeature replacement, out string error)
        {
            Begin();
            if ((uint)index >= (uint)Document.features.Length || Document.features[index].bridge)
            { Cancel(); error = "Select a movable building or scenery object."; return false; }
            var original = Document.features[index];
            if (original.fieldwork)
                foreach (int cell in original.cells) Document.cells[cell].fieldwork = false;
            Document.features = Document.features.Where((_, item) => item != index).ToArray();
            return Place(replacement, out error, original.fieldwork);
        }

        public bool Stack(Hex anchor, string asset, int addedHeight, out string error)
        {
            Begin();
            var structure = Document.features.FirstOrDefault(item => !item.bridge && item.cells.Contains(Document.Index(anchor)));
            if (structure == null || structure.height <= 0 || structure.upper != null || string.IsNullOrEmpty(asset))
            { Cancel(); error = "Select a compatible, unstacked lower structure."; return false; }
            structure.upper = asset;
            structure.height += addedHeight;
            changed = true;
            return Finish(out error);
        }

        public bool PlaceBridge(Hex first, Hex last, bool rooftop, out string error)
        {
            error = "Select two dry banks on a straight line, with at least one hex between.";
            if (first.Equals(last) || !Document.Contains(first) || !Document.Contains(last)) return false;
            int distance = first.Distance(last);
            var span = new List<int>();
            for (int side = 0; side < 6; side++)
            {
                span.Clear();
                var point = first;
                for (int step = 1; step <= distance; step++)
                {
                    point = point.Neighbor((HexDirection)side);
                    if (!Document.Contains(point)) break;
                    if (step == distance)
                    {
                        if (point.Equals(last) && span.Count > 0) goto Connected;
                        break;
                    }
                    span.Add(Document.Index(point));
                }
            }
            return false;

        Connected:
            int a = Document.Index(first), b = Document.Index(last);
            var from = Document.cells[a];
            var to = Document.cells[b];
            int Top(int i) => Document.features.FirstOrDefault(f => !f.bridge && f.height > 0 && f.cells.Contains(i))?.height ?? 0;
            int h1 = Top(a), h2 = Top(b);
            if (from.terrain == "water" || to.terrain == "water" || rooftop && h1 == 0 && h2 == 0 || !rooftop && (h1 > 0 || h2 > 0))
                return false;
            int levelA = from.elevation + h1, levelB = to.elevation + h2;
            int deck = Math.Max(Math.Max(levelA, levelB), span.Max(i => Document.cells[i].Tile.SurfaceElevation + Top(i)) + 1);
            if (Math.Abs(deck - levelA) > 1 || Math.Abs(deck - levelB) > 1)
            { error = "A bridge entrance would require a ramp steeper than one level."; return false; }
            return Place(new MapFeature { label = "Bridge", bridge = true, limitedRamp = true, deck = deck, cf = 8, cells = span.ToArray(),
                approaches = new[] { a, b }, entrances = new[] { span[0], span[^1] }, rooftops = new[] { h1 > 0, h2 > 0 } }, out error);
        }

        public bool SetBridgeDeck(Hex point, int level, out string error)
        {
            Begin();
            var bridge = Document.features.Where(item => item.bridge && item.cells.Contains(Document.Index(point)))
                .OrderByDescending(item => item.deck).FirstOrDefault();
            if (bridge == null) { Cancel(); error = "Select the deck of a bridge."; return false; }
            bridge.deck = level;
            bridge.limitedRamp = true;
            changed = true;
            return Finish(out error);
        }

        private void Paint(Hex point, MapBrush brush, string terrain, int value, MapEraseLayer erase, bool roundedWoods)
        {
            int index = Document.Index(point);
            var cell = Document.cells[index];
            var original = cell;
            bool wet = cell.terrain == "water";
            switch (brush)
            {
                case MapBrush.Terrain:
                    cell.roundedWoods = roundedWoods && terrain is ("woods" or "light-woods" or "heavy-woods" or "ultra-woods");
                    if (terrain == cell.terrain) break;
                    cell.terrain = terrain; cell.rapids = -1; cell.iceDepth = 2;
                    if (terrain == "water")
                    {
                        cell.waterSurface = cell.elevation; cell.elevation -= Math.Clamp(value, 0, 256);
                        cell.road = false; cell.fieldwork = false;
                        Document.cells[index] = cell;
                        var joined = Region(point, entry => entry.terrain == "water");
                        int common = joined.Min(hex => Document.cells[Document.Index(hex)].waterSurface);
                        SetWaterSurface(joined, common);
                        changed = true;
                        return;
                    }
                    if (wet) cell.elevation = cell.waterSurface;
                    if (terrain != "paved") cell.road = false;
                    break;
                case MapBrush.Elevation:
                    value = Math.Clamp(value, -128, 128);
                    if (wet)
                    {
                        if (cell.waterSurface == value) return;
                        SetWaterSurface(Region(point, entry => entry.terrain == "water"), value);
                        changed = true;
                        return;
                    }
                    cell.elevation = value;
                    break;
                case MapBrush.WaterDepth:
                    if (!wet) return;
                    cell.elevation = cell.waterSurface - Math.Clamp(value, 0, 256);
                    if (cell.elevation == cell.waterSurface) cell.rapids = -1;
                    break;
                case MapBrush.Road:
                    if (wet || Document.features.Any(feature => !feature.bridge && feature.cells.Contains(index))) return;
                    cell.terrain = "paved"; cell.road = true; cell.roadStencil = value & 63; cell.roundedWoods = false;
                    break;
                case MapBrush.Fieldwork:
                    if (wet) return;
                    cell.fieldwork = true;
                    break;
                case MapBrush.Erase:
                    bool Removed(MapFeature feature) =>
                        (feature.bridge ? erase != MapEraseLayer.Objects : erase != MapEraseLayer.Infrastructure) &&
                        (feature.cells.Contains(index) || feature.bridge && feature.approaches.Contains(index));
                    int before = Document.features.Length;
                    foreach (var removed in Document.features.Where(feature => feature.fieldwork && Removed(feature)))
                        foreach (int footprint in removed.cells) Document.cells[footprint].fieldwork = false;
                    Document.features = Document.features.Where(feature => !Removed(feature)).ToArray();
                    changed |= before != Document.features.Length;
                    if (erase != MapEraseLayer.Objects)
                    {
                        cell.road = false; cell.roadPorts = cell.roadStencil = 0;
                        if (original.road && cell.terrain == "paved") cell.terrain = "clear";
                    }
                    if (erase != MapEraseLayer.Infrastructure || Document.cells[index].fieldwork != original.fieldwork)
                        cell.fieldwork = false;
                    break;
            }
            if (cell.Equals(original)) return;
            Document.cells[index] = cell;
            changed = true;
        }

        private void SetWaterSurface(IEnumerable<Hex> region, int level)
        {
            foreach (var hex in region)
            {
                int index = Document.Index(hex);
                var cell = Document.cells[index];
                cell.elevation += level - cell.waterSurface;
                cell.waterSurface = level;
                Document.cells[index] = cell;
            }
        }

        private List<Hex> Region(Hex start, Predicate<MapCell> accepts)
        {
            var region = new List<Hex> { start };
            var seen = new HashSet<Hex> { start };
            for (int i = 0; i < region.Count; i++)
                for (int side = 0; side < 6; side++)
                {
                    var next = region[i].Neighbor((HexDirection)side);
                    if (Document.Contains(next) && seen.Add(next) && accepts(Document.cells[Document.Index(next)])) region.Add(next);
                }
            return region;
        }

        private void ConnectRoads()
        {
            var bankPorts = new Dictionary<int, int>();
            foreach (var bridge in Document.features.Where(feature => feature.bridge))
                for (int i = 0; i < bridge.approaches.Length; i++)
                {
                    var bank = Document.HexAt(bridge.approaches[i]);
                    var deck = Document.HexAt(bridge.entrances[i]);
                    for (int side = 0; side < 6; side++)
                        if (bank.Neighbor((HexDirection)side).Equals(deck))
                        {
                            int approach = bridge.approaches[i];
                            bankPorts[approach] = bankPorts.GetValueOrDefault(approach) | (1 << ((side + 3) % 6));
                            break;
                        }
                }
            for (int i = 0; i < Document.cells.Length; i++)
            {
                Document.cells[i].roadPorts = 0;
                if (!Document.cells[i].road) continue;
                var hex = Document.HexAt(i);
                for (int side = 0; side < 6; side++)
                {
                    var other = hex.Neighbor((HexDirection)side);
                    if (!Document.Contains(other)) continue;
                    int otherIndex = Document.Index(other);
                    var cell = Document.cells[otherIndex];
                    int fromMask = Document.cells[i].roadStencil;
                    if (cell.road && cell.elevation == Document.cells[i].elevation &&
                        (fromMask == 0 || (fromMask & (1 << side)) != 0) &&
                        (cell.roadStencil == 0 || (cell.roadStencil & (1 << ((side + 3) % 6))) != 0) &&
                        (!bankPorts.TryGetValue(i, out int start) || (start & (1 << side)) != 0) &&
                        (!bankPorts.TryGetValue(otherIndex, out int end) || (end & (1 << ((side + 3) % 6))) != 0))
                        Document.cells[i].roadPorts |= 1 << side;
                }
            }
            foreach (var bridge in Document.features.Where(feature => feature.bridge))
                foreach (var index in bridge.cells)
                {
                    var hex = Document.HexAt(index);
                    for (int side = 0; side < 6; side++)
                    {
                        var next = hex.Neighbor((HexDirection)side);
                        if (!Document.Contains(next)) continue;
                        int other = Document.Index(next);
                        if (bridge.cells.Contains(other) || Enumerable.Range(0, bridge.approaches.Length)
                            .Any(i => bridge.approaches[i] == other && bridge.entrances[i] == index))
                        {
                            Document.cells[index].roadPorts |= 1 << side;
                            Document.cells[other].roadPorts |= 1 << ((side + 3) % 6);
                        }
                    }
                }
        }
    }
}
