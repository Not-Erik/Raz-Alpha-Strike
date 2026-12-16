using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class UnitPiece : MonoBehaviour
    {
        private MeshRenderer front;
        private MeshRenderer ring;
        private Material normalFront;
        private Material selection;

        public UnitState State { get; private set; }

        public void Initialize(UnitState state, Mesh[] models, Mesh hex, Material team, Material body,
            Material indicator, Material amber, bool ghost = false)
        {
            State = state;
            normalFront = indicator;
            selection = amber;
            Face(state.Facing);

            AddMesh("Team base", hex, team, new Vector3(0, 0.12f, 0), new Vector3(0.80f, 0.12f, 0.80f));
            if (!ghost)
            {
                ring = AddMesh("Selection rim", hex, amber, new Vector3(0, 0.035f, 0), new Vector3(0.89f, 0.03f, 0.89f));
                ring.enabled = false;
            }
            front = AddMesh("Front indicator", hex, indicator, new Vector3(0, 0.15f, 0.56f), new Vector3(0.13f, 0.03f, 0.13f));

            if (models == null)
            {
                AddMesh("Private model unavailable", hex, body, new Vector3(0, 0.62f, 0), new Vector3(0.32f, 0.5f, 0.32f));
            }
            else
            {
                var lod = new LOD[models.Length];
                float[] thresholds = { 0.22f, 0.10f, 0.045f, 0.001f };
                for (int i = 0; i < models.Length; i++)
                {
                    var renderer = AddMesh($"Model LOD{i}", models[i], body, Vector3.up * 0.12f, Vector3.one);
                    lod[i] = new LOD(thresholds[i], new Renderer[] { renderer });
                }
                var group = gameObject.AddComponent<LODGroup>();
                group.SetLODs(lod);
                group.RecalculateBounds();
            }

            if (ghost) return;
            var collider = gameObject.AddComponent<BoxCollider>();
            collider.center = Vector3.up * 0.72f;
            collider.size = new Vector3(1.15f, 1.44f, 1.15f);
        }

        internal void ShowVisuals(bool visible)
        {
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.SetActive(visible);
        }

        internal void Face(HexDirection direction) => transform.localRotation = Quaternion.Euler(0, (int)direction * 60, 0);

        public void SetSelected(bool value)
        {
            ring.enabled = value;
            front.sharedMaterial = value ? selection : normalFront;
        }

        private MeshRenderer AddMesh(string label, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var piece = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetParent(transform, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = scale;
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }
    }
}
