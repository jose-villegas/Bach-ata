using System.Collections.Generic;
using BachAta.Bosses;
using BachAta.Player;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Rendering
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class BossRenderSystem : SystemBase
    {
        private const int Ring = (int)BossRole.Aimed + 1;
        private const int Guard = Ring + 1;
        private const int Warning = Guard + 1;
        private const int Danger = Warning + 1;
        private const int Plates = Danger + 1;
        private readonly Batch[] batches = new Batch[Plates + (int)PlateKind.Arm + 1];
        private List<BossPlate> plates;
        private Mesh quad;
        private Entity prepared;

        protected override void OnCreate()
        {
            RequireForUpdate<BossBody>();
            RequireForUpdate<BossSettings>();
            RequireForUpdate<BossPlating>();
            RequireForUpdate<LoomLook>();
        }

        protected override void OnUpdate()
        {
            var template = SystemAPI.GetSingleton<LoomLook>().Material;
            if (!template.IsValid())
            {
                return;
            }

            var settings = SystemAPI.GetSingleton<BossSettings>();
            var target = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var ship)
                ? SystemAPI.GetComponent<LocalTransform>(ship).Position.xy : float2.zero;
            foreach (var (body, joints, arm, root) in SystemAPI.Query<RefRO<BossBody>, DynamicBuffer<BossJoint>, RefRO<BossArm>>().WithEntityAccess())
            {
                if (prepared != root)
                {
                    Prepare(template.Value, body.ValueRO, settings, joints);
                    prepared = root;
                }

                Draw(body.ValueRO, settings, joints, target, arm.ValueRO);
            }
        }

        protected override void OnStopRunning()
        {
            Release();
            prepared = Entity.Null;
        }

        private void Prepare(Material template, in BossBody body, in BossSettings settings, DynamicBuffer<BossJoint> joints)
        {
            Release();
            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var plating = SystemAPI.GetSingleton<BossPlating>();
            plates = BossPlateLayout.Build(body, joints, settings);
            foreach (var plate in plates)
            {
                var index = Plates + (int)plate.Kind;
                if (batches[index] == null)
                {
                    var shape = new BossPlateShape(body.Seed, plate.Kind, plating.Profile(plate.Kind));
                    batches[index] = new Batch(template, plating.Tint, plates.Count, shape);
                }
            }

            var links = new BossPlateShape(body.Seed, PlateKind.Arm, plating.Profile(PlateKind.Arm));
            batches[Plates + (int)PlateKind.Arm] = new Batch(template, plating.Tint, 24, links);
            batches[Ring] = new Batch(template, settings.Projector.Tint, 40);
            batches[Guard] = new Batch(template, settings.Projector.Tint * new float3(0.35f, 0.8f, 1f), 32);
            batches[Warning] = new Batch(template, settings.Drive.Tint, 64);
            batches[Danger] = new Batch(template, settings.Core.Tint, 64);
            foreach (var joint in joints)
            {
                var index = (int)joint.Role;
                if (joint.Role != BossRole.Frame && batches[index] == null)
                {
                    var module = settings.Module(joint.Role);
                    batches[index] = new Batch(template, module.Tint, joints.Length, new BossOutline(body.Seed, module).Texture());
                }
            }
        }

        private void Release()
        {
            plates = null;
            for (var i = 0; i < batches.Length; i++)
            {
                batches[i]?.Release();
                batches[i] = null;
            }
        }

        private void Draw(in BossBody body, in BossSettings settings, DynamicBuffer<BossJoint> joints, float2 target, in BossArm arm)
        {
            foreach (var plate in plates)
            {
                if (!plate.Visible(joints[plate.To]))
                {
                    continue;
                }

                var batch = batches[Plates + (int)plate.Kind];
                plate.Pose(joints, body.Scale, batch.Breadth, out var centre, out var angle, out var size);
                batch.Add(centre, angle, size * BossPlateShape.Padding);
            }

            if (arm.Intent != ArmIntent.None)
            {
                DrawArm(arm, body.Scale);
            }

            foreach (var joint in joints)
            {
                if (joint.Part != Entity.Null)
                {
                    Module(joint, body, settings.Module(joint.Role).Radius * body.Scale, target);
                }
            }

            foreach (var batch in batches)
            {
                batch?.Flush(quad);
            }
        }

        private void DrawArm(in BossArm arm, float scale)
        {
            var batch = batches[Plates + (int)PlateKind.Arm];
            var previous = arm.Shoulder;
            var width = batch.Breadth * scale * math.saturate(arm.Charge * 3f) * (1f - arm.Return);
            var count = math.max(1, (int)math.ceil(arm.Links * arm.Extension));
            for (var i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var next = arm.Link(t);
                batch.Plate(previous, next, width * (1.3f - 0.6f * t));
                previous = next;
            }

            Hand(batch, arm, previous, width);
            if (!arm.Spent && arm.UntilRelease > 0f)
            {
                var tint = arm.Intent == ArmIntent.Guard ? Guard : arm.Active ? Danger : Warning;
                Footprint(batches[tint], arm, scale);
            }
        }

        private static void Hand(Batch batch, in BossArm arm, float2 wrist, float width)
        {
            var grip = math.smoothstep(0.55f, 1f, arm.Charge) * (1f - arm.Return);
            if (arm.Intent == ArmIntent.Guard)
            {
                for (var i = -1; i <= 1; i++)
                {
                    var extent = arm.Action.Radius * grip;
                    var centre = wrist + new float2(0f, i * extent * 0.47f);
                    var edge = new float2(extent * (0.72f - 0.15f * math.abs(i)), 0f);
                    batch.Plate(centre - edge, centre + edge, extent * 0.48f);
                }

                return;
            }

            var turn = math.atan2(wrist.y - arm.Shoulder.y, wrist.x - arm.Shoulder.x);
            for (var side = -1; side <= 1; side += 2)
            {
                if (arm.Intent == ArmIntent.Pin)
                {
                    var reach = arm.HalfLength * grip;
                    var barb = wrist + new float2(0f, side * reach);
                    batch.Plate(wrist, barb, width * 0.63f);
                    batch.Plate(barb, barb + new float2(-side, -side) * width * 0.38f, width * 0.5f);
                }
                else
                {
                    math.sincos(turn + side * math.lerp(1.15f, 0.34f, grip), out var s, out var c);
                    batch.Plate(wrist, wrist + new float2(c, s) * width, width * 0.83f);
                }
            }
        }

        private static void Footprint(Batch batch, in BossArm arm, float scale)
        {
            // Both the dashed warning and the solid contact rim trace the exact damage boundary.
            var width = scale * (arm.Active ? 3.8f : 1.6f + arm.Charge);
            for (var side = -1; side <= 1; side += 2)
            {
                var tip = arm.Target + new float2(0f, side * arm.HalfLength);
                var previous = tip + new float2(side * arm.Action.Radius, 0f);
                for (var i = 1; i <= 16; i++)
                {
                    math.sincos(i * math.PI / 16f, out var s, out var c);
                    var next = tip + new float2(c, s) * (side * arm.Action.Radius);
                    if (arm.Active || i % 2 == 0)
                    {
                        batch.Stroke(previous, next, width);
                    }

                    previous = next;
                }

                if (arm.HalfLength > 0f)
                {
                    var step = new float2(0f, -side * arm.HalfLength / 8f);
                    for (var i = 0; i < 16; i += arm.Active ? 1 : 2)
                    {
                        batch.Stroke(previous + i * step, previous + (i + 1) * step, width);
                    }
                }
            }
        }

        private void Module(in BossJoint joint, in BossBody body, float radius, float2 target)
        {
            var rotation = joint.Turn + math.atan2(joint.Offset.y, joint.Offset.x);
            var mirror = joint.Offset.x < 0f ? -1f : 1f;
            switch (joint.Role)
            {
                case BossRole.Aimed:
                    var aim = target - joint.Position;
                    rotation += 0.1f * math.sin(math.atan2(aim.y, aim.x) - rotation);
                    break;
                case BossRole.Spiral:
                    rotation += mirror * 0.095f * math.sin(body.Phase * math.PI * 6f);
                    break;
                case BossRole.Core:
                    if (body.Shielded)
                    {
                        Shield(joint.Position, radius * 1.35f, body.Phase);
                    }

                    rotation = body.Phase * math.PI * 2f;
                    radius *= 1f + 0.06f * math.sin(10f * math.PI * body.Phase);
                    break;
            }

            var size = new float2(1f, mirror) * (radius * 2f * BossOutline.Padding);
            batches[(int)joint.Role].Add(joint.Position, math.degrees(rotation), size);
        }

        private void Shield(float2 centre, float radius, float phase)
        {
            var previous = centre + radius * math.mul(float2x2.Rotate(phase * math.PI * 2f), new float2(1f, 0f));
            for (var k = 1; k <= 40; k++)
            {
                math.sincos((phase + k / 40f) * math.PI * 2f, out var s, out var c);
                var next = centre + radius * new float2(c, s);
                batches[Ring].Stroke(previous, next, radius * 0.06f);
                previous = next;
            }
        }

        private sealed class Batch
        {
            private readonly Matrix4x4[] matrices;
            private readonly Material material;
            private readonly Texture2D texture;
            private int count;

            internal float Breadth { get; }

            internal Batch(Material template, float3 tint, int capacity, in BossPlateShape shape)
                : this(template, tint, capacity, shape.Texture())
            {
                Breadth = shape.Width;
            }

            internal Batch(Material template, float3 tint, int capacity, Texture2D outline = null)
            {
                matrices = new Matrix4x4[capacity];
                material = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
                // Mirrored plates have a negative Y scale.
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.SetColor("_BaseColor", new Color(tint.x, tint.y, tint.z, 1f));
                texture = outline;
                if (outline != null)
                {
                    material.SetTexture("_BaseMap", outline);
                }
            }

            internal void Add(float2 centre, float degrees, float2 size)
            {
                matrices[count++] = Matrix4x4.TRS(new Vector3(centre.x, centre.y), Quaternion.Euler(0, 0, degrees), new Vector3(size.x, size.y, 1f));
            }

            internal void Stroke(float2 start, float2 end, float width)
            {
                // WormBar's bright stroke covers 52 by 4 pixels of its 64-pixel quad.
                var d = end - start;
                Add((start + end) * 0.5f, math.degrees(math.atan2(d.y, d.x)), new float2(math.length(d) * (64f / 52f), width * 16f));
            }

            internal void Plate(float2 start, float2 end, float width)
            {
                var d = end - start;
                Add((start + end) * 0.5f, math.degrees(math.atan2(d.y, d.x)),
                    new float2(math.length(d) + width * 0.42f, width) * BossPlateShape.Padding);
            }

            internal void Flush(Mesh mesh)
            {
                if (count > 0)
                {
                    var draw = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                    Graphics.RenderMeshInstanced(draw, mesh, 0, matrices, count);
                    count = 0;
                }
            }

            internal void Release()
            {
                Object.Destroy(material);
                if (texture != null)
                {
                    Object.Destroy(texture);
                }
            }
        }
    }
}
