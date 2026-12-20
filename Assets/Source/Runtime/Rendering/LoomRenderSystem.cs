using BachAta.Looms;
using BachAta.Simulation;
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

        private readonly Matrix4x4[] strokes = new Matrix4x4[MaxDashes * 3 + 2];
        private Mesh quad;
        private int count;

        protected override void OnCreate()
        {
            RequireForUpdate<LoomLook>();
            RequireForUpdate<LoomFold>();
            RequireForUpdate<Playfield>();
        }

        protected override void OnUpdate()
        {
            var core = SystemAPI.GetSingletonEntity<LoomFold>();
            var fold = SystemAPI.GetComponent<LoomFold>(core);
            var half = SystemAPI.GetSingleton<Playfield>().HalfExtents.x;
            var material = SystemAPI.GetSingleton<LoomLook>().Material;
            if (!material.IsValid() || fold.Spent)
            {
                return;
            }

            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            count = 0;
            var left = fold.Gap - fold.Settings.GapWidth * 0.5f;
            var right = fold.Gap + fold.Settings.GapWidth * 0.5f;
            Thread(fold, -half, left);
            Thread(fold, right, half);
            var cap = fold.Settings.HalfThickness * 4f;
            Stroke(left, fold.Centre.y, cap, cap * 0.18f, Quaternion.Euler(0f, 0f, 90f));
            Stroke(right, fold.Centre.y, cap, cap * 0.18f, Quaternion.Euler(0f, 0f, 90f));
            var draw = new RenderParams(material.Value)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMeshInstanced(draw, quad, 0, strokes, count);
        }

        private void Thread(in LoomFold fold, float start, float end)
        {
            // Stop the thread at the shuttle's outer points, leaving both loops hollow.
            if (fold.Centre.x > start && fold.Centre.x < end)
            {
                Span(fold, start, fold.Centre.x - fold.Settings.CoreRadius);
                Span(fold, fold.Centre.x + fold.Settings.CoreRadius, end);
                return;
            }

            Span(fold, start, end);
        }

        private void Span(in LoomFold fold, float start, float end)
        {
            var length = end - start;
            if (length <= 0f)
            {
                return;
            }

            var pieces = fold.Moving ? 1 : Mathf.Clamp(Mathf.RoundToInt(length / fold.Settings.CoreRadius), 1, MaxDashes);
            var pitch = length / pieces;
            var span = fold.Moving ? pitch : pitch * Mathf.Lerp(0.25f, 0.72f, fold.Charge);
            var thickness = fold.Settings.HalfThickness * (fold.Moving ? 1.2f : 0.6f);
            for (var i = 0; i < pieces; i++)
            {
                Stroke(start + (i + 0.5f) * pitch, fold.Centre.y, span, thickness, Quaternion.identity);
            }
        }

        private void Stroke(float x, float y, float length, float thickness, Quaternion rotation)
        {
            var size = new Vector3(length * LengthScale, thickness * WidthScale, 1f);
            strokes[count++] = Matrix4x4.TRS(new Vector3(x, y, 0f), rotation, size);
        }
    }
}
