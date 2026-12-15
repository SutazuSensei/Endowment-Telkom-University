using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Endowment.UI
{
    /// <summary>
    /// Expands the UI Image quad vertices outward by padding so analytical SDF drop shadows
    /// render outside the RectTransform bounds without modifying RectTransform.sizeDelta.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class LiquidGlassPaddingMesh : BaseMeshEffect
    {
        [SerializeField] private float padding = 26f;

        public float Padding
        {
            get => padding;
            set
            {
                if (!Mathf.Approximately(padding, value))
                {
                    padding = Mathf.Max(0f, value);
                    if (graphic != null) graphic.SetVerticesDirty();
                }
            }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh == null || vh.currentVertCount < 4 || padding <= 0.01f) return;

            var verts = new List<UIVertex>(vh.currentVertCount);
            vh.GetUIVertexStream(verts);

            Vector3 center = Vector3.zero;
            for (int i = 0; i < verts.Count; i++)
            {
                center += verts[i].position;
            }
            center /= verts.Count;

            for (int i = 0; i < verts.Count; i++)
            {
                UIVertex v = verts[i];
                bool isRight = v.position.x >= center.x;
                bool isTop = v.position.y >= center.y;

                v.position.x += isRight ? padding : -padding;
                v.position.y += isTop ? padding : -padding;
                v.uv0 = new Vector4(isRight ? 1f : 0f, isTop ? 1f : 0f, 0f, 0f);
                verts[i] = v;
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }
}
