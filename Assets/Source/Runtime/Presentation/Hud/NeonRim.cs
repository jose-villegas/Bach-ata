using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// Tells the UINeonRim shader where the frame's line runs, so its capsules of light can follow it:
    /// each vertex gets its position from the rect's centre (uv1) and the half size of the line's path
    /// (uv2), the rect inset by where the line sits in the frame sprite. The canvas must pass TexCoord1
    /// and TexCoord2.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class NeonRim : BaseMeshEffect
    {
        [Tooltip("How far in from the frame sprite's edge its line runs, in the sprite's pixels.")]
        [SerializeField, Min(0f)] private float lineInset = 9f;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive())
            {
                return;
            }

            var image = (Image)graphic;
            var rect = image.rectTransform.rect;
            var inset = lineInset / image.pixelsPerUnit;
            var path = Vector2.Max(rect.size * 0.5f - new Vector2(inset, inset), Vector2.zero);
            var vertex = new UIVertex();
            for (var i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.uv1 = (Vector2)vertex.position - rect.center;
                vertex.uv2 = path;
                mesh.SetUIVertex(vertex, i);
            }
        }
    }
}
