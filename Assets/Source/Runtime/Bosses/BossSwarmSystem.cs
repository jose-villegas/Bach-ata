using BachAta.Combat;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(BossVictorySystem))]
    [UpdateBefore(typeof(DeathSystem))]
    internal partial struct BossSwarmSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossBrood>();
            state.RequireForUpdate<BossSettings>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<BossSettings>();
            var dt = SystemAPI.Time.DeltaTime;
            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var ship);
            var transforms = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var flock = new NativeList<Boid>(BossBrood.MaxActive, state.WorldUpdateAllocator);
            var gathered = new GatherJob { Flock = flock }.Schedule(state.Dependency);
            var hatched = new HatchJob
            {
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                Settings = settings.Swarm,
                Damage = settings.ContactDamage,
                Flock = flock,
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                HasTarget = ship != Entity.Null,
                DeltaTime = dt,
            }.Schedule(gathered);
            state.Dependency = new SteerJob
            {
                Settings = settings.Swarm,
                Flock = flock,
                Ship = ship,
                Transforms = transforms,
                DeltaTime = dt,
            }.ScheduleParallel(hatched);
        }

        // All neighbours come from the same fixed step, independent of steering job order.
        [BurstCompile]
        [WithAll(typeof(Minion))]
        [WithDisabled(typeof(Dead))]
        private partial struct GatherJob : IJobEntity
        {
            public NativeList<Boid> Flock;

            private void Execute(Entity entity, in LocalTransform pose, in Velocity velocity)
            {
                Flock.Add(new Boid { Entity = entity, Position = pose.Position.xy, Velocity = velocity.Value });
            }
        }

        [BurstCompile]
        private partial struct HatchJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            public SwarmSettings Settings;
            public int Damage;
            [ReadOnly] public NativeList<Boid> Flock;
            public ComponentLookup<Dead> Dead;
            public bool HasTarget;
            public float DeltaTime;

            private void Execute(Entity pod, ref BossBrood brood, in LocalTransform pose)
            {
                // Destruction on a beat must win over the queued hatch.
                if (Dead.IsComponentEnabled(pod))
                {
                    foreach (var minion in Flock)
                    {
                        Dead.SetComponentEnabled(minion.Entity, true);
                    }

                    return;
                }

                if (!HasTarget)
                {
                    return;
                }

                var count = brood.Advance(Settings, DeltaTime, Flock.Length);
                if (count == 0)
                {
                    return;
                }

                var random = new Unity.Mathematics.Random(math.hash(new uint2(brood.Seed, brood.Beat)) | 1u);
                var angle = random.NextFloat(0f, 2f * math.PI);
                for (var i = 0; i < count; i++)
                {
                    math.sincos(angle + i * (2f * math.PI / count), out var s, out var c);
                    Hatch(pose.Position.xy, new float2(c, s));
                }
            }

            private void Hatch(float2 centre, float2 direction)
            {
                var child = Commands.CreateEntity();
                var start = centre + direction * Settings.Radius;
                Commands.AddComponent(child, new Minion { Remaining = Settings.Lifespan });
                Commands.AddComponent<EnemyTag>(child);
                Commands.AddComponent(child, LocalTransform.FromPosition(new float3(start, 0f)));
                Commands.AddComponent(child, new Velocity { Value = direction * Settings.Speed });
                Commands.AddComponent(child, new CircleCollider { Radius = Settings.Radius });
                Commands.AddComponent(child, new ContactDamage { Value = Damage });
                Commands.AddComponent(child, new Health { Value = 1, Max = 1 });
                Commands.AddComponent<Dead>(child);
                Commands.SetComponentEnabled<Dead>(child, false);
            }
        }

        [BurstCompile]
        [WithPresent(typeof(Dead))]
        private partial struct SteerJob : IJobEntity
        {
            public SwarmSettings Settings;
            [ReadOnly] public NativeList<Boid> Flock;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public Entity Ship;
            public float DeltaTime;

            private void Execute(Entity entity, in LocalTransform pose, ref Minion minion, ref Velocity velocity, EnabledRefRW<Dead> dead)
            {
                minion.Remaining -= DeltaTime;
                if (dead.ValueRO || minion.Remaining <= 0f || !Transforms.HasComponent(Ship))
                {
                    dead.ValueRW = true;
                    return;
                }

                var self = new Boid { Entity = entity, Position = pose.Position.xy, Velocity = velocity.Value };
                velocity.Value = self.Steer(Settings, Flock, Transforms[Ship].Position.xy, DeltaTime);
            }
        }
    }
}
