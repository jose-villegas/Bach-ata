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
        // Keep the same reference width as the boss strokes that share the WormBar texture.
        private const float LengthScale = 64f / 52f;
        private const float WidthScale = 64f / 4f;
        private const int MaxDashes = 32;
        private const int Fragments = 5;

        // The last pair can still be dissolving as the next pair starts its warning.
        private readonly Matrix4x4[] strokes = new Matrix4x4[MaxDashes * 4];
        private Mesh quad;
        private int count;

        protected override void OnCreate()
        {
            RequireForUpdate<LoomLook>();
            RequireForUpdate(SystemAPI.QueryBuilder().WithAny<LoomFold, LoomDissolve>().Build());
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
                Thread(fold.ValueRO, 0f);
            }

            foreach (var dissolve in SystemAPI.Query<RefRO<LoomDissolve>>())
            {
                Thread(dissolve.ValueRO.Fold, dissolve.ValueRO.Cleared);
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

        private void Thread(in LoomFold fold, float cleared)
        {
            var length = fold.ThreadLength;
            var visible = fold.VisibleLength;
            if (fold.Spent || cleared >= visible)
            {
                return;
            }

            if (fold.Moving)
            {
                Unravel(fold, cleared, length);
                return;
            }

            // Clip each dash in place so the warning never slides toward the edge.
            var pieces = Mathf.Clamp(Mathf.RoundToInt(length / fold.Settings.CoreRadius), 1, MaxDashes);
            var pitch = length / pieces;
            var span = pitch * Mathf.Lerp(0.25f, 0.72f, fold.Charge);
            var weight = 0.6f * Mathf.Sqrt(fold.Charge);
            for (var i = 0; i < pieces; i++)
            {
                var start = (i + 0.5f) * pitch - span * 0.5f;
                Stroke(fold, Mathf.Max(start, cleared), Mathf.Min(start + span, visible), weight);
            }
        }

        private void Unravel(in LoomFold fold, float cleared, float length)
        {
            var band = Mathf.Min(fold.Settings.CoreRadius, Mathf.Min(cleared, length - cleared));
            var pitch = band / Fragments;
            for (var i = 0; i < Fragments && band > 0f; i++)
            {
                var end = cleared + (i + 1) * pitch;
                var fraction = (i + 1f) / (Fragments + 1f);
                Stroke(fold, end - pitch * fraction, end, 1.2f * fraction);
            }

            Stroke(fold, cleared + band, length, 1.2f);
        }

        private void Stroke(in LoomFold fold, float start, float end, float weight)
        {
            if (end <= start)
            {
                return;
            }

            var centre = new Vector3(fold.ThreadX((start + end) * 0.5f), fold.Centre.y, 0f);
            var size = new Vector3((end - start) * LengthScale, fold.Settings.HalfThickness * weight * WidthScale, 1f);
            strokes[count++] = Matrix4x4.TRS(centre, Quaternion.identity, size);
        }
    }
}
