using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    // The optional package lives outside this assembly. Only map rebuilds cross its adapter.
    internal sealed class StaticMeadowView : MonoBehaviour
    {
        private BattlefieldMap map;
        private Transform board;
        private Behaviour renderer;
        private MethodInfo replace;
        private PropertyInfo instances, batches;
        private Type cellType;
        private HashSet<Hex> roads;
        private bool showcase, dirty;

        internal int Instances => renderer == null ? 0 : (int)instances.GetValue(renderer);
        internal int Batches => renderer == null ? 0 : (int)batches.GetValue(renderer);
        internal void ShowGrass(bool visible) { if (renderer != null) renderer.enabled = visible; }

        internal void Bind(Behaviour meadowRenderer, BattlefieldMap source, Transform frame, bool showcaseMap, HashSet<Hex> roadFootprint)
        {
            renderer = meadowRenderer;
            map = source;
            board = frame;
            showcase = showcaseMap;
            roads = roadFootprint;
            var type = renderer.GetType();
            replace = type.GetMethod("ReplaceCells");
            instances = type.GetProperty("InstanceCount");
            batches = type.GetProperty("BatchCount");
            cellType = replace.GetParameters()[0].ParameterType.GetGenericArguments()[0];
            map.TerrainChanged += MarkDirty;
            Refresh();
        }

        private void MarkDirty(Hex _) => dirty = true;
        private void LateUpdate() { if (dirty) Refresh(); }
        private void OnDestroy() { if (map != null) map.TerrainChanged -= MarkDirty; }

        internal static bool Desert(bool showcase, Hex hex) => showcase && hex.ToOffset().Column >= 37;

        internal static bool Eligible(BattlefieldMap field, Hex hex, bool showcase) =>
            field[hex].TerrainId == "clear" && !Desert(showcase, hex) &&
            field.StructureAt(hex) == null && !field.HasStructureAt(hex);

        private void Refresh()
        {
            dirty = false;
            var points = new List<(Hex Hex, Vector3 Position)>();
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var hex = Hex.FromOffset(column, row);
                if (roads.Contains(hex) || !Eligible(map, hex, showcase)) continue;
                var (x, z) = hex.ToPlane();
                points.Add((hex, board.TransformPoint(new Vector3((float)x,
                    map[hex].Elevation * BattlefieldView.ElevationStep, (float)z))));
            }
            var cells = Array.CreateInstance(cellType, points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                var (hex, position) = points[i];
                cells.SetValue(Activator.CreateInstance(cellType, hex.Q, hex.R, position,
                    Mathf.Sqrt(3) * board.lossyScale.x, board.eulerAngles.y + 90), i);
            }
            replace.Invoke(renderer, new object[] { cells, null });
        }
    }
}
