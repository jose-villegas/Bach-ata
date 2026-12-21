using BachAta.Effects;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    // Keep falling behind the victory dialog. Post the bursts before the grid reads its impulses.
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(GameplaySystemGroup))]
    internal partial struct BossDebrisSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossDebris>();
            state.RequireForUpdate<BossSettings>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<GamePause>())
            {
                return;
            }

            SystemAPI.TryGetSingleton<BossTrail>(out var trail);
            SystemAPI.TryGetSingleton<BossPlating>(out var plating);
            SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects);
            new FallJob
            {
                Settings = SystemAPI.GetSingleton<BossSettings>(),
                DeltaTime = SystemAPI.Time.DeltaTime,
                Joints = SystemAPI.GetBufferLookup<BossJoint>(true),
                Plates = SystemAPI.GetBufferLookup<BossPlate>(true),
                Plating = plating,
                Trail = trail,
                Effects = effects,
                Marks = SystemAPI.GetBufferLookup<ScarMark>(),
                Loops = SystemAPI.GetBufferLookup<ScarLoop>(),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
            }.Schedule();
        }

        [BurstCompile]
        private partial struct FallJob : IJobEntity
        {
            public BossSettings Settings;
            public float DeltaTime;
            [ReadOnly] public BufferLookup<BossJoint> Joints;
            [ReadOnly] public BufferLookup<BossPlate> Plates;
            public BossPlating Plating;
            public BossTrail Trail;
            public Entity Effects;
            public BufferLookup<ScarMark> Marks;
            public BufferLookup<ScarLoop> Loops;
            public BufferLookup<ExplosionEvent> Events;
            public EntityCommandBuffer Commands;

            private void Execute(Entity entity, in BossDebris debris, ref DynamicBuffer<BossFragment> pieces,
                ref DynamicBuffer<BossBlast> blasts)
            {
                for (var i = pieces.Length - 1; i >= 0; i--)
                {
                    if (!Step(ref pieces.ElementAt(i), debris))
                    {
                        if (Loops.HasBuffer(Effects))
                        {
                            BossScars.Fragment(Loops[Effects], pieces[i], debris, Settings, Plating);
                        }

                        pieces.RemoveAtSwapBack(i);
                    }
                }

                Burst(blasts, debris.Sparks);
                if (pieces.Length == 0 && blasts.Length == 0)
                {
                    Commands.DestroyEntity(entity);
                }
            }

            private bool Step(ref BossFragment piece, in BossDebris debris)
            {
                // While the break travels up a moving limb, its remaining links follow the pose.
                if (piece.Age < 0f && piece.Plate >= 0 && Joints.HasBuffer(debris.Source))
                {
                    var plate = Plates[debris.Source][piece.Plate];
                    piece.Place(plate.Pose(Joints[debris.Source], debris.Scale));
                }

                piece.Age += DeltaTime;
                if (piece.Age <= 0f)
                {
                    return true;
                }

                var dt = math.min(DeltaTime, piece.Age) - math.max(0f, piece.Age - piece.Life);
                var from = Tip(piece);
                piece.Velocity.y -= Settings.Breakup.Gravity * dt;
                piece.Position += piece.Velocity * dt;
                piece.Angle += piece.Spin * dt;
                if (Marks.HasBuffer(Effects) && debris.ScarLife > 0f)
                {
                    var tint = piece.Role == BossRole.Frame ? Plating.Tint : Settings.Module(piece.Role).Tint;
                    Stroke(from, Tip(piece), tint, debris.ScarLife);
                }

                return piece.Age < piece.Life;
            }

            private void Burst(DynamicBuffer<BossBlast> blasts, Explosion sparks)
            {
                sparks.Trauma = Settings.Breakup.BurstShake;
                for (var i = blasts.Length - 1; i >= 0; i--)
                {
                    ref var blast = ref blasts.ElementAt(i);
                    var pending = blast.Age < 0f;
                    blast.Age += DeltaTime;
                    if (pending && blast.Age >= 0f && sparks.SparkPrefab != Entity.Null && Events.HasBuffer(Effects))
                    {
                        Events[Effects].Add(new ExplosionEvent { Position = blast.Position, Explosion = sparks });
                    }

                    if (blast.Age >= Settings.Breakup.BurstSeconds)
                    {
                        blasts.RemoveAtSwapBack(i);
                    }
                }
            }

            private static float2 Tip(in BossFragment piece)
            {
                math.sincos(piece.Angle, out var s, out var c);
                return piece.Position + new float2(c, s) * (.45f * piece.Size.x * piece.Shrink);
            }

            private void Stroke(float2 from, float2 to, float3 tint, float life)
            {
                var delta = to - from;
                var pose = LocalTransform.FromPositionRotationScale(new float3((from + to) * .5f, 0f),
                    quaternion.RotateZ(math.atan2(delta.y, delta.x)), math.length(delta));
                ScarMark.Post(Marks[Effects], new DeathScar { Shape = Trail.Stroke, Color = new float4(tint, 1f) }, pose, life);
            }
        }
    }
}
