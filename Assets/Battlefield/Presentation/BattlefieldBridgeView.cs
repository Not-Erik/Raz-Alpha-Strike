using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private Mesh waterPlane;
        private readonly Dictionary<int, Mesh> waterEdges = new();
        private readonly Dictionary<Hex, MeshRenderer> waterViews = new();
        private readonly Material[,] waterSurfaces = new Material[12, 2];
        private readonly HashSet<Collider> waterColliders = new();
        private readonly Dictionary<(BattlefieldBridge Span, Hex Hex), MeshRenderer> bridgeVolumes = new();
        private readonly HashSet<Collider> bridgeColliders = new();

        private void ConfigureBridges() => hud.ConfigureBridges(
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.RiverBridges),
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.UrbanOverpass));

        private BattlefieldMap BridgeFixture()
        {
            var conditions = new BattlefieldEnvironment(nextEnvironmentEnabled);
            var field = BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                var (column, row) = hex.ToOffset();
                if (column is not (12 or 13 or 14)) return new Tile("clear", 0);
                int depth = row switch { 2 => 0, 4 => 3, 5 => 11, 6 => 14, 7 => 16, _ => 1 };
                return new Tile("water", -depth, waterSurface: 0);
            }, conditions);
            Hex At(int column, int row) => Hex.FromOffset(column, row);
            field.AddBridge(new BattlefieldBridge("River crossing", 8, 1,
                new[] { At(12, 8), At(13, 8), At(14, 8) },
                new BridgeAccess(At(12, 8), At(11, 7)), new BridgeAccess(At(14, 8), At(15, 7))));
            field.AddBridge(new BattlefieldBridge("Deep channel span", 5, 1,
                new[] { At(12, 6), At(13, 6), At(14, 6) },
                new BridgeAccess(At(12, 6), At(11, 5)), new BridgeAccess(At(14, 6), At(15, 5))));
            return field;
        }

        private static BattlefieldMap WaterBridgeShowcase(BattlefieldEnvironment environment)
        {
            var field = BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                var (column, row) = hex.ToOffset();
                if (column is < 12 or > 16 || row is < 2 or > 13) return new Tile("clear", 0);
                int depth = row <= 4 ? column - 12 : column switch { 12 => 1, 13 => 3, 14 => 6, 15 => 11, _ => 16 };
                return new Tile("water", -depth);
            }, environment);
            Hex At(int column, int row) => Hex.FromOffset(column, row);
            field.AddBridge(new BattlefieldBridge("Branching water deck", 8, 1,
                new[] { At(12, 6), At(13, 6), At(14, 6), At(15, 5), At(16, 6), At(14, 7), At(14, 8) },
                new BridgeAccess(At(12, 6), At(11, 5)), new BridgeAccess(At(16, 6), At(17, 5))));
            field.AddBridge(new BattlefieldBridge("Deep water crossing", 6, 2,
                new[] { At(12, 11), At(13, 11), At(14, 11), At(15, 11), At(16, 11) },
                new BridgeAccess(At(12, 11), At(11, 10)), new BridgeAccess(At(16, 11), At(17, 10))));
            return field;
        }

        private void AddUrbanBridges(BattlefieldMap field)
        {
            Hex At(int column, int row) => Hex.FromOffset(column, row);
            field.AddBridge(new BattlefieldBridge("Urban overpass", 5, 2,
                new[] { At(7, 6), At(8, 6), At(9, 6) },
                new BridgeAccess(At(7, 6), At(6, 7)), new BridgeAccess(At(9, 6), At(10, 7))));
            field.AddBridge(new BattlefieldBridge("Building skybridge", 6, 4,
                new[] { At(10, 9), At(11, 9) },
                new BridgeAccess(At(10, 9), At(9, 8), roof: true), new BridgeAccess(At(11, 9), At(12, 10), roof: true)));
        }

        internal static Color32 DepthColor(int inches)
        {
            float fraction = Mathf.Clamp01(inches / 11f);
            return new Color32((byte)Mathf.RoundToInt(Mathf.Lerp(0x82, 0x16, fraction)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(0xC6, 0x2F, fraction)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(0xE5, 0x80, fraction)), 255);
        }

        private void RefreshWater(Hex hex, Tile tile)
        {
            if (tile.TerrainId != "water")
            {
                if (waterViews.Remove(hex, out var removed))
                {
                    if (selectedRenderer == removed) SelectTerrain(hex, null);
                    waterColliders.Remove(removed.GetComponent<MeshCollider>());
                    removed.gameObject.SetActive(false);
                    Destroy(removed.gameObject);
                }
                return;
            }
            waterPlane ??= HexGeometry.CreateMesh(surfaceOnly: true);
            int depth = Mathf.Min(tile.WaterDepth, 11);
            bool rapids = tile.RapidsFlow.HasValue;
            int style = rapids ? 1 : 0;
            if (waterSurfaces[depth, style] == null)
            {
                waterSurfaces[depth, style] = new Material(Resources.Load<Shader>("WaterSurface"));
                waterSurfaces[depth, style].SetColor("_WaterColor", DepthColor(depth));
                waterSurfaces[depth, style].SetTexture("_Border", border);
                SetParallaxMaps(waterSurfaces[depth, style], SurfaceId("water", depth, rapids: rapids));
            }
            if (!waterViews.TryGetValue(hex, out var renderer))
            {
                var surface = new GameObject($"Water surface {hex.ToOffset()}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                surface.layer = TerrainLayer;
                surface.transform.SetParent(terrainRoot.transform, false);
                var collider = surface.GetComponent<MeshCollider>();
                collider.sharedMesh = waterPlane;
                waterColliders.Add(collider);
                renderer = surface.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                waterViews.Add(hex, renderer);
            }
            var (x, z) = hex.ToPlane();
            renderer.transform.localPosition = new Vector3((float)x, tile.WaterSurface * ElevationStep, (float)z);
            renderer.transform.localScale = new Vector3(1, Mathf.Max(1, tile.WaterDepth) * ElevationStep, 1);
            int edgeMask = 0;
            if (tile.WaterDepth > 0)
                for (int side = 0; side < 6; side++)
                    if (!map.Contains(hex.Neighbor((HexDirection)side))) edgeMask |= 1 << side;
            if (edgeMask != 0 && !waterEdges.ContainsKey(edgeMask))
                waterEdges.Add(edgeMask, HexGeometry.CreateMesh(surfaceOnly: true, waterEdgeMask: edgeMask));
            renderer.GetComponent<MeshFilter>().sharedMesh = edgeMask == 0 ? waterPlane : waterEdges[edgeMask];
            var material = waterSurfaces[depth, style];
            if (renderer == selectedRenderer) selectedTerrainOriginal = material;
            renderer.sharedMaterial = material;
            bounds.Encapsulate(renderer.bounds);
        }

        private void SetWaterSelection(MeshRenderer renderer, bool selectedWater)
        {
            urbanTint ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(urbanTint);
            urbanTint.SetFloat("_Selected", selectedWater ? 1 : 0);
            renderer.SetPropertyBlock(urbanTint);
        }

        private MeshRenderer BridgeDeckRenderer(Hex hex, int level) =>
            map.LiveBridgeAt(hex, level) is { } bridge && bridgeVolumes.TryGetValue((bridge, hex), out var renderer) ? renderer : null;

        private void CreateBridgeVolumes()
        {
            bridgeVolumes.Clear();
            bridgeColliders.Clear();
            if (map.Bridges.Count == 0) return;
            foreach (var bridge in map.Bridges)
            foreach (var hex in bridge.Footprint)
            {
                var renderer = CreateStreetRenderer($"{bridge.Name} {hex.ToOffset()}", hex, bridge.DeckLevel,
                    BridgeStreetPorts(bridge, hex), deck: true);
                var deck = renderer.gameObject;
                deck.layer = TerrainLayer;
                var collider = deck.AddComponent<MeshCollider>();
                collider.sharedMesh = deck.GetComponent<MeshFilter>().sharedMesh;
                bridgeColliders.Add(collider);
                bridgeVolumes.Add((bridge, hex), renderer);
                bounds.Encapsulate(renderer.bounds);
            }
        }

        private void OnBridgeChanged(BattlefieldBridge bridge)
        {
            foreach (var hex in bridge.Footprint)
                if (bridgeVolumes.TryGetValue((bridge, hex), out var renderer))
                {
                    if (bridge.Collapsed)
                    {
                        if (selectedRenderer == renderer) SelectTerrain(hex, null);
                        renderer.gameObject.SetActive(false);
                    }
                    else
                    {
                        urbanTint ??= new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(urbanTint);
                        urbanTint.SetFloat("_Condition", (float)bridge.Cf / bridge.MaxCf);
                        renderer.SetPropertyBlock(urbanTint);
                    }
                }
            if (bridge.Collapsed)
                foreach (var access in bridge.Accesses)
                    if (approachRenderers.TryGetValue((bridge, access), out var ramp) &&
                        (access.Roof || !Mathf.Approximately(ramp.transform.localPosition.y, bridge.DeckLevel * ElevationStep))) ramp.gameObject.SetActive(false);
            if (bridge.Collapsed)
                foreach (var piece in units.Visuals)
                    if (bridge.Footprint.Contains(piece.State.Position) ||
                        bridge.Accesses.Any(access => access.Approach.Equals(piece.State.Position)))
                        RestOnBridgeSurface(piece, reset: true);
            Physics.SyncTransforms();
            hud.Inspect(Describe(previousHover), Describe(selected));
        }

        private void RestOnBridgeSurface(UnitPiece piece, bool reset = false)
        {
            if (piece == null || piece.State.Airborne || piece.State.Carrier != null || piece.State.IsDestroyed) return;
            var state = piece.State;
            float level = state.LevelOn(map[state.Position]) * ElevationStep;
            float surface = RampRestHeight(state.Position, level);
            if (!reset && !state.OnBridgeDeck && Mathf.Approximately(surface, level)) return;
            var point = piece.transform.localPosition;
            point.y = surface;
            piece.transform.localPosition = point;
            if (state.Definition.Profile.IsVtol) piece.SetFlightHeight(surface);
        }

        private void RefreshBridgeUnitPosition(UnitState state)
        {
            units.ShowPassengerChange(state, map);
            if (map.Bridges.Count == 0) return;
            RestOnBridgeSurface(units.Find(state));
            Physics.SyncTransforms();
        }

        private string DescribeBridge(Hex hex)
        {
            var spans = map.BridgesAt(hex);
            string description = "";
            for (int i = 0; i < spans.Count; i++)
            {
                var bridge = spans[i];
                description += bridge.Collapsed ? $" · {bridge.Name} collapsed, CF 0/{bridge.MaxCf}" :
                    $" · {bridge.Name}, deck {bridge.DeckLevel}, CF {bridge.Cf}/{bridge.MaxCf}, size limit {bridge.MaximumSize}";
            }
            return description;
        }

        private void DisposeBridgeMaterials()
        {
            foreach (var material in waterSurfaces) Destroy(material);
            Destroy(waterPlane);
            foreach (var edge in waterEdges.Values) Destroy(edge);
        }
    }
}
