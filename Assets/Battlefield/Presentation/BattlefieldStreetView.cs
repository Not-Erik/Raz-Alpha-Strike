using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private StreetTileLibrary.TileMesh[] streetMeshes;
        private Texture2D streetPaint;
        private readonly Dictionary<int, Mesh> rampMeshes = new();
        private readonly Dictionary<Hex, (int Side, int Rise)> approaches = new();
        private readonly Dictionary<Hex, MeshRenderer> approachRenderers = new();
        private Material streetMaterial, streetDeckMaterial;
        private readonly Dictionary<Hex, (int Ports, int Level)> streetLayout = new();
        private readonly HashSet<int> generatedStreetVariants = new();
        private readonly Dictionary<Hex, MeshRenderer> streetRenderers = new();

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
            streetRenderers.Clear();
            approaches.Clear();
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

            foreach (var bridge in map.Bridges)
                foreach (var access in bridge.Accesses)
                {
                    var tile = map[access.Approach];
                    int level = access.Roof ? tile.Elevation + tile.BuildingHeight : tile.SurfaceElevation;
                    int side = SideTo(access.Approach, access.Deck);
                    approaches.Add(access.Approach, (side, bridge.DeckLevel - level));
                    AddStreet(access.Approach, StraightPorts(side), level);
                }

            foreach (var pair in streetLayout)
            {
                var hex = pair.Key;
                var road = pair.Value;
                bool approach = approaches.TryGetValue(hex, out var ramp);
                var renderer = CreateStreetRenderer($"Street {hex.ToOffset()}", hex, road.Level, road.Ports, deck: approach,
                    ramp: approach ? ramp : null);
                if (approach && ramp.Rise != 0)
                {
                    approachRenderers.Add(hex, renderer);
                    bounds.Encapsulate(renderer.bounds);
                }
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                streetRenderers.Add(hex, renderer);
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

        internal static int BridgeStreetPorts(BattlefieldMap map, BattlefieldBridge bridge, Hex hex)
        {
            int ports = 0;
            for (int side = 0; side < 6; side++)
                if (map.BridgeAt(hex.Neighbor((HexDirection)side)) == bridge) ports |= 1 << side;
            foreach (var access in bridge.Accesses)
                if (access.Deck.Equals(hex)) ports |= 1 << SideTo(hex, access.Approach);
            return ports;
        }

        private static int StraightPorts(int side) => (1 << side) | (1 << ((side + 3) % 6));

        private MeshRenderer CreateStreetRenderer(string label, Hex hex, int level, int ports, bool deck, (int Side, int Rise)? ramp = null)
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
            bool graded = ramp.HasValue && ramp.Value.Rise != 0;
            if (graded) rotation = ramp.Value.Side;
            item.transform.SetLocalPositionAndRotation(new Vector3((float)x, level * ElevationStep, (float)z),
                Quaternion.Euler(0, rotation * 60, 0));
            item.GetComponent<MeshFilter>().sharedMesh = graded ? RampMesh(ramp.Value.Rise) : deck ? shape.Deck : shape.Surface;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = deck ? streetDeckMaterial : streetMaterial;
            return renderer;
        }

        private Mesh RampMesh(int rise)
        {
            if (rampMeshes.TryGetValue(rise, out var mesh)) return mesh;
            var builder = new StreetMeshBuilder();
            AddStrip(-StreetTiles.CurbHalfWidth, -StreetTiles.AsphaltHalfWidth, StreetTiles.Curb);
            AddStrip(-StreetTiles.AsphaltHalfWidth, StreetTiles.AsphaltHalfWidth, StreetTiles.Asphalt);
            AddStrip(StreetTiles.AsphaltHalfWidth, StreetTiles.CurbHalfWidth, StreetTiles.Curb);
            var tile = builder.Build(StraightPorts(0), $"Straight bridge ramp {rise:+0;-0}");
            Destroy(tile.Surface);
            return rampMeshes[rise] = tile.Deck;

            void AddStrip(float left, float right, Color32 color)
            {
                builder.Quad(new Vector3(left, 0, -StreetTiles.Apothem), new Vector3(right, 0, -StreetTiles.Apothem),
                    new Vector3(right, 0, 0), new Vector3(left, 0, 0), color);
                // The two half ramps meet at the edge, between the authoritative center elevations.
                float edge = rise * ElevationStep * 0.5f;
                builder.Quad(new Vector3(left, 0, 0), new Vector3(right, 0, 0),
                    new Vector3(right, edge, StreetTiles.Apothem), new Vector3(left, edge, StreetTiles.Apothem), color);
            }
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
            streetMaterial.SetTexture("_Border", border);
            streetMaterial.SetColor("_SelectionColor", PrototypeHud.Amber);
            streetDeckMaterial = new Material(streetMaterial) { name = "Bridge deck paint" };
            streetDeckMaterial.SetFloat("_Street", 0);
            streetDeckMaterial.SetFloat("_ZWrite", 1);
            streetDeckMaterial.SetFloat("_Offset", 0);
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
