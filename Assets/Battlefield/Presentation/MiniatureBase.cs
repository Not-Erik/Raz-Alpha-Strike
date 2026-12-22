using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlphaStrike.Battlefield
{
    internal static class MiniatureBase
    {
        private static Mesh mesh;
        private static readonly Material[] shells = new Material[6];
        private static readonly Material[] faces = new Material[6];
        private static readonly Color32 Allied = new(0x30, 0x5B, 0x91, 255), Enemy = new(0x80, 0x2E, 0x35, 255);

        internal static MeshRenderer Attach(Transform parent, string name, float radius, float thickness, Team? team, bool ghost = false)
        {
            if (mesh == null) mesh = CreateMesh();
            var piece = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = parent.gameObject.layer };
            piece.transform.SetParent(parent, false);
            piece.transform.localScale = new Vector3(radius, thickness, radius);
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.GetComponent<MeshRenderer>();
            SetTeam(renderer, team, ghost);
            if (ghost) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        internal static void SetTeam(MeshRenderer renderer, Team? team, bool ghost = false)
        {
            const int opaqueQueue = (int)RenderQueue.Geometry + 10;
            int index = (team is Team.Allied ? 0 : team is Team.Enemy ? 1 : 2) + (ghost ? 3 : 0);
            var shell = shells[index];
            if (shell == null)
            {
                shell = new Material(Resources.Load<Material>("UnitBodyHeat").shader)
                {
                    name = $"Miniature base shell · {team?.ToString() ?? "Neutral"}",
                    hideFlags = HideFlags.HideAndDontSave,
                    renderQueue = opaqueQueue,
                    enableInstancing = true
                };
                Color color = team switch
                {
                    Team.Allied => new Color32(0x14, 0x28, 0x3D, 255),
                    Team.Enemy => new Color32(0x3D, 0x14, 0x18, 255),
                    _ => new Color32(39, 42, 45, 255)
                };
                color.a = ghost ? .5f : 1f;
                shell.SetColor("_BaseColor", color);
                shell.SetFloat("_Smoothness", .15f);
                if (ghost)
                {
                    shell.SetOverrideTag("RenderType", "Transparent");
                    shell.SetFloat("_Surface", 1);
                    shell.SetFloat("_SrcBlend", (int)BlendMode.SrcAlpha);
                    shell.SetFloat("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    shell.SetFloat("_ZWrite", 0);
                    shell.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    shell.renderQueue = (int)RenderQueue.Transparent + 2;
                }
                shells[index] = shell;
            }

            var face = faces[index];
            if (face == null)
            {
                face = new Material(Resources.Load<Shader>("MiniatureBaseFace"))
                {
                    name = $"Miniature base face · {team?.ToString() ?? "Neutral"}",
                    hideFlags = HideFlags.HideAndDontSave,
                    renderQueue = shell.renderQueue + 1
                };
                Color tint = team is Team.Allied ? Allied : team is Team.Enemy ? Enemy : new Color32(124, 132, 139, 255);
                face.SetColor("_Tint", tint);
                face.SetFloat("_Opacity", ghost ? .5f : 1f);
                faces[index] = face;
            }
            renderer.sharedMaterials = new[] { shell, face };
        }

        private static Mesh CreateMesh()
        {
            const float TopRadius = .93f;
            var positions = new List<Vector3> { Vector3.up };
            var uv = new List<Vector2> { Vector2.zero };
            var shell = new List<int>();
            var front = new List<int>();
            for (int i = 0; i < 6; i++) Point(Corner(i) * TopRadius + Vector3.up, Vector2.zero);
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                shell.AddRange(new[] { 0, next + 1, i + 1 });
                Vector3 a = Corner(i), b = Corner(next);
                Vector3 c = b * TopRadius + Vector3.up, d = a * TopRadius + Vector3.up;
                Quad(a, d, c, b, shell, 0);
                if (i != 1) continue; // The midpoint of the +Z edge follows the unit's displayed forward axis.
                Vector3 outward = (a + b).normalized * .001f;
                Quad(a + outward, d + outward, c + outward, b + outward, front, .16f);
            }
            var result = new Mesh { name = "Shared beveled miniature base", hideFlags = HideFlags.HideAndDontSave };
            result.SetVertices(positions);
            result.SetUVs(0, uv);
            result.subMeshCount = 2;
            result.SetTriangles(shell, 0);
            result.SetTriangles(front, 1);
            result.RecalculateNormals();
            return result;

            void Point(Vector3 position, Vector2 texcoord)
            {
                positions.Add(position);
                uv.Add(texcoord);
            }

            void Quad(Vector3 a, Vector3 d, Vector3 c, Vector3 b, List<int> triangles, float halo)
            {
                int start = positions.Count;
                Add(-halo, -halo);
                Add(-halo, 1 + halo);
                Add(1 + halo, 1 + halo);
                Add(1 + halo, -halo);
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });

                void Add(float x, float y) => Point(Vector3.LerpUnclamped(Vector3.LerpUnclamped(a, b, x),
                    Vector3.LerpUnclamped(d, c, x), y), new Vector2(x, y));
            }

            static Vector3 Corner(int i)
            {
                float angle = i * Mathf.PI / 3f;
                return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
        }
    }
}
