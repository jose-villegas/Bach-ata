using BachAta.Looms;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Rendering
{
    internal struct LoomLook : IComponentData
    {
        public UnityObjectRef<Material> Material;
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class LoomRenderSystem : SystemBase
    {
        // WormBar's bright stroke covers 52 by 4 pixels of its 64-pixel quad.
        private const float LengthScale = 64f / 52f;
        private const float WidthScale = 64f / 4f;
        private const int MaxDashes = 32;

        private readonly Matrix4x4[] strokes = new Matrix4x4[MaxDashes * 2];
        private Mesh quad;
        private int count;

        protected override void OnCreate()
        {
            RequireForUpdate<LoomLook>();
            RequireForUpdate<LoomFold>();
        }

        protected override void OnUpdate()
        {
            var material = SystemAPI.GetSingleton<LoomLook>().Material;
            if (!material.IsValid())
            {
                return;
            }

            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            count = 0;
            foreach (var fold in SystemAPI.Query<RefRO<LoomFold>>())
            {
                Thread(fold.ValueRO);
            }

            if (count == 0)
            {
                return;
            }

            var draw = new RenderParams(material.Value)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMeshInstanced(draw, quad, 0, strokes, count);
        }

        private void Thread(in LoomFold fold)
        {
            var start = fold.Centre.x + fold.Side * fold.Settings.CoreRadius;
            var length = fold.Width - 2f * fold.Settings.CoreRadius;
            if (fold.Spent || length <= 0f)
            {
                return;
            }

            var pieces = fold.Moving ? 1 : Mathf.Clamp(Mathf.RoundToInt(length / fold.Settings.CoreRadius), 1, MaxDashes);
            var pitch = length / pieces;
            var span = fold.Moving ? pitch : pitch * Mathf.Lerp(0.25f, 0.72f, fold.Charge);
            var thickness = fold.Settings.HalfThickness * (fold.Moving ? 1.2f : 0.6f);
            var size = new Vector3(span * LengthScale, thickness * WidthScale, 1f);
            for (var i = 0; i < pieces; i++)
            {
                var x = start + fold.Side * (i + 0.5f) * pitch;
                strokes[count++] = Matrix4x4.TRS(new Vector3(x, fold.Centre.y, 0f), Quaternion.identity, size);
            }
        }
    }
}
