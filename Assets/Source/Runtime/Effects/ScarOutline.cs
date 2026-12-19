using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace LunarDeploy.Effects
{
    /// <summary>The outline a sprite leaves on the grid, baked to a <see cref="DeathScar"/>. No segments = no scar.</summary>
    [Serializable]
    public struct ScarOutline
    {
        [Tooltip("The sprite's vertex-to-vertex lines (x1, y1, x2, y2) in its quad's local space, -0.5..0.5. Empty = no scar.")]
        [SerializeField] private Vector4[] segments;

        [SerializeField, ColorUsage(false, true)] private Color color;

        internal float4 Tint => (Vector4)color;

        internal ScarOutline(Vector4[] segments, Color color)
        {
            this.segments = segments;
            this.color = color;
        }

        internal void Bake(IBaker baker, Entity entity)
        {
            var shape = BakeShape(baker);
            if (shape.IsCreated)
            {
                baker.AddComponent(entity, new DeathScar { Shape = shape, Color = Tint });
            }
        }

        /// <summary>The outline as a blob the baker keeps; not created when it has no segments.</summary>
        internal BlobAssetReference<ScarShape> BakeShape(IBaker baker)
        {
            if (segments == null || segments.Length == 0)
            {
                return default;
            }

            var builder = new BlobBuilder(Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            var lines = builder.Allocate(ref shape.Segments, segments.Length);
            for (var i = 0; i < segments.Length; i++)
            {
                lines[i] = segments[i];
            }

            var blob = builder.CreateBlobAssetReference<ScarShape>(Allocator.Persistent);
            builder.Dispose();
            baker.AddBlobAsset(ref blob, out _);
            return blob;
        }
    }
}
