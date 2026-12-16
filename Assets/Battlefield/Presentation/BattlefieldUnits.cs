using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class BattlefieldUnits
    {
        private readonly UnitDefinition atlas = PrototypeUnitData.Load();
        private readonly UnitDefinition jumpingAtlas;
        private readonly Mesh[] atlasMeshes = new Mesh[4];
        private readonly Mesh baseMesh;
        private readonly Material allied, enemy, body, front, selection, targetRim;
        private readonly Material ghostTeam, ghostBody, ghostFront;
        private readonly List<UnitPiece> visuals = new();
        private GameObject root;
        private UnitRoster roster;
        private UnitPiece selected;
        private int pickingLayerForUnits;

        internal BattlefieldUnits(Mesh baseMesh, Shader shader)
        {
            this.baseMesh = baseMesh;
            jumpingAtlas = new UnitDefinition(atlas.Id, atlas.DisplayName, atlas.GroundMove, atlas.Profile, jumpMove: 8);
            allied = Paint(shader, new Color32(0x52, 0x89, 0xCB, 255));
            enemy = Paint(shader, new Color32(0xC9, 0x52, 0x52, 255));
            body = Paint(shader, new Color32(0x8C, 0x96, 0x9F, 255));
            front = Paint(shader, new Color32(0xEB, 0xE9, 0xE4, 255));
            selection = Paint(shader, PrototypeHud.Amber);
            targetRim = Paint(shader, HudWidgets.Damage);
            ghostTeam = GhostMaterial(allied);
            ghostBody = GhostMaterial(body);
            ghostFront = GhostMaterial(front);
            for (int i = 0; i < atlasMeshes.Length; i++)
            {
                atlasMeshes[i] = Resources.Load<Mesh>($"Units/{atlas.Id}/LOD{i}");
                if (atlasMeshes[i] == null) { atlasMeshes = null; break; }
            }
        }

        internal BattleTurn Turn { get; private set; }

        internal bool HasModels => atlasMeshes != null;
        internal UnitPiece Selected => selected;
        internal IReadOnlyList<UnitPiece> Visuals => visuals;

        internal void Reset(Transform parent, BattlefieldMap map, float elevationStep, int benchmarkCount, int pickingLayer, int elevationTestStart)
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
            Turn = new BattleTurn(roster, 1u, sprintingEnabled: true);
            visuals.Clear();
            selected = null;

            if (benchmarkCount == 0)
            {
                int alliedColumn = elevationTestStart == 0 ? map.Width / 2 - 2 : 9 + elevationTestStart;
                Place(alliedColumn, 7, 0, map, elevationStep);
                Place(map.Width / 2 + 2, 9, 3, map, elevationStep);
                if (map.Width == (int)MapSize.Small)
                {
                    Place(14, 8, 2, map, elevationStep, HexDirection.NorthWest);
                    Place(14, 7, 5, map, elevationStep, HexDirection.SouthWest);
                }
                return;
            }

            for (int i = 0; i < benchmarkCount; i++)
            {
                // Keep the camera and distribution fixed across all benchmark runs.
                Place(4 + 2 * (i % 20), 2 + 3 * (i / 20), i, map, elevationStep);
            }
        }

        private void Place(int column, int row, int index, BattlefieldMap map, float elevationStep, HexDirection? facing = null)
        {
            var hex = Hex.FromOffset(column, row);
            Team team = index % 2 == 0 ? Team.Allied : Team.Enemy;
            bool jumps = map.Width != (int)MapSize.Small || index == 2 || index == 5;
            string pilot = index switch { 0 => "Vale", 2 => "Reed", 3 => "Kestrel", 5 => "Quinn", _ => "Pilot" };
            if (!roster.TryPlace(jumps ? jumpingAtlas : atlas, team, hex, facing ?? (HexDirection)(index % 6),
                out var state, pilotName: pilot))
                throw new System.InvalidOperationException($"Could not place test unit at {column},{row}.");
            var piece = new GameObject(index == 0 || index == 3 ? $"{team} Atlas" : $"{team} Atlas {index}").AddComponent<UnitPiece>();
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

        internal void MarkTarget(UnitPiece piece, bool marked)
        {
            if (piece != null) piece.SetTargeted(marked ? targetRim : null);
        }

        internal string MovementReason(MovementMode mode) => roster.MovementReason(selected != null ? selected.State : null, mode);
        internal MovementPlan BeginMovement(MovementMode mode) => roster.BeginMovement(selected != null ? selected.State : null, mode);

        internal UnitPiece CreateGhost(Transform parent, UnitState unit)
        {
            var ghost = new GameObject("Destination preview").AddComponent<UnitPiece>();
            ghost.transform.SetParent(parent, false);
            ghost.Initialize(unit, atlasMeshes, baseMesh, ghostTeam, ghostBody, ghostFront, selection, ghost: true);
            return ghost;
        }

        internal void Dispose()
        {
            foreach (var material in new[] { allied, enemy, body, front, selection, targetRim, ghostTeam, ghostBody, ghostFront })
                Object.Destroy(material);
        }

        private static Material GhostMaterial(Material source)
        {
            var material = new Material(source) { renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 2 };
            Color color = source.GetColor("_BaseColor");
            color.a = 0.5f;
            material.SetColor("_BaseColor", color);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Surface", 1);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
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
