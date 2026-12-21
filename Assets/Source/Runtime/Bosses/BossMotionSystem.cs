using BachAta.Effects;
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
            SystemAPI.TryGetSingleton<Grid>(out var grid);
            new PoseJob
            {
                Grid = grid,
                Player = player,
                Bounds = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                Settings = SystemAPI.GetSingleton<BossSettings>(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                Protection = SystemAPI.GetComponentLookup<Invulnerability>(),
                Emitters = SystemAPI.GetComponentLookup<Emitter>(),
                Forming = SystemAPI.GetComponentLookup<BossForming>(),
                Shakes = SystemAPI.GetComponentLookup<ScreenShake>(),
                Shake = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var shake) ? shake : Entity.Null,
                Waves = SystemAPI.GetComponentLookup<Shockwave>(),
                Wave = SystemAPI.TryGetSingletonEntity<Shockwave>(out var wave) ? wave : Entity.Null,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        // A single forward pass: each joint needs its parent's pose from this step.
        [BurstCompile]
        private partial struct PoseJob : IJobEntity
        {
            public BossSettings Settings;
            public Grid Grid;
            public Entity Player;
            public float2 Bounds;
            public ComponentLookup<LocalTransform> Transforms;
            public ComponentLookup<Invulnerability> Protection;
            public ComponentLookup<Emitter> Emitters;
            public ComponentLookup<BossForming> Forming;
            public ComponentLookup<ScreenShake> Shakes;
            public Entity Shake;
            public ComponentLookup<Shockwave> Waves;
            public Entity Wave;
            public float DeltaTime;

            private void Execute(ref BossBody body, ref BossArm arm, ref BossSpecial special, ref DynamicBuffer<BossJoint> joints)
            {
                if (body.Entrance.Active)
                {
                    Arrive(ref body, joints);
                    return;
                }

                body.Entrance = default;
                var previous = body.Phase;
                Move(ref body, ref arm, ref special, joints);
                if (joints[0].Role == BossRole.Core)
                {
                    body.Heartbeat = new CoreBeat(previous, body.Phase, Settings.Heartbeat);
                }

                Place(body, joints);
            }

            private void Arrive(ref BossBody body, DynamicBuffer<BossJoint> joints)
            {
                body.Entrance.Advance(DeltaTime, Settings.Entrance);
                var entrance = body.Entrance;
                entrance.Animate(ref body, joints, Settings.Entrance);
                Place(body, joints);
                var kick = entrance.Trauma(Settings.Entrance);
                if (kick > 0f && Shakes.HasComponent(Shake))
                {
                    ref var trauma = ref Shakes.GetRefRW(Shake).ValueRW.Trauma;
                    trauma = math.max(trauma, math.saturate(kick));
                }

                if (entrance.Active)
                {
                    return;
                }

                foreach (var joint in joints)
                {
                    if (Forming.HasComponent(joint.Part))
                    {
                        Forming.SetComponentEnabled(joint.Part, false);
                    }
                }

                // A ship near the top can be inside a socket when hitboxes switch on.
                if (Protection.HasComponent(Player))
                {
                    ref var protection = ref Protection.GetRefRW(Player).ValueRW;
                    protection.Remaining = math.max(protection.Remaining, protection.OnRespawn);
                }

                if (entrance.Growing && Waves.HasComponent(Wave))
                {
                    var slam = Shockwave.At(joints[0].Position);
                    slam.Entrance = true;
                    Waves[Wave] = slam;
                }
            }

            private void Move(ref BossBody body, ref BossArm arm, ref BossSpecial special, DynamicBuffer<BossJoint> joints)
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
                var power = math.saturate(1f - lostDrives * Settings.DriveShare);
                var travel = Settings.Travel * power;
                body.Travel = math.lerp(body.Travel, travel, math.saturate(DeltaTime * 4f));
                body.Pose(joints);
                body.RamStep = 0f;
                special.TriggeredMines = 0;
                if (Transforms.HasComponent(Player))
                {
                    var player = Transforms[Player].Position.xy;
                    var thrust = Settings.Travel > 0f ? body.Travel / Settings.Travel : power;
                    var previous = body.Route.Offset;
                    body.Route.Step(DeltaTime, joints, Settings, player, Bounds, thrust);
                    if (body.Route.Diving && !body.Route.Warning)
                    {
                        // Transfer only forward travel, excluding orbit, wall corrections and retreat.
                        var forward = math.normalizesafe(body.Route.Destination);
                        body.RamStep = math.max(0f, math.dot(body.Route.Offset - previous, forward));
                    }

                    special.Step(DeltaTime, joints, player, Bounds, arm.Intent != ArmIntent.None, ref Emitters, Settings);
                    if (special.Kind == SpecialKind.Web)
                    {
                        special.Web.Attach(Grid, special.Target, special.Tuning);
                    }

                    if (special.Kind == SpecialKind.None)
                    {
                        arm.Step(DeltaTime, body, joints, Settings, player, Bounds);
                    }
                }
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
