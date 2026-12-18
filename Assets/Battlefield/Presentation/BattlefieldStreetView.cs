using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private StreetTileLibrary.TileMesh[] streetMeshes;
        private Texture2D streetPaint;
        private readonly Dictionary<(Mesh Deck, string Grade), Mesh> rampMeshes = new();
        private readonly Dictionary<(BattlefieldBridge Span, BridgeAccess Access), MeshRenderer> approachRenderers = new();
        private Material streetMaterial, streetDeckMaterial;
        private readonly Dictionary<Hex, (int Ports, int Level)> streetLayout = new();
        private readonly HashSet<int> generatedStreetVariants = new();

        internal void ShowStreetFixture() => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.Streets);

        private static BattlefieldMap StreetFixture(BattlefieldEnvironment environment) =>
            BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                var (column, row) = hex.ToOffset();
                if (row is 12 or 13 && column is >= 3 and <= 19)
                    return new Tile("water", (column % 4) switch { 0 => 0, 1 => -1, 2 => -3, _ => -12 });
                return new Tile(column % 5 == 0 ? "rough" : row % 4 == 0 ? "woods" : "clear", 0);
            }, environment);

        private void CreateStreets()
        {
            streetLayout.Clear();
            approachRenderers.Clear();
            if (fixture is BattlefieldFixture.Streets or BattlefieldFixture.StreetShowcase)
                for (int i = 0; i < StreetTiles.Variants.Count; i++)
                {
                    var hex = Hex.FromOffset(3 + 4 * (i % 5), 4 + 4 * (i / 5));
                    int ports = StreetTiles.Variants[i];
                    if (fixture == BattlefieldFixture.StreetShowcase) ports = StreetTiles.Rotate(ports, i % 6);
                    AddStreet(hex, ports, map[hex].SurfaceElevation);
                    for (int side = 0; side < 6; side++)
                        if ((ports & (1 << side)) != 0)
                        {
                            var neighbor = hex.Neighbor((HexDirection)side);
                            AddStreet(neighbor, 1 << ((side + 3) % 6), map[neighbor].SurfaceElevation);
                        }
                }

            foreach (var pair in streetLayout)
            {
                var hex = pair.Key;
                var road = pair.Value;
                var renderer = CreateStreetRenderer($"Street {hex.ToOffset()}", hex, road.Level, road.Ports, deck: false);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            foreach (var bridge in map.Bridges)
                foreach (var access in bridge.Accesses)
                {
                    var tile = map[access.Approach];
                    int level = access.Roof ? tile.Elevation + tile.BuildingHeight : tile.SurfaceElevation;
                    int side = SideTo(access.Approach, access.Deck);
                    int rise = bridge.DeckLevel - level;
                    var renderer = CreateStreetRenderer($"Street {access.Approach.ToOffset()}", access.Approach,
                        level, StraightPorts(side), deck: true, rises: EntranceGrade(side, rise));
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    approachRenderers.Add((bridge, access), renderer);
                    bounds.Encapsulate(renderer.bounds);
                }
        }

        private void AddStreet(Hex hex, int ports, int level)
        {
            if (streetLayout.TryGetValue(hex, out var previous)) ports |= previous.Ports;
            streetLayout[hex] = (ports, level);
        }

        private static int SideTo(Hex from, Hex to)
        {
            for (int side = 0; side < 6; side++)
                if (from.Neighbor((HexDirection)side).Equals(to)) return side;
            throw new System.ArgumentException("Street portals must connect adjacent hexes.");
        }

        internal static int BridgeStreetPorts(BattlefieldBridge bridge, Hex hex)
        {
            int ports = 0;
            for (int side = 0; side < 6; side++)
                if (bridge.Footprint.Contains(hex.Neighbor((HexDirection)side))) ports |= 1 << side;
            foreach (var access in bridge.Accesses)
                if (access.Deck.Equals(hex)) ports |= 1 << SideTo(hex, access.Approach);
            return ports;
        }

        private static int StraightPorts(int side) => (1 << side) | (1 << ((side + 3) % 6));

        private MeshRenderer CreateStreetRenderer(string label, Hex hex, int level, int ports, bool deck, int[] rises = null)
        {
            LoadStreetMaterials();
            var (variant, rotation) = StreetTiles.Resolve(ports);
            var shape = streetMeshes[variant];
            if (shape == null)
            {
                var builder = new StreetMeshBuilder();
                StreetTiles.Fallback(StreetTiles.Variants[variant], builder);
                shape = streetMeshes[variant] = builder.Build(StreetTiles.Variants[variant], $"Native street {variant + 1:00}");
                generatedStreetVariants.Add(variant);
            }
            var item = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(terrainRoot.transform, false);
            var (x, z) = hex.ToPlane();
            item.transform.SetLocalPositionAndRotation(new Vector3((float)x, level * ElevationStep, (float)z),
                Quaternion.Euler(0, rotation * 60, 0));
            item.GetComponent<MeshFilter>().sharedMesh = deck ? GradeDeck(shape.Deck, rotation, rises) : shape.Surface;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = deck ? streetDeckMaterial : streetMaterial;
            return renderer;
        }

        private static int[] EntranceGrade(int side, int rise)
        {
            var sides = new int[6];
            sides[side] = Mathf.Max(0, rise);
            return sides;
        }

        private Mesh GradeDeck(Mesh source, int rotation, int[] rises)
        {
            if (rises == null || !rises.Any(rise => rise > 0)) return source;
            var local = new int[6];
            for (int side = 0; side < 6; side++) local[side] = rises[(side + rotation) % 6];
            var key = (source, string.Join(",", local));
            if (rampMeshes.TryGetValue(key, out var mesh)) return mesh;
            mesh = Instantiate(source);
            mesh.name = source.name + " graded";
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                int portal = 0;
                float along = 0;
                for (int side = 0; side < local.Length; side++)
                {
                    float projection = Vector3.Dot(vertices[i], StreetTiles.Direction(side));
                    if (projection <= along) continue;
                    portal = side;
                    along = projection;
                }
                // The lower half rises to the higher cell's lip. Keep the original portals, paint and thickness.
                vertices[i].y += Mathf.Clamp01(along / StreetTiles.Apothem) * local[portal] * ElevationStep;
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            rampMeshes.Add(key, mesh);
            return mesh;
        }

        private void LoadStreetMaterials()
        {
            if (streetMeshes != null) return;
            streetMeshes = new StreetTileLibrary.TileMesh[StreetTiles.Variants.Count];
            var library = Resources.Load<StreetTileLibrary>("Streets/StreetTileLibrary");
            if (library != null)
                foreach (var tile in library.Tiles)
                {
                    var (variant, rotation) = StreetTiles.Resolve(tile.Ports);
                    if (rotation == 0 && tile.Surface != null && tile.Deck != null) streetMeshes[variant] = tile;
                }
            streetPaint = PaintStreetTexture();
            var shader = Resources.Load<Shader>("StreetSurface");
            streetMaterial = new Material(shader) { name = "Street paint" };
            streetMaterial.SetTexture("_Brush", streetPaint);
            if (StaticTerrainInstalled)
            {
                SetParallaxMaps(streetMaterial, "Paved");
                streetMaterial.EnableKeyword("TERRAIN_PARALLAX");
            }
            streetMaterial.SetTexture("_Border", border);
            streetMaterial.SetColor("_SelectionColor", PrototypeHud.Amber);
            streetDeckMaterial = new Material(streetMaterial) { name = "Bridge deck paint" };
            streetDeckMaterial.SetFloat("_Street", 0);
            streetDeckMaterial.SetFloat("_ZWrite", 1);
            streetDeckMaterial.SetFloat("_Offset", -1);
        }

        private static Texture2D PaintStreetTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
                { name = "Seamless street brush", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) * Mathf.PI * 2 / size;
                float v = (y + 0.5f) * Mathf.PI * 2 / size;
                float strokes = 0.045f * Mathf.Sin(3 * u + 2 * v + 0.7f * Mathf.Sin(2 * v)) +
                    0.022f * Mathf.Cos(7 * v - 2 * u) + 0.014f * Mathf.Sin(13 * v + 5 * u);
                byte tone = (byte)Mathf.RoundToInt(242 + 170 * strokes);
                pixels[y * size + x] = new Color32(tone, tone, tone, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void SetDeckSelection(MeshRenderer renderer, bool selectedDeck)
        {
            urbanTint ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(urbanTint);
            urbanTint.SetFloat("_Selected", selectedDeck ? 1 : 0);
            renderer.SetPropertyBlock(urbanTint);
        }

        private void DisposeStreets()
        {
            foreach (int index in generatedStreetVariants)
            {
                Destroy(streetMeshes[index].Surface);
                Destroy(streetMeshes[index].Deck);
            }
            foreach (var mesh in rampMeshes.Values) Destroy(mesh);
            Destroy(streetPaint);
            Destroy(streetMaterial);
            Destroy(streetDeckMaterial);
        }
    }
}
