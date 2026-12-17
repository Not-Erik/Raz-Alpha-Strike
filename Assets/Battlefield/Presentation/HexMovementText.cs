using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class HexMovementText : Text
    {
        // The square reserves typographic space and supplies a solid texel for the inline hex.
        internal const char HexSlot = '\u25A0';

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            int slot = text.IndexOf(HexSlot);
            if (slot < 0) return;

            int visibleSlot = slot;
            for (int i = 0; i < slot; i++)
            {
                if (text[i] != '<') continue;
                int end = text.IndexOf('>', i);
                if (end < 0 || end >= slot) break;
                visibleSlot -= end - i + 1;
                i = end;
            }
            if (mesh.currentVertCount < (visibleSlot + 1) * 4) return;
            int index = visibleSlot * 4;
            UIVertex topLeft = default, bottomRight = default;
            mesh.PopulateUIVertex(ref topLeft, index);
            mesh.PopulateUIVertex(ref bottomRight, index + 2);
            var center = (topLeft.position + bottomRight.position) * 0.5f;
            var vertex = topLeft;
            vertex.position = center;
            vertex.uv0 = (topLeft.uv0 + bottomRight.uv0) * 0.5f;
            for (int corner = 0; corner < 4; corner++) mesh.SetUIVertex(vertex, index + corner);

            int first = mesh.currentVertCount;
            mesh.AddVert(vertex);
            float halfWidth = (bottomRight.position.x - topLeft.position.x) * 0.5f;
            float halfHeight = (topLeft.position.y - bottomRight.position.y) * 0.5f;
            for (int corner = 0; corner < 6; corner++)
            {
                float angle = -corner * Mathf.PI / 3;
                vertex.position = center + new Vector3(Mathf.Cos(angle) * halfWidth,
                    Mathf.Sin(angle) * halfHeight / 0.8660254f);
                mesh.AddVert(vertex);
                mesh.AddTriangle(first, first + 1 + corner, first + 1 + (corner + 1) % 6);
            }
        }
    }
}
