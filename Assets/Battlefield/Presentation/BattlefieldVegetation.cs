using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private const string VegetationRootName = "Terrain vegetation";
        private RazgrizTerrainCatalog vegetationCatalog;
        private Transform vegetationRoot;
        private readonly Dictionary<Hex, (string Id, GameObject Model)> vegetation = new();
        private HashSet<Hex> vegetationObscuringUnits = new();
        private HashSet<Hex> previousVegetationObscuringUnits = new();

        private void CreateVegetation()
        {
            vegetation.Clear();
            vegetationRoot = null;
            vegetationObscuringUnits.Clear();
            previousVegetationObscuringUnits.Clear();
            vegetationCatalog ??= Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.ResourcePath);
            if (vegetationCatalog?.HasVegetation != true) return;

            // The older Razgriz showcase can supply a hand-placed forest on a woods hex.
            // Leave its holder intact for the showcase's visibility bookkeeping and use one canopy.
            const string legacyPrefix = "Razgriz: ";
            foreach (Transform child in terrainRoot.transform)
            {
                var position = child.localPosition;
                var hex = Hex.FromPlane(position.x, position.z);
                if (child.name.StartsWith(legacyPrefix, System.StringComparison.Ordinal) &&
                    map.Contains(hex) && RazgrizTerrainCatalog.VegetationId(map[hex].TerrainId) != null &&
                    RazgrizTerrainCatalog.IsVegetationModel(child.name[legacyPrefix.Length..]))
                    foreach (var renderer in child.GetComponentsInChildren<Renderer>(true))
                        renderer.forceRenderingOff = true;
            }

            vegetationRoot = new GameObject(VegetationRootName).transform;
            vegetationRoot.SetParent(terrainRoot.transform, false);
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                RefreshVegetation(hex, map[hex], RoundedWoodsAt(hex));
            }
            RefreshVegetationOccupancy();
        }

        private bool RoundedWoodsAt(Hex hex) => editedBoard != null && editedBoard.cells[editedBoard.Index(hex)].roundedWoods;

        private void RefreshVegetation(Hex hex, Tile tile, bool rounded)
        {
            if (vegetationRoot == null) return;
            string id = tile.BuildingHeight == 0 ? RazgrizTerrainCatalog.VegetationId(tile.TerrainId, rounded) : null;
            if (vegetation.TryGetValue(hex, out var view) && view.Id != id)
            {
                view.Model.SetActive(false);
                Destroy(view.Model);
                vegetation.Remove(hex);
                view = default;
            }
            if (id == null) return;
            if (view.Model == null)
            {
                var entry = vegetationCatalog.Find(id);
                if (entry?.prefab == null) return;
                var model = Instantiate(entry.prefab, vegetationRoot);
                model.name = id;
                // Match the horizontal pitch and keep the supplied trunk and canopy proportions.
                model.transform.localScale = Vector3.one * vegetationCatalog.HorizontalScale;
                model.transform.localRotation = RazgrizTerrainCatalog.Rotation(0);
                model.SetActive(!previousVegetationObscuringUnits.Contains(hex));
                view = (id, model);
                vegetation.Add(hex, view);
            }
            var (x, z) = hex.ToPlane();
            view.Model.transform.localPosition = new Vector3((float)x, tile.SurfaceElevation * ElevationStep, (float)z);
        }

        private void RefreshVegetationOccupancy()
        {
            if (vegetation.Count == 0) return;
            vegetationObscuringUnits.Clear();
            foreach (var piece in units.Visuals)
            {
                var state = piece.State;
                if (state.IsDestroyed || state.Withdrawn || state.Carrier != null) continue;
                Hide(state.Position);
                if (animation.Busy)
                {
                    var position = terrainRoot.transform.InverseTransformPoint(piece.transform.position);
                    Hide(Hex.FromPlane(position.x, position.z));
                }
            }
            foreach (var hex in previousVegetationObscuringUnits)
                if (!vegetationObscuringUnits.Contains(hex) && vegetation.TryGetValue(hex, out var view))
                    view.Model.SetActive(true);
            (vegetationObscuringUnits, previousVegetationObscuringUnits) =
                (previousVegetationObscuringUnits, vegetationObscuringUnits);

            void Hide(Hex hex)
            {
                if (vegetation.TryGetValue(hex, out var view) && vegetationObscuringUnits.Add(hex) && view.Model.activeSelf)
                    view.Model.SetActive(false);
            }
        }
    }
}
