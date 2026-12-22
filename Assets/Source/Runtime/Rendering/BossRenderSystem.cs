using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Rendering
{
    internal struct BossLook : IComponentData
    {
        public UnityObjectRef<Material> Material;
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class BossRenderSystem : SystemBase
    {
        private const int Flock = (int)BossRole.Aimed + 1;
        private const int Ring = Flock + 1;
        private const int Guard = Ring + 1;
        private const int Warning = Guard + 1;
        private const int Danger = Warning + 1;
        private const int Flash = Danger + 1;
        private const int Strands = Flash + 1;
        private const int Glitch = Strands + 1;
        private const int CoreRings = Glitch + 1;
        private const int Plates = CoreRings + 1;
        private readonly Batch[] batches = new Batch[Plates + (int)PlateKind.Arm + 1];
        private Mesh quad;
        private Entity prepared;

        protected override void OnCreate()
        {
            RequireForUpdate(SystemAPI.QueryBuilder().WithAny<BossBody, BossDebris>().Build());
            RequireForUpdate<BossSettings>();
            RequireForUpdate<BossPlating>();
            RequireForUpdate<BossLook>();
        }

        protected override void OnUpdate()
        {
            var template = SystemAPI.GetSingleton<BossLook>().Material;
            if (!template.IsValid())
            {
                return;
            }

            var settings = SystemAPI.GetSingleton<BossSettings>();
            var target = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var ship)
                ? SystemAPI.GetComponent<LocalTransform>(ship).Position.xy : float2.zero;
            foreach (var (body, joints, plates, arm, root) in SystemAPI.Query<RefRO<BossBody>, DynamicBuffer<BossJoint>,
                DynamicBuffer<BossPlate>, RefRO<BossArm>>().WithEntityAccess())
            {
                if (prepared != root)
                {
                    Prepare(template.Value, body.ValueRO, settings, joints, plates);
                    prepared = root;
                }

                DrawRoute(body.ValueRO.Route, joints, body.ValueRO.Scale);
                DrawSpecial(SystemAPI.GetComponent<BossSpecial>(root), body.ValueRO.Scale);
                DrawBurst(SystemAPI.GetComponent<MineBurst>(root), body.ValueRO.Scale);
                Draw(body.ValueRO, settings, joints, plates, target, arm.ValueRO);
            }

            DrawDebris(settings.Breakup);
        }

        protected override void OnStopRunning()
        {
            Release();
            prepared = Entity.Null;
        }

        private void Prepare(Material template, in BossBody body, in BossSettings settings, DynamicBuffer<BossJoint> joints, DynamicBuffer<BossPlate> plates)
        {
            Release();
            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var plating = SystemAPI.GetSingleton<BossPlating>();
            foreach (var plate in plates)
            {
                var index = Plates + (int)plate.Kind;
                if (batches[index] == null)
                {
                    var shape = new BossPlateShape(body.Seed, plate.Kind, plating.Profile(plate.Kind));
                    batches[index] = Batch.Outline(template, plating.Tint, plates.Length, shape.Texture(), Layer.Armor + (int)plate.Kind);
                }
            }

            var links = new BossPlateShape(body.Seed, PlateKind.Arm, plating.Profile(PlateKind.Arm));
            batches[Plates + (int)PlateKind.Arm] = Batch.Outline(template, plating.Tint,
                BossArm.MaxPlates + BossSpecial.MaxMounts * BossSpecial.Links, links.Texture(), Layer.Armor + (int)PlateKind.Arm);
            batches[Ring] = Batch.Outline(template, settings.Projector.Tint, 40, null, Layer.Rings);
            batches[Guard] = new Batch(template, settings.Projector.Tint * new float3(0.35f, 0.8f, 1f), 96);
            batches[Strands] = new Batch(template, settings.Specials.WebTint, 96);
            batches[Warning] = new Batch(template, settings.Drive.Tint, 640);
            batches[Danger] = new Batch(template, settings.Core.Tint, 256);
            var bursts = math.max(BossBlast.Limit, BossSpecial.ClusterCount) * BurstLines;
            batches[Flash] = new Batch(template, settings.Fan.Tint, 256 + bursts);
            batches[Glitch] = new Batch(template, settings.Projector.Tint, bursts);
            if (joints[0].Role == BossRole.Core)
            {
                batches[CoreRings] = Batch.Outline(template, settings.Core.Tint, BossCoreRing.Count, BossCoreRing.Texture(), Layer.Rings);
            }

            foreach (var joint in joints)
            {
                var index = (int)joint.Role;
                if (joint.Role != BossRole.Frame && batches[index] == null)
                {
                    var module = settings.Module(joint.Role);
                    var shape = new BossOutline(body.Seed, module);
                    batches[index] = Batch.Outline(template, module.Tint, joints.Length, shape.Texture(), Layer.Module);
                    if (joint.Role == BossRole.Brood)
                    {
                        batches[Flock] = Batch.Outline(template, module.Tint, BossBrood.MaxActive, shape.Offspring().Texture(), Layer.Module);
                    }
                }
            }
        }

        private void Release()
        {
            for (var i = 0; i < batches.Length; i++)
            {
                batches[i]?.Release();
                batches[i] = null;
            }
        }

        private void Draw(in BossBody body, in BossSettings settings, DynamicBuffer<BossJoint> joints,
            DynamicBuffer<BossPlate> plates, float2 target, in BossArm arm)
        {
            foreach (var plate in plates)
            {
                if (!plate.Visible(joints[plate.To]))
                {
                    continue;
                }

                batches[Plates + (int)plate.Kind].Plate(plate.Pose(joints, body.Scale));
            }

            if (arm.Intent != ArmIntent.None)
            {
                DrawArm(arm, body.Scale);
            }

            foreach (var joint in joints)
            {
                if (joint.Part != Entity.Null && joint.Size > 0f)
                {
                    Module(joint, body, settings, target);
                    if (body.Entrance.Growing && joint.Pair > 0)
                    {
                        Ripple(body, joint, settings.Entrance);
                    }
                }
            }

            DrawSwarm();
            Flush(Reveal(body));
        }

        private void DrawDebris(in BreakupSettings settings)
        {
            foreach (var (debris, pieces, blasts) in SystemAPI.Query<RefRO<BossDebris>, DynamicBuffer<BossFragment>, DynamicBuffer<BossBlast>>())
            {
                if (prepared != debris.ValueRO.Source)
                {
                    continue;
                }

                foreach (var piece in pieces)
                {
                    var armor = piece.Role == BossRole.Frame;
                    var index = armor ? Plates + (int)piece.Kind : (int)piece.Role;
                    var padding = armor ? BossPlateShape.Padding : new float2(BossOutline.Padding);
                    batches[index].Add(piece.Position, math.degrees(piece.Angle), piece.Size * padding * piece.Shrink);
                }

                foreach (var blast in blasts)
                {
                    if (blast.Age >= 0f)
                    {
                        var burst = new MineBurst { Age = blast.Age, Duration = settings.BurstSeconds, Radius = blast.Radius };
                        burst.Centres.Add(blast.Position);
                        DrawBurst(burst, debris.ValueRO.Scale);
                    }
                }

                Flush(new Vector4(1f, 0f, 0f, 0f));
            }
        }

        private void Flush(Vector4 reveal)
        {
            foreach (var batch in batches)
            {
                batch?.Flush(quad, reveal);
            }
        }

        private static Vector4 Reveal(in BossBody body)
        {
            var entrance = body.Entrance;
            var t = entrance.Progress;
            return (entrance.Active ? entrance.Kind : EntranceKind.None) switch
            {
                EntranceKind.Dissolve => new Vector4(1f, 1f - t, 0f, body.Origin.y),
                EntranceKind.Glitch => new Vector4(math.smoothstep(0f, 0.6f, t), 0f, 1f - t, 0f),
                EntranceKind.Hover => new Vector4(math.smoothstep(0f, 0.85f, t), 0f, 0f, 0f),
                EntranceKind.Walk => new Vector4(math.smoothstep(0f, .12f, t), 0f, 0f, entrance.Ceiling),
                _ => new Vector4(1f, 0f, 0f, 0f),
            };
        }

        private void Ripple(in BossBody body, in BossJoint joint, in EntranceSettings settings)
        {
            var t = body.Entrance.Beat - joint.Pair - 1f;
            if (t >= 0f && t < 1f && settings.RippleRadius > 0f)
            {
                var radius = settings.RippleRadius * math.lerp(0.1f, 1f, t);
                Circle(batches[Flash], joint.Position, radius, body.Scale * 4f * (1f - t), false);
            }
        }

        private void DrawSwarm()
        {
            foreach (var (pose, velocity, collider) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<Velocity>, RefRO<CircleCollider>>().WithAll<Minion>())
            {
                var heading = velocity.ValueRO.Value;
                var angle = math.degrees(math.atan2(heading.y, heading.x));
                batches[Flock].Add(pose.ValueRO.Position.xy, angle, collider.ValueRO.Radius * 2f * BossOutline.Padding);
            }
        }

        private void DrawArm(in BossArm arm, float scale)
        {
            var batch = batches[Plates + (int)PlateKind.Arm];
            System.Span<BossSpan> spans = stackalloc BossSpan[BossArm.MaxPlates];
            var count = arm.Pose(spans);
            for (var i = 0; i < count; i++)
            {
                batch.Plate(spans[i]);
            }

            if (!arm.Spent && arm.UntilRelease > 0f)
            {
                var tint = arm.Intent == ArmIntent.Guard ? Guard : arm.Active ? Danger : Warning;
                Footprint(batches[tint], arm, scale);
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

        private void Module(in BossJoint joint, in BossBody body, in BossSettings settings, float2 target)
        {
            var radius = settings.Module(joint.Role).Radius * body.Scale * joint.Size;
            DrawPulse(joint.Pulse, joint.Position, radius, body.Scale);
            var rotation = joint.Turn + math.atan2(joint.Offset.y, joint.Offset.x);
            var mirror = joint.Offset.x < 0f ? -1f : 1f;
            switch (joint.Role)
            {
                case BossRole.Brood:
                    mirror *= 1f + 0.35f * SystemAPI.GetComponent<BossBrood>(joint.Part).Charge;
                    break;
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

                    rotation = body.CoreAngle;
                    radius *= body.Heartbeat.Scale;
                    DrawCoreRings(joint.Position, radius, body, settings);
                    break;
            }

            var size = new float2(1f, mirror) * (radius * 2f * BossOutline.Padding);
            batches[(int)joint.Role].Add(joint.Position, math.degrees(rotation), size);
        }

        private void DrawCoreRings(float2 centre, float radius, in BossBody body, in BossSettings settings)
        {
            var rings = batches[CoreRings];
            var warmth = body.Shielded ? 0.9f : 2.4f;
            rings.Tint((settings.Core.Tint + warmth * settings.Drive.Tint) * body.Heartbeat.Scale);
            // Most entrances hold the body still until it lands.
            var phase = body.Entrance.Active ? (body.Entrance.Progress - 1f) * 0.5f : body.Phase;
            for (var i = 0; i < BossCoreRing.Count; i++)
            {
                var ring = new BossCoreRing(i, radius, phase);
                rings.Add(centre, ring.Degrees, ring.Size);
            }
        }

        private void Shield(float2 centre, float radius, float phase)
        {
            var previous = centre + radius * math.mul(float2x2.Rotate(phase * math.PI * 2f), new float2(1f, 0f));
            for (var k = 1; k <= 40; k++)
            {
                math.sincos((phase + k / 40f) * math.PI * 2f, out var s, out var c);
                var next = centre + radius * new float2(c, s);
                batches[Ring].Stroke(previous, next, radius * 0.085f);
                previous = next;
            }
        }

        // Grid and scars come first. Bullets and attack warnings stay additive above every rim.
        private enum Layer
        {
            Armor = (int)RenderQueue.Transparent - 90,
            Module = (int)RenderQueue.Transparent - 80,
            Rings = (int)RenderQueue.Transparent - 70,
        }

        private sealed class Batch
        {
            private static readonly int RevealId = Shader.PropertyToID("_Reveal");
            private static readonly int TintId = Shader.PropertyToID("_BaseColor");
            private static readonly int SourceId = Shader.PropertyToID("_SrcBlend");
            private static readonly int DestinationId = Shader.PropertyToID("_DstBlend");
            private static readonly int ShadowId = Shader.PropertyToID("_Shadow");
            private static readonly int BevelId = Shader.PropertyToID("_Bevel");
            private static readonly int HaloId = Shader.PropertyToID("_Halo");
            private readonly Matrix4x4[] matrices;
            private readonly Material material;
            private readonly Texture2D texture;
            private int count;
            private Vector4 lastReveal;

            internal Batch(Material template, float3 tint, int capacity, Texture2D outline = null)
            {
                matrices = new Matrix4x4[capacity];
                material = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
                // A hover can render at zero opacity before the first fixed step, but the template starts opaque.
                lastReveal = material.GetVector(RevealId);
                Tint(tint);
                texture = outline;
                if (outline != null)
                {
                    // The halo samples coarser mips. Blend between them as the part shrinks or turns.
                    outline.filterMode = FilterMode.Trilinear;
                    material.SetTexture("_BaseMap", outline);
                }
                else
                {
                    // Shared bar segments form continuous effects, not individual shadow casters.
                    material.SetVector(ShadowId, Vector4.zero);
                    material.SetFloat(HaloId, 0f);
                }
            }

            internal static Batch Outline(Material template, float3 tint, int capacity, Texture2D texture, Layer layer)
            {
                var batch = new Batch(template, tint, capacity, texture);
                batch.material.SetFloat(SourceId, (float)BlendMode.One);
                batch.material.SetFloat(DestinationId, (float)BlendMode.OneMinusSrcAlpha);
                batch.material.SetFloat(BevelId, layer < Layer.Module ? 1f : 0f);
                batch.material.renderQueue = (int)layer;
                return batch;
            }

            internal void Tint(float3 tint)
            {
                material.SetColor(TintId, new Color(tint.x, tint.y, tint.z, 1f));
            }

            internal void Add(float2 centre, float degrees, float2 size)
            {
                matrices[count++] = Matrix4x4.TRS(new Vector3(centre.x, centre.y), Quaternion.Euler(0, 0, degrees), new Vector3(size.x, size.y, 1f));
            }

            internal void Stroke(float2 start, float2 end, float width)
            {
                // Keep the 52-pixel span and the original 4-pixel width scale so the heavier WormBar rim carries through.
                var d = end - start;
                Add((start + end) * 0.5f, math.degrees(math.atan2(d.y, d.x)), new float2(math.length(d) * (64f / 52f), width * 16f));
            }

            internal void Plate(in BossSpan span)
            {
                Add(span.Centre, math.degrees(math.atan2(span.Axis.y, span.Axis.x)), span.Size * BossPlateShape.Padding);
            }

            internal void Flush(Mesh mesh, Vector4 reveal)
            {
                if (count > 0)
                {
                    if (lastReveal != reveal)
                    {
                        material.SetVector(RevealId, reveal);
                        lastReveal = reveal;
                    }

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
