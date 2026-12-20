using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class MapPreviewImage : MonoBehaviour
    {
        private Texture2D texture;

        internal float Draw(RawImage image, BattlefieldMap board, MissionDefinition mission, IReadOnlyList<MissionSite> sites,
            int allied, int enemy, IReadOnlyList<MissionPlacement> placement = null, bool showExits = false)
        {
            const int width = 560;
            double worldWidth = (board.Width - 1) * 1.5 + 2.2;
            double worldHeight = board.Height * System.Math.Sqrt(3) + 1;
            int height = Mathf.Clamp(Mathf.RoundToInt((float)(width * worldHeight / worldWidth)), 1, 650);
            if (texture == null || texture.height != height)
            {
                if (texture != null) Destroy(texture);
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                image.texture = texture;
            }
            var markers = new Dictionary<Hex, int>();
            var entries = new Dictionary<Hex, int>();
            var exits = new Dictionary<Hex, int>();
            if (mission != null)
            {
                foreach (var side in new[] { Team.Allied, Team.Enemy })
                {
                    int count = side == Team.Allied ? allied : enemy;
                    int bit = 1 << (int)side;
                    var actual = placement == null ? null : System.Linq.Enumerable.Where(placement, item => item.Side == side);
                    var plans = new HashSet<MissionDeployment>();
                    if (actual != null)
                        foreach (var item in actual) { plans.Add(item.Deployment); Mark(entries, item.Hex, bit); }
                    if (plans.Count == 0)
                        for (int slot = 0; slot < Mathf.Max(1, count); slot++) plans.Add(mission.Deployment(side, slot - 1, count));
                    foreach (var plan in plans)
                        foreach (var hex in MissionBoard.DeploymentCells(board, mission, side, plan, sites))
                            Mark(markers, hex, bit);
                    if (!showExits) continue;
                    foreach (var edge in (HomeEdge[])System.Enum.GetValues(typeof(HomeEdge)))
                    {
                        bool enabled = false;
                        for (int turn = 1; turn <= mission.TurnLimit; turn++) enabled |= mission.CanExit(side, edge, turn);
                        if (!enabled) continue;
                        foreach (var hex in MissionBattle.DeploymentCells(board, new MissionDeployment(edge, 1)))
                            Mark(exits, hex, bit);
                    }
                }
            }
            else
                for (int column = 0; column < board.Width; column++)
                    foreach (var (row, bit) in new[] { (3, 1), (13, 2) }) markers[Hex.FromOffset(column, row)] = bit;
            var objectives = new HashSet<Hex>();
            foreach (var site in sites) if (!site.Hidden) objectives.Add(site.Hex);

            var colors = new Dictionary<Hex, Color>();
            for (int row = 0; row < board.Height; row++)
            for (int column = 0; column < board.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                var tile = board[hex];
                Color color = board.LiveBridgeAt(hex) != null ? new Color(.72f, .63f, .45f) :
                    board.BuildingAt(hex) != null ? new Color(.53f, .56f, .60f) : Terrain(tile);
                if (markers.TryGetValue(hex, out int marker))
                    color = Color.Lerp(color, SideColor(marker), .45f);
                if (objectives.Contains(hex)) color = new Color(.83f, .64f, .31f);
                colors.Add(hex, color);
            }

            var pixels = new Color32[width * height];
            var blank = new Color(.12f, .13f, .15f);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double planeX = (x + .5) / width * worldWidth - 1.1;
                double planeZ = (y + .5) / height * worldHeight - 1.1;
                var hex = Hex.FromPlane(planeX, planeZ);
                if (!colors.TryGetValue(hex, out Color color)) { pixels[y * width + x] = blank; continue; }
                var (hx, hz) = hex.ToPlane();
                double dx = System.Math.Abs(planeX - hx), dz = System.Math.Abs(planeZ - hz);
                bool seam = dz > .78 || dx * .866 + dz * .5 > .78;
                if (seam && exits.TryGetValue(hex, out int exit)) color = Color.Lerp(SideColor(exit), Color.white, .44f);
                else if (seam) color *= .76f;
                else if (dx * dx + dz * dz < .12 && entries.TryGetValue(hex, out int entry))
                    color = Color.Lerp(SideColor(entry), Color.white, .28f);
                pixels[y * width + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return (float)width / height;

            static void Mark(Dictionary<Hex, int> layer, Hex hex, int bit)
                => layer[hex] = layer.TryGetValue(hex, out int old) ? old | bit : bit;

            static Color SideColor(int side) => side == 1 ? new Color(.22f, .54f, .87f) :
                side == 2 ? new Color(.83f, .28f, .29f) : new Color(.60f, .40f, .67f);
        }

        private static Color Terrain(Tile tile)
        {
            var color = tile.TerrainId switch
            {
                "water" => Color.Lerp(new Color(.51f, .78f, .90f), new Color(.09f, .18f, .50f), tile.WaterDepth / 11f),
                "paved" or "rails" => new Color(.35f, .40f, .46f),
                "woods" or "light-woods" or "heavy-woods" or "ultra-woods" or "light-jungle" or "heavy-jungle" or "ultra-jungle" =>
                    new Color(.23f, .42f, .26f),
                "ice" or "thin-ice" or "snow" or "tundra" => new Color(.69f, .80f, .83f),
                "sand" or "quicksand" => new Color(.73f, .63f, .43f),
                "magma-crust" or "magma-liquid" => new Color(.74f, .34f, .23f),
                "swamp" or "mud" => new Color(.35f, .40f, .28f),
                "clear" or "planted-fields" => new Color(.49f, .57f, .38f),
                _ => new Color(.54f, .47f, .39f)
            };
            return tile.TerrainId == "water" ? color : color * (.82f + tile.Elevation * .11f);
        }

        private void OnDestroy() { if (texture != null) Destroy(texture); }
    }
}
