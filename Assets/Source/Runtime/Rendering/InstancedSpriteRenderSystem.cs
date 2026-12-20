using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Rendering
{
    /// <summary>
    /// Draws every <see cref="RenderSprite"/> entity with <see cref="Graphics.RenderMeshInstanced"/>,
    /// one call per material. Replaces Entities Graphics, which has no Web support.
    /// Runs in the editor world too, so baked sprites show in the Scene view while editing.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.Default | WorldSystemFilterFlags.Editor)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class InstancedSpriteRenderSystem : SystemBase
    {
        // Classic instancing cap (constant-buffer size); slicing keeps WebGL 2 devices safe.
        private const int MaxInstancesPerCall = 1023;
        private static readonly Bounds WorldBounds = new(Vector3.zero, Vector3.one * 1000f);

        private EntityQuery query;
        private Mesh quad;

        protected override void OnCreate()
        {
            // Exclude matches a disabled SpriteHidden as absent, so only enabled ones are skipped.
            query = GetEntityQuery(
                ComponentType.ReadOnly<RenderSprite>(),
                ComponentType.ReadOnly<LocalToWorld>(),
                ComponentType.Exclude<SpriteHidden>());
            quad = CreateQuad();
        }

        protected override void OnDestroy()
        {
            if (Application.isPlaying)
            {
                Object.Destroy(quad);
            }
            else
            {
                Object.DestroyImmediate(quad);
            }
        }

        protected override void OnUpdate()
        {
            EntityManager.GetAllUniqueSharedComponents(out NativeList<RenderSprite> batches, WorldUpdateAllocator);

            foreach (var batch in batches)
            {
                // Index 0 is the default (null material) value every shared component type carries.
                if (!batch.Material.IsValid())
                {
                    continue;
                }

                query.SetSharedComponentFilter(batch);
                var transforms = query.ToComponentDataArray<LocalToWorld>(WorldUpdateAllocator);
                if (transforms.Length > 0)
                {
                    var renderParams = new RenderParams(batch.Material.Value)
                    {
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = false,

                        // Everything lives on the playfield: one fixed box instead of bounds computed
                        // from every instance matrix, every frame. Batches then tie in the depth sort,
                        // which is fine while every sprite material is additive (order-independent).
                        worldBounds = WorldBounds,
                    };

                    // LocalToWorld is a single float4x4, so it reinterprets to Matrix4x4 with no copy.
                    var matrices = transforms.Reinterpret<Matrix4x4>();
                    for (var start = 0; start < matrices.Length; start += MaxInstancesPerCall)
                    {
                        var count = Mathf.Min(MaxInstancesPerCall, matrices.Length - start);
                        Graphics.RenderMeshInstanced(renderParams, quad, 0, matrices.GetSubArray(start, count));
                    }
                }
            }

            query.ResetFilter();
        }

        private static Mesh CreateQuad()
        {
            var mesh = new Mesh { name = "InstancedSpriteQuad", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
            });
            mesh.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            });
            // Wound to face a camera looking down +Z.
            mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
