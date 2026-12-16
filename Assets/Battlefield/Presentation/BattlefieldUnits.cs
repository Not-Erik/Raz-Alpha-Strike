using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class BattlefieldUnits
    {
        private readonly UnitDefinition atlas = new UnitDefinition("atlas", "Atlas");
        private readonly Mesh[] atlasMeshes = new Mesh[4];
        private readonly Mesh baseMesh;
        private readonly Material allied, enemy, body, front, selection;
        private readonly List<UnitPiece> visuals = new();
        private GameObject root;
        private UnitRoster roster;
        private UnitPiece selected;
        private int pickingLayerForUnits;

        internal BattlefieldUnits(Mesh baseMesh, Shader shader)
        {
            this.baseMesh = baseMesh;
            allied = Paint(shader, new Color32(0x52, 0x89, 0xCB, 255));
            enemy = Paint(shader, new Color32(0xC9, 0x52, 0x52, 255));
            body = Paint(shader, new Color32(0x8C, 0x96, 0x9F, 255));
            front = Paint(shader, new Color32(0xEB, 0xE9, 0xE4, 255));
            selection = Paint(shader, PrototypeHud.Amber);
            for (int i = 0; i < atlasMeshes.Length; i++)
            {
                atlasMeshes[i] = Resources.Load<Mesh>($"Units/{atlas.Id}/LOD{i}");
                if (atlasMeshes[i] == null) { atlasMeshes = null; break; }
            }
        }

        internal bool HasModels => atlasMeshes != null;
        internal UnitPiece Selected => selected;
        internal IReadOnlyList<UnitPiece> Visuals => visuals;

        internal void Reset(Transform parent, BattlefieldMap map, float elevationStep, int benchmarkCount, int pickingLayer)
        {
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
            root = new GameObject("Units");
            root.transform.SetParent(parent, false);
            pickingLayerForUnits = pickingLayer;
            roster = new UnitRoster(map);
            visuals.Clear();
            selected = null;

            if (benchmarkCount == 0)
            {
                Place(map.Width / 2 - 2, 7, 0, map, elevationStep);
                Place(map.Width / 2 + 2, 9, 3, map, elevationStep);
                return;
            }

            for (int i = 0; i < benchmarkCount; i++)
            {
                // Keep the camera and distribution fixed across all benchmark runs.
                Place(4 + 2 * (i % 20), 2 + 3 * (i / 20), i, map, elevationStep);
            }
        }

        private void Place(int column, int row, int index, BattlefieldMap map, float elevationStep)
        {
            var hex = Hex.FromOffset(column, row);
            Team team = index % 2 == 0 ? Team.Allied : Team.Enemy;
            if (!roster.TryPlace(atlas, team, hex, (HexDirection)(index % 6), out var state))
                throw new System.InvalidOperationException($"Could not place test unit at {column},{row}.");
            var piece = new GameObject($"{team} Atlas").AddComponent<UnitPiece>();
            piece.gameObject.layer = pickingLayerForUnits;
            piece.transform.SetParent(root.transform, false);
            var (x, z) = hex.ToPlane();
            piece.transform.localPosition = new Vector3((float)x, map[hex].Elevation * elevationStep, (float)z);
            piece.Initialize(state, atlasMeshes, baseMesh, team == Team.Allied ? allied : enemy, body, front, selection);
            visuals.Add(piece);
        }

        internal void Select(UnitPiece unit)
        {
            if (!roster.Select(unit != null ? unit.State : null)) return;
            if (selected != null) selected.SetSelected(false);
            selected = unit;
            if (selected != null) selected.SetSelected(true);
        }

        internal string Describe()
        {
            if (selected == null) return null;
            var state = selected.State;
            var (column, row) = state.Position.ToOffset();
            string model = HasModels ? "" : "\nPrivate model missing";
            return $"{state.Definition.DisplayName}  /  {state.Team}\nHex ({column}, {row})  /  {state.Facing}{model}";
        }

        internal void Dispose()
        {
            foreach (var material in new[] { allied, enemy, body, front, selection })
                Object.Destroy(material);
        }

        private static Material Paint(Shader shader, Color color)
        {
            var material = new Material(shader) { enableInstancing = true };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.15f);
            return material;
        }
    }
}
