using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerMovementSystem))]
    [UpdateBefore(typeof(EmitterSystem))]
    internal partial struct BossMotionSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossBody>();
            state.RequireForUpdate<BossSettings>();
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player);
            new PoseJob
            {
                Player = player,
                Bounds = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                Settings = SystemAPI.GetSingleton<BossSettings>(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                Protection = SystemAPI.GetComponentLookup<Invulnerability>(),
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        // A single forward pass: each joint needs its parent's pose from this step.
        [BurstCompile]
        private partial struct PoseJob : IJobEntity
        {
            public BossSettings Settings;
            public Entity Player;
            public float2 Bounds;
            public ComponentLookup<LocalTransform> Transforms;
            public ComponentLookup<Invulnerability> Protection;
            public float DeltaTime;

            private void Execute(ref BossBody body, ref BossArm arm, ref DynamicBuffer<BossJoint> joints)
            {
                var projectors = 0;
                var lostDrives = 0;
                foreach (var joint in joints)
                {
                    var live = Transforms.HasComponent(joint.Part);
                    projectors += live && joint.Role == BossRole.Projector ? 1 : 0;
                    lostDrives += !live && joint.Role == BossRole.Drive ? 1 : 0;
                }

                var open = projectors == 2 ? Settings.OpenFraction.x : projectors == 1 ? Settings.OpenFraction.y : 1f;
                body.Phase = math.frac(body.Phase + DeltaTime / body.Period);
                body.Load = math.saturate(body.Load + DeltaTime / math.max(0.01f, Settings.Weight.SettleSeconds));
                body.Shielded = body.Phase < 1f - math.saturate(open);
                // Ease into a shorter orbit so destroying a drive never teleports another target.
                var travel = Settings.Travel * math.saturate(1f - lostDrives * Settings.DriveShare);
                body.Travel = math.lerp(body.Travel, travel, math.saturate(DeltaTime * 4f));
                body.Pose(joints);
                if (Transforms.HasComponent(Player))
                {
                    arm.Step(DeltaTime, body, joints, Settings, Transforms[Player].Position.xy, Bounds);
                }

                Place(body, joints);
            }

            private void Place(in BossBody body, DynamicBuffer<BossJoint> joints)
            {
                foreach (var joint in joints)
                {
                    if (!Transforms.HasComponent(joint.Part))
                    {
                        continue;
                    }

                    Transforms.GetRefRW(joint.Part).ValueRW.Position.xy = joint.Position;
                    if (joint.Role == BossRole.Core)
                    {
                        Protection.GetRefRW(joint.Part).ValueRW.Remaining = body.Shielded ? body.Period : 0f;
                    }
                }
            }
        }
    }
}
