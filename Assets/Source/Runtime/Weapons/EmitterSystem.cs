using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Weapons
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerMovementSystem))]
    [UpdateBefore(typeof(MovementSystem))]
    public partial struct EmitterSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Playfield>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player);
            SystemAPI.TryGetSingleton<Stress>(out var stress);
            var halfExtents = SystemAPI.GetSingleton<Playfield>().HalfExtents;
            var held = new NativeList<Entity>(state.WorldUpdateAllocator);
            if (!stress.IsActive && player != Entity.Null && SystemAPI.TryGetSingleton<VolleyGuard>(out var guard) && guard.Horizon > 0f)
            {
                ScheduleGuard(ref state, player, guard, halfExtents, held);
            }

            new EmitJob
            {
                Held = held,
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged)
                    .AsParallelWriter(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Player = player,
                HalfExtents = halfExtents,
                DeltaTime = SystemAPI.Time.DeltaTime,
                Multiplier = stress.Multiplier,
            }.ScheduleParallel();
        }

        private static float2 Aim(float2 origin, float2 player)
        {
            return math.normalizesafe(player - origin, new float2(0f, -1f));
        }

        private void ScheduleGuard(ref SystemState state, Entity player, VolleyGuard guard, float2 halfExtents, NativeList<Entity> held)
        {
            var options = new NativeReference<DodgeOptions>(state.WorldUpdateAllocator);
            SystemAPI.TryGetSingletonEntity<BossArm>(out var boss);
            var due = new DueJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                HalfExtents = halfExtents,
                Volleys = held,
            }.Schedule(state.Dependency);
            var setup = new PrepareJob
            {
                Volleys = held,
                Options = options,
                Guard = guard,
                Boss = boss,
                Webs = SystemAPI.GetComponentLookup<WebOutline>(true),
                HalfExtents = halfExtents,
            }.Schedule(due);
            // Each chunk narrows the same set. A step without a due volley skips every chunk.
            var filtered = new ThreatJob
            {
                Options = options,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule(setup);
            var links = new StationaryThreatJob
            {
                Options = options,
                Folds = SystemAPI.GetComponentLookup<LoomFold>(true),
            }.Schedule(filtered);
            state.Dependency = new DecideJob
            {
                Boss = boss,
                Arms = SystemAPI.GetComponentLookup<BossArm>(true),
                Specials = SystemAPI.GetComponentLookup<BossSpecial>(true),
                Volleys = held,
                Options = options,
                Emitters = SystemAPI.GetComponentLookup<Emitter>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Colliders = SystemAPI.GetComponentLookup<CircleCollider>(true),
                Player = player,
            }.Schedule(links);
        }

        [BurstCompile]
        [WithNone(typeof(BossForming))]
        private partial struct DueJob : IJobEntity
        {
            public NativeList<Entity> Volleys;
            public float2 HalfExtents;
            public float DeltaTime;

            private void Execute(Entity entity, in LocalTransform transform, in Emitter emitter)
            {
                if (emitter.Timer <= DeltaTime && math.all(math.abs(transform.Position.xy) <= HalfExtents))
                {
                    Volleys.Add(entity);
                }
            }
        }

        [BurstCompile]
        [WithAll(typeof(PlayerTag))]
        private partial struct PrepareJob : IJobEntity
        {
            public Entity Boss;
            [ReadOnly] public ComponentLookup<WebOutline> Webs;
            [ReadOnly] public NativeList<Entity> Volleys;
            public NativeReference<DodgeOptions> Options;
            public VolleyGuard Guard;
            public float2 HalfExtents;

            private void Execute(in LocalTransform transform, in PlayerMovement movement, in CircleCollider collider)
            {
                if (!Volleys.IsEmpty)
                {
                    var position = transform.Position.xy;
                    var speed = Webs.HasComponent(Boss) ? Webs.GetRefRO(Boss).ValueRO.SpeedAt(position) : 1f;
                    Options.Value = DodgeOptions.Create(position, HalfExtents - movement.BoundsMargin,
                        movement.Speed * speed, movement.FocusSpeed * speed, collider.Radius + Guard.Clearance, Guard.Reaction, Guard.Horizon);
                }
            }
        }

        [BurstCompile]
        [WithAny(typeof(EnemyTag), typeof(EnemyBulletTag))]
        [WithDisabled(typeof(Dead))]
        private partial struct ThreatJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            public NativeReference<DodgeOptions> Options;
            public float DeltaTime;

            private DodgeOptions remaining;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                remaining = Options.Value;
                return remaining.Mask != 0;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
                Options.Value = remaining;
            }

            private void Execute(in LocalTransform transform, in Velocity velocity, in CircleCollider collider)
            {
                // Existing threats move this tick; new bullets only appear at end-of-step playback.
                remaining.Exclude(transform.Position.xy + velocity.Value * DeltaTime, velocity.Value, collider.Radius);
            }
        }

        [BurstCompile]
        [WithAll(typeof(EnemyTag))]
        [WithNone(typeof(Velocity), typeof(BossForming))]
        [WithDisabled(typeof(Dead))]
        private partial struct StationaryThreatJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            public NativeReference<DodgeOptions> Options;
            [ReadOnly] public ComponentLookup<LoomFold> Folds;
            private DodgeOptions remaining;
            private bool isFold;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                remaining = Options.Value;
                isFold = chunk.Has<LoomFold>();
                return remaining.Mask != 0;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
                Options.Value = remaining;
            }

            private void Execute(Entity entity, in LocalTransform transform, in CircleCollider collider)
            {
                if (isFold)
                {
                    remaining.Exclude(Folds[entity]);
                    return;
                }

                // Worm links follow a curved trail. Only their current visible footprint is known here.
                if (collider.Radius > 0f)
                {
                    remaining.Exclude(transform.Position.xy, float2.zero, collider.Radius);
                }
            }
        }

        [BurstCompile]
        private struct DecideJob : IJob
        {
            public Entity Boss;
            [ReadOnly] public ComponentLookup<BossArm> Arms;
            [ReadOnly] public ComponentLookup<BossSpecial> Specials;
            [ReadOnly] public NativeReference<DodgeOptions> Options;
            [ReadOnly] public ComponentLookup<Emitter> Emitters;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<CircleCollider> Colliders;
            public Entity Player;
            public NativeList<Entity> Volleys;

            public void Execute()
            {
                var remaining = Options.Value;
                if (Boss != Entity.Null && remaining.Mask != 0)
                {
                    remaining.Exclude(Arms[Boss]);
                    if (Specials.HasComponent(Boss))
                    {
                        remaining.Exclude(Specials[Boss]);
                    }
                }

                if (remaining.Mask == 0)
                {
                    Volleys.Clear();
                    return;
                }

                // Test against all earlier accepted volleys. Compact the list to the vetoes.
                var held = 0;
                for (var i = 0; i < Volleys.Length; i++)
                {
                    var entity = Volleys[i];
                    var emitter = Emitters[entity];
                    var origin = Transforms[entity].Position.xy;
                    var aim = Aim(origin, Transforms[Player].Position.xy);
                    if (Colliders.HasComponent(emitter.BulletPrefab) &&
                        !VolleyGuard.Accept(ref remaining, emitter, origin, aim, Colliders[emitter.BulletPrefab].Radius))
                    {
                        Volleys[held++] = entity;
                    }
                }

                Volleys.ResizeUninitialized(held);
            }
        }

        [BurstCompile]
        [WithNone(typeof(BossForming))]
        private partial struct EmitJob : IJobEntity
        {
            public EntityCommandBuffer.ParallelWriter Commands;

            // Reads the player's position (aimed shots) and bullet prefab scales; nothing writes them here.
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public NativeList<Entity> Held;
            public Entity Player;
            public float2 HalfExtents;
            public float DeltaTime;
            public int Multiplier;

            private void Execute([ChunkIndexInQuery] int sortKey, Entity entity, ref Emitter emitter)
            {
                emitter.SinceFired += DeltaTime;
                emitter.Timer -= DeltaTime;
                if (emitter.Timer > 0f)
                {
                    return;
                }

                emitter.Timer += emitter.Interval;

                var origin = Transforms[entity].Position.xy;
                // Off-screen enemies hold fire, so nothing shoots from outside the player's view.
                if (math.any(math.abs(origin) > HalfExtents) || Held.Contains(entity))
                {
                    return;
                }

                var aim = new float2(0f, -1f);
                if (Transforms.HasComponent(Player))
                {
                    aim = Aim(origin, Transforms[Player].Position.xy);
                }

                var bulletTransform = Transforms[emitter.BulletPrefab];
                bulletTransform.Position.xy = origin;

                var count = emitter.Count * Multiplier;
                for (var i = 0; i < count; i++)
                {
                    var velocity = EmitterPatterns.ShotVelocity(emitter, i, count, aim);
                    var bullet = Commands.Instantiate(sortKey, emitter.BulletPrefab);
                    Commands.SetComponent(sortKey, bullet, bulletTransform);
                    Commands.SetComponent(sortKey, bullet, new Velocity { Value = velocity });
                }

                emitter.VolleyAngle += emitter.SpinRadians;
                emitter.SinceFired = 0f;
            }
        }
    }
}
