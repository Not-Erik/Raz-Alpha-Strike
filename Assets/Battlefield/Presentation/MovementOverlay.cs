using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MovementOverlay
    {
        private readonly Color32 Fill = new(0xD4, 0xA3, 0x4F, 38);
        private readonly Color32 Ink = new(0xD4, 0xA3, 0x4F, 255);
        private readonly Vector3[] corners = new Vector3[6];
        private readonly List<Vector3> vertices = new();
        private readonly List<Color32> colors = new();
        private readonly List<int> indices = new();
        private readonly Material reachMaterial, routeMaterial;
        private readonly Mesh reach, locked, preview, aura, blast, supportInk, mines, environment;
        private readonly Material boundaryMaterial;
        private readonly Transform parent;
        private readonly Func<Hex, int, MeshRenderer> deckAt;
        private readonly Func<Hex, float, float> rampRestHeight;
        private readonly List<MeshRenderer> markedDecks = new();
        private readonly MaterialPropertyBlock deckInk = new();
        private static readonly int DeckReach = Shader.PropertyToID("_DeckReach");

        internal MovementOverlay(Transform parent, Func<Hex, int, MeshRenderer> deckAt, Func<Hex, float, float> rampRestHeight)
        {
            this.parent = parent;
            this.deckAt = deckAt;
            this.rampRestHeight = rampRestHeight;
            var shader = Resources.Load<Shader>("MovementInk");
            reachMaterial = new Material(shader);
            routeMaterial = new Material(shader) { renderQueue = reachMaterial.renderQueue + 1 };
            reach = Create("Reachable tiles", reachMaterial);
            locked = Create("Locked route", routeMaterial);
            preview = Create("Preview route", routeMaterial);
            boundaryMaterial = new Material(shader) { renderQueue = routeMaterial.renderQueue + 1 };
            boundaryMaterial.SetFloat("_InkGain", 1f);
            aura = Create("ECM coverage", boundaryMaterial);
            blast = Create("Artillery impact preview", boundaryMaterial);
            supportInk = Create("BSP targeting overlay", boundaryMaterial);
            mines = Create("Known minefields", boundaryMaterial);
            environment = Create("Environmental hexes", boundaryMaterial);
            for (int i = 0; i < corners.Length; i++)
            {
                float angle = i * Mathf.PI / 3;
                corners[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.99f;
            }
        }

        internal void DrawPlan(BattlefieldMap map, MovementPlan plan, float elevationStep)
        {
            ClearDeckMarks();
            Reset();
            if (!plan.ChoosingFacing)
                for (int row = 0; row < map.Height; row++)
                for (int col = 0; col < map.Width; col++)
                {
                    var hex = Hex.FromOffset(col, row);
                    var center = Position(map, hex, elevationStep,
                        plan.IsFlight ? null : plan.Unit.Definition.Profile) + Vector3.up * (0.012f + plan.PreviewBuildingLevel(hex) * elevationStep);
                    int? elevated = plan.PreviewSurfaceElevation(hex);
                    if (elevated is { } deck) center.y = deck * elevationStep + 0.012f;
                    else if (map[hex].TerrainId == "water") center.y = map[hex].WaterSurface * elevationStep + 0.012f;
                    if (plan.IsReachable(hex))
                    {
                        if (!MarkDeck(hex, elevated, 1)) HexTile(center);
                    }
                    else if (plan.IsFlight && plan.IsUnsafeFlightLanding(hex) && plan.CanPreviewFlight(hex))
                        Outline(center, new Color32(240, 128, 128, 255));
                }
            Upload(reach);
            if (plan.IsFlight) DrawFlight(locked, map, plan.LockedFlight, elevationStep, plan.Unit.Definition.Profile, false);
            else DrawRoute(locked, map, plan.LockedPath, elevationStep, false, plan.Mode == MovementMode.Jump ? plan.Unit.JumpMove : 0,
                plan.Unit.Definition.Profile, plan.StartingBuildingLevel, plan.DestinationBuildingLevel,
                plan.HasElevatedRouting ? plan.LockedBridge : null);
        }

        internal void DrawContact(BattlefieldMap map, IReadOnlyList<Hex> destinations, float step, UnitProfile profile, MovementPlan plan = null)
        {
            ClearDeckMarks();
            Reset();
            foreach (var hex in destinations)
            {
                var center = Position(map, hex, step, profile) + Vector3.up * 0.016f;
                var elevated = plan?.PreviewSurfaceElevation(hex);
                if (MarkDeck(hex, elevated, 2)) continue;
                if (elevated is { } deck) center.y = deck * step + 0.016f;
                else if (map[hex].TerrainId == "water") center.y = map[hex].WaterSurface * step + 0.016f;
                Outline(center, new Color32(255, 210, 83, 255));
            }
            Upload(reach);
        }

        private bool MarkDeck(Hex hex, int? level, float ink)
        {
            if (level is not int elevation || deckAt(hex, elevation) is not { } renderer) return false;
            SetDeckInk(renderer, ink);
            markedDecks.Add(renderer);
            return true;
        }

        private void ClearDeckMarks()
        {
            foreach (var renderer in markedDecks)
                if (renderer != null) SetDeckInk(renderer, 0);
            markedDecks.Clear();
        }

        private void SetDeckInk(MeshRenderer renderer, float value)
        {
            renderer.GetPropertyBlock(deckInk);
            deckInk.SetFloat(DeckReach, value);
            renderer.SetPropertyBlock(deckInk);
        }

        private void Outline(Vector3 center, Color32 color)
        {
            for (int edge = 0; edge < 6; edge++)
            {
                var a = corners[edge];
                var b = corners[(edge + 1) % 6];
                Quad(center + a, center + b, center + b * 0.88f, center + a * 0.88f, color);
            }
        }

        internal void DrawAura(BattlefieldMap map, Hex center, int radius, float step) =>
            DrawBoundary(aura, map, center, radius > 0 ? radius : -1, step, new Color32(0x67, 0xEA, 0xFF, 255));

        internal void DrawBlast(BattlefieldMap map, Hex center, int radius, float step) =>
            DrawBoundary(blast, map, center, radius, step, Ink);

        internal void DrawBsp(BattlefieldMap map, Hex center, int radius, HexDirection? lane, float step)
        {
            if (!lane.HasValue)
            {
                DrawBoundary(supportInk, map, center, radius, step, Ink);
                return;
            }
            Reset();
            for (int i = 0; i < 5; i++)
            {
                var cell = SupportRules.Offset(center, lane.Value, i);
                if (map.Contains(cell)) Outline(Position(map, cell, step) + Vector3.up * 0.045f, Ink);
            }
            Upload(supportInk);
        }

        internal void DrawBspMines(BattlefieldMap map, IReadOnlyList<SupportMinefield> fields, Team? setup, float step)
        {
            Reset();
            foreach (var field in fields)
            {
                if (setup.HasValue && field.Owner != setup.Value) continue;
                for (int row = 0; row < map.Height; row++)
                for (int col = 0; col < map.Width; col++)
                {
                    var cell = Hex.FromOffset(col, row);
                    if (field.Covers(cell))
                        Outline(Position(map, cell, step) + Vector3.up * 0.035f, new Color32(240, 128, 128, 200));
                }
            }
            Upload(mines);
        }

        internal void DrawEnvironment(BattlefieldMap map, float step)
        {
            Reset();
            if (map.Environment is { Enabled: true, IsNormal: false } conditions)
                for (int row = 0; row < map.Height; row++)
                for (int column = 0; column < map.Width; column++)
                {
                    var cell = Hex.FromOffset(column, row);
                    var flags = conditions.At(cell);
                    bool illuminated = map.IsIlluminated(cell);
                    if (flags == EnvironmentalHex.None && !illuminated) continue;
                    var center = Position(map, cell, step) + Vector3.up * 0.06f;
                    Color32 ink = (flags & EnvironmentalHex.Fire) != 0 ? new Color32(240, 126, 62, 255) :
                        (flags & EnvironmentalHex.CorrosivePool) != 0 ? new Color32(158, 212, 107, 235) :
                        (flags & EnvironmentalHex.Emi) != 0 ? new Color32(190, 144, 230, 235) :
                        flags != EnvironmentalHex.None ? new Color32(174, 181, 199, 210) : new Color32(252, 230, 169, 210);
                    Outline(center, ink);
                }
            Upload(environment);
        }

        private void DrawBoundary(Mesh mesh, BattlefieldMap map, Hex center, int radius, float step, Color32 color)
        {
            Reset();
            if (radius >= 0)
                for (int row = 0; row < map.Height; row++)
                for (int col = 0; col < map.Width; col++)
                {
                    var cell = Hex.FromOffset(col, row);
                    if (cell.Distance(center) > radius) continue;
                    var position = Position(map, cell, step);
                    for (int side = 0; side < 6; side++)
                    {
                        var neighbor = cell.Neighbor((HexDirection)side);
                        if (map.Contains(neighbor) && neighbor.Distance(center) <= radius) continue;
                        int edge = (7 - side) % 6;
                        var a = position + corners[edge] / 0.99f;
                        var b = position + corners[(edge + 1) % 6] / 0.99f;
                        a.y = BoundaryHeight(map, cell, neighbor, (side + 1) % 6) * step + 0.045f;
                        b.y = BoundaryHeight(map, cell, neighbor, (side + 5) % 6) * step + 0.045f;
                        var direction = new Vector3(b.x - a.x, 0, b.z - a.z).normalized;
                        var wing = Vector3.Cross(Vector3.up, direction);
                        var glow = new Color32(color.r, color.g, color.b, 56);
                        BoundaryStrip(a, b, direction, wing, 0.074f, glow);
                        BoundaryStrip(a, b, direction, wing, 0.035f, color);
                    }
                }
            Upload(mesh);
        }

        private static int BoundaryHeight(BattlefieldMap map, Hex cell, Hex neighbor, int cornerSide)
        {
            int level = map[cell].Elevation;
            if (map.Contains(neighbor)) level = Mathf.Max(level, map[neighbor].Elevation);
            var other = cell.Neighbor((HexDirection)cornerSide);
            return map.Contains(other) ? Mathf.Max(level, map[other].Elevation) : level;
        }

        private void BoundaryStrip(Vector3 a, Vector3 b, Vector3 direction, Vector3 normal, float width, Color32 color)
        {
            var wing = normal * width;
            var cap = direction * width;
            Quad(a - cap - wing, a - cap + wing, b + cap + wing, b + cap - wing, color);
        }

        internal void DrawFlightPreview(BattlefieldMap map, IReadOnlyList<FlightStep> path, float step, UnitProfile profile) =>
            DrawFlight(preview, map, path, step, profile, true);

        private void DrawFlight(Mesh mesh, BattlefieldMap map, IReadOnlyList<FlightStep> path, float step, UnitProfile profile, bool dashed)
        {
            Reset();
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = FlightPosition(map, path[i - 1], step, profile) + Vector3.up * 0.04f;
                Vector3 b = FlightPosition(map, path[i], step, profile) + Vector3.up * 0.04f;
                Vector3 wing = Vector3.Cross(Vector3.up, b - a).normalized * 0.055f;
                if (wing == Vector3.zero)
                {
                    Strip(a, b, Vector3.right * 0.055f, dashed);
                    wing = Vector3.forward * 0.055f;
                }
                Strip(a, b, wing, dashed);
            }
            Upload(mesh);
        }

        internal static Vector3 FlightPosition(BattlefieldMap map, FlightStep point, float step, UnitProfile profile)
        {
            var position = Position(map, point.Hex, step, profile);
            if (point.Altitude.HasValue) position.y = point.Altitude.Value * step;
            return position;
        }

        internal void DrawPreview(BattlefieldMap map, IReadOnlyList<Hex> path, float elevationStep, int jumpMove, UnitProfile profile,
            int initialFloor = 0, int destinationFloor = 0, IReadOnlyList<FlightStep> elevated = null) =>
            DrawRoute(preview, map, path, elevationStep, true, jumpMove, profile, initialFloor, destinationFloor, elevated);

        internal void Clear()
        {
            ClearDeckMarks();
            reach.Clear();
            locked.Clear();
            preview.Clear();
        }

        internal void Dispose()
        {
            foreach (var mesh in new[] { reach, locked, preview, aura, blast, supportInk, mines, environment }) Object.Destroy(mesh);
            Object.Destroy(reachMaterial);
            Object.Destroy(routeMaterial);
            Object.Destroy(boundaryMaterial);
        }

        private Mesh Create(string name, Material material)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return mesh;
        }

        private void HexTile(Vector3 center)
        {
            const float outerScale = 0.97f;
            const float innerScale = 0.91f;
            int start = vertices.Count;
            Vertex(center, Fill);
            for (int edge = 0; edge < 6; edge++) Vertex(center + corners[edge] * innerScale, Fill);
            for (int edge = 0; edge < 6; edge++)
            {
                int next = (edge + 1) % 6;
                Triangle(start, start + edge + 1, start + next + 1);
                Quad(center + corners[edge] * outerScale, center + corners[next] * outerScale,
                    center + corners[next] * innerScale, center + corners[edge] * innerScale);
            }
            DrawCenterMark(center);
        }

        private void DrawCenterMark(Vector3 center)
        {
            const float arm = 0.15f;
            const float halfWidth = 0.035f;
            MarkRect(center, -arm, arm, -halfWidth, halfWidth);
            MarkRect(center, -halfWidth, halfWidth, -arm, -halfWidth);
            MarkRect(center, -halfWidth, halfWidth, halfWidth, arm);
        }

        private void MarkRect(Vector3 center, float x0, float x1, float z0, float z1) =>
            Quad(center + new Vector3(x0, 0, z0), center + new Vector3(x1, 0, z0),
                center + new Vector3(x1, 0, z1), center + new Vector3(x0, 0, z1));

        private void DrawRoute(Mesh mesh, BattlefieldMap map, IReadOnlyList<Hex> path, float elevationStep, bool dashed, int jumpMove, UnitProfile profile,
            int initialFloor, int destinationFloor, IReadOnlyList<FlightStep> elevated = null)
        {
            Reset();
            for (int i = 1; i < path.Count; i++)
            {
                var a = Position(map, path[i - 1], elevationStep, profile) + Vector3.up * 0.028f;
                var b = Position(map, path[i], elevationStep, profile) + Vector3.up * 0.028f;
                if (i == 1) a.y += initialFloor * elevationStep;
                if (i == path.Count - 1) b.y += destinationFloor * elevationStep;
                if (elevated != null && elevated.Count == path.Count)
                {
                    if (elevated[i - 1].Altitude is { } fromDeck) a.y = fromDeck * elevationStep + 0.028f;
                    if (elevated[i].Altitude is { } toDeck) b.y = toDeck * elevationStep + 0.028f;
                }
                if (map.Bridges.Count > 0)
                {
                    a.y = rampRestHeight(path[i - 1], a.y - .028f) + .028f;
                    b.y = rampRestHeight(path[i], b.y - .028f) + .028f;
                }
                var flat = new Vector3(b.x - a.x, 0, b.z - a.z);
                var wing = new Vector3(-flat.z, 0, flat.x).normalized * 0.055f;
                if (flat.sqrMagnitude < 0.001f) wing = Vector3.right * 0.055f;
                if (jumpMove > 0)
                {
                    int distance = path[i - 1].Distance(path[i]);
                    float peak = MovementAnimation.JumpPeak(a, b, elevationStep, jumpMove);
                    int segments = Mathf.Max(12, distance * 8);
                    for (int j = 0; j < segments; j++)
                    {
                        if (dashed && j % 3 == 2) continue;
                        var start = MovementAnimation.JumpPoint(a, b, peak, distance, (float)j / segments);
                        var end = MovementAnimation.JumpPoint(a, b, peak, distance, (float)(j + 1) / segments);
                        Quad(start - wing, start + wing, end + wing, end - wing);
                    }
                    continue;
                }
                if (elevated != null && elevated.Count == path.Count && IsBridgeGrade(map, elevated[i - 1], elevated[i]))
                {
                    var seam = BridgeSeam(a, b);
                    Strip(a, seam, wing, dashed);
                    Strip(seam, b, wing, dashed);
                    continue;
                }
                var nearEdge = a + flat * 0.5f;
                var farEdge = b - flat * 0.5f;
                Strip(a, nearEdge, wing, dashed);
                if (!Mathf.Approximately(nearEdge.y, farEdge.y)) Strip(nearEdge, farEdge, wing, dashed);
                Strip(farEdge, b, wing, dashed);
            }
            Upload(mesh);
        }

        internal static Vector3 BridgeSeam(Vector3 from, Vector3 to)
        {
            var seam = (from + to) * 0.5f;
            seam.y = Mathf.Max(from.y, to.y);
            return seam;
        }

        internal static bool IsBridgeGrade(BattlefieldMap map, FlightStep from, FlightStep to) =>
            Access(from, to, map) || Access(to, from, map);

        private static bool Access(FlightStep deck, FlightStep approach, BattlefieldMap map)
        {
            if (!deck.Altitude.HasValue || map.LiveBridgeAt(deck.Hex, deck.Altitude) is not { } bridge) return false;
            foreach (var access in bridge.Accesses)
                if (access.Deck.Equals(deck.Hex) && access.Approach.Equals(approach.Hex) &&
                    access.Roof == approach.Altitude.HasValue) return true;
            return false;
        }

        private void Strip(Vector3 start, Vector3 end, Vector3 wing, bool dashed)
        {
            if (!dashed)
            {
                Quad(start - wing, start + wing, end + wing, end - wing);
                return;
            }
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / 0.30f));
            for (int dash = 0; dash < count; dash++)
            {
                var a = Vector3.Lerp(start, end, (float)dash / count);
                var b = Vector3.Lerp(start, end, (dash + 0.62f) / count);
                Quad(a - wing, a + wing, b + wing, b - wing);
            }
        }

        internal static Vector3 Position(BattlefieldMap map, Hex hex, float step, UnitProfile profile = null)
        {
            var (x, z) = hex.ToPlane();
            return new Vector3((float)x, GroundMovement.Level(map[hex], profile) * step, (float)z);
        }

        private void Reset()
        {
            vertices.Clear();
            colors.Clear();
            indices.Clear();
        }

        private void Upload(Mesh mesh)
        {
            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        private void Vertex(Vector3 vertex, Color32 color)
        {
            vertices.Add(vertex);
            colors.Add(color);
        }

        private void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32? tint = null)
        {
            int start = vertices.Count;
            var color = tint ?? Ink;
            Vertex(a, color);
            Vertex(b, color);
            Vertex(c, color);
            Vertex(d, color);
            Triangle(start, start + 1, start + 2);
            Triangle(start, start + 2, start + 3);
        }
    }
}
