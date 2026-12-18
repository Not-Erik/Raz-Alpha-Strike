using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private StreetTileLibrary.TileMesh[] streetMeshes;
        private Texture2D streetPaint;
        private Mesh approachRiser;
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
                    AddStreet(access.Approach, 1 << SideTo(access.Approach, access.Deck), level);
                }

            foreach (var pair in streetLayout)
            {
                var hex = pair.Key;
                var road = pair.Value;
                var renderer = CreateStreetRenderer($"Street {hex.ToOffset()}", hex, road.Level, road.Ports, deck: false);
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

        private MeshRenderer CreateStreetRenderer(string label, Hex hex, int level, int ports, bool deck)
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
            item.GetComponent<MeshFilter>().sharedMesh = deck ? shape.Deck : shape.Surface;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = deck ? streetDeckMaterial : streetMaterial;
            return renderer;
        }

        private void CreateApproachRiser(Transform deck, BattlefieldBridge bridge, BridgeAccess access)
        {
            var tile = map[access.Approach];
            int approachLevel = access.Roof ? tile.Elevation + tile.BuildingHeight : tile.SurfaceElevation;
            if (approachLevel == bridge.DeckLevel) return;

            approachRiser ??= CreateRiser();
            var riser = new GameObject("Street grade face", typeof(MeshFilter), typeof(MeshRenderer));
            riser.transform.SetParent(deck, false);
            int side = SideTo(access.Deck, access.Approach);
            var direction = StreetTiles.Direction(side);
            float lower = (Mathf.Min(approachLevel, bridge.DeckLevel) - bridge.DeckLevel) * ElevationStep;
            riser.transform.localPosition = deck.InverseTransformDirection(direction) * StreetTiles.Apothem + Vector3.up * lower;
            riser.transform.localRotation = Quaternion.Inverse(deck.localRotation) * Quaternion.Euler(0, side * 60, 0);
            riser.transform.localScale = new Vector3(1, Mathf.Abs(approachLevel - bridge.DeckLevel) * ElevationStep, 1);
            riser.GetComponent<MeshFilter>().sharedMesh = approachRiser;
            riser.GetComponent<MeshRenderer>().sharedMaterial = streetDeckMaterial;
        }

        private static Mesh CreateRiser()
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            Face(-StreetTiles.CurbHalfWidth, -StreetTiles.AsphaltHalfWidth, StreetTiles.Curb);
            Face(-StreetTiles.AsphaltHalfWidth, StreetTiles.AsphaltHalfWidth, StreetTiles.Asphalt);
            Face(StreetTiles.AsphaltHalfWidth, StreetTiles.CurbHalfWidth, StreetTiles.Curb);
            var mesh = new Mesh { name = "Street grade face" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            void Face(float left, float right, Color32 color)
            {
                int i = vertices.Count;
                var corners = new[] { new Vector3(left, 0, 0), new Vector3(right, 0, 0),
                    new Vector3(right, 1, 0), new Vector3(left, 1, 0) };
                vertices.AddRange(corners);
                vertices.AddRange(corners);
                for (int corner = 0; corner < 8; corner++) colors.Add(color);
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i + 4, i + 6, i + 5, i + 4, i + 7, i + 6 });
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
            Destroy(approachRiser);
            Destroy(streetPaint);
            Destroy(streetMaterial);
            Destroy(streetDeckMaterial);
        }
    }
}
