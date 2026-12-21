using BachAta.Combat;
using BachAta.Effects;
using BachAta.Pickups;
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
    [UpdateAfter(typeof(ShockwaveSystem))]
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
                Broods = SystemAPI.GetComponentLookup<BossBrood>(),
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                HasTarget = ship != Entity.Null,
                DeltaTime = dt,
            }.Schedule(gathered);
            var steered = new SteerJob
            {
                Settings = settings.Swarm,
                Flock = flock,
                Ship = ship,
                Transforms = transforms,
                DeltaTime = dt,
            }.ScheduleParallel(hatched);
            state.Dependency = new PopJob
            {
                Pod = settings.Brood,
                Trauma = settings.Swarm.PopTrauma,
                Effects = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects) ? effects : Entity.Null,
                Loops = SystemAPI.GetBufferLookup<ScarLoop>(),
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
            }.Schedule(steered);
        }

        // All neighbours come from the same fixed step, independent of steering job order.
        [BurstCompile]
        [WithDisabled(typeof(Dead))]
        private partial struct GatherJob : IJobEntity
        {
            public NativeList<Boid> Flock;

            private void Execute(Entity entity, in Minion minion, in LocalTransform pose, in Velocity velocity)
            {
                Flock.Add(new Boid { Entity = entity, Pod = minion.Pod, Position = pose.Position.xy, Velocity = velocity.Value });
            }
        }

        [BurstCompile]
        private partial struct HatchJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            public SwarmSettings Settings;
            public int Damage;
            public NativeList<Boid> Flock;
            public ComponentLookup<BossBrood> Broods;
            public ComponentLookup<Dead> Dead;
            public bool HasTarget;
            public float DeltaTime;

            private void Execute(in BossBody body, in BossLoot loot, in DynamicBuffer<BossJoint> joints)
            {
                RemoveOrphans();
                if (!HasTarget || body.Entrance.Active)
                {
                    return;
                }

                // Reserve slots before command playback, even when both timers fire together.
                var alive = Flock.Length;
                foreach (var joint in joints)
                {
                    if (joint.Role != BossRole.Brood || joint.Part == Entity.Null || Dead.IsComponentEnabled(joint.Part))
                    {
                        continue;
                    }

                    ref var brood = ref Broods.GetRefRW(joint.Part).ValueRW;
                    var count = brood.Advance(Settings, DeltaTime, alive);
                    if (count > 0)
                    {
                        Release(joint, brood, count, body.Seed, loot.Heart);
                        alive += count;
                    }
                }
            }

            private void RemoveOrphans()
            {
                for (var i = Flock.Length - 1; i >= 0; i--)
                {
                    var minion = Flock[i];
                    if (!Dead.HasComponent(minion.Pod) || Dead.IsComponentEnabled(minion.Pod))
                    {
                        Dead.SetComponentEnabled(minion.Entity, true);
                        Flock.RemoveAtSwapBack(i);
                    }
                }
            }

            private void Release(in BossJoint joint, in BossBrood brood, int count, uint seed, Entity heart)
            {
                var random = new Unity.Mathematics.Random(math.hash(new uint2(brood.Seed, brood.Beat)) | 1u);
                var angle = random.NextFloat(0f, 2f * math.PI);
                for (var i = 0; i < count; i++)
                {
                    math.sincos(angle + i * (2f * math.PI / count), out var s, out var c);
                    Hatch(joint, new float2(c, s), seed, heart);
                }
            }

            private void Hatch(in BossJoint joint, float2 direction, uint seed, Entity heart)
            {
                var child = Commands.CreateEntity();
                var start = joint.Position + direction * Settings.Radius;
                Commands.AddComponent(child, new Minion { Pod = joint.Part, Seed = seed, Remaining = Settings.Lifespan });
                Commands.AddComponent<EnemyTag>(child);
                Commands.AddComponent(child, LocalTransform.FromPosition(new float3(start, 0f)));
                Commands.AddComponent(child, new Velocity { Value = direction * Settings.Speed });
                Commands.AddComponent(child, new CircleCollider { Radius = Settings.Radius });
                Commands.AddComponent(child, new ContactDamage { Value = Damage });
                Commands.AddComponent(child, new Health { Value = 1, Max = 1 });
                Commands.AddComponent(child, new ScoreValue { Value = Settings.Score, Popup = PopupKind.MinionScore });
                if (heart != Entity.Null && Settings.HealthChance > 0f)
                {
                    Commands.AddComponent(child, new Drop { HealthPrefab = heart, HealthChance = Settings.HealthChance });
                }

                Commands.AddComponent<Dead>(child);
                Commands.SetComponentEnabled<Dead>(child, false);
            }
        }

        [BurstCompile]
        [WithAll(typeof(Dead))]
        private partial struct PopJob : IJobEntity
        {
            public BossModule Pod;
            public float Trauma;
            public Entity Effects;
            public BufferLookup<ScarLoop> Loops;
            [ReadOnly] public ComponentLookup<Explosion> Explosions;
            public BufferLookup<ExplosionEvent> Events;

            private void Execute(in Minion minion, in Health health, in LocalTransform pose, in Velocity velocity, in CircleCollider collider)
            {
                if (Loops.HasBuffer(Effects))
                {
                    BossScars.Minion(Loops[Effects], minion.Seed, Pod, pose.Position.xy, velocity.Value, collider.Radius);
                }

                // Expiry and losing the pod are silent. Shockwaves already play their own pops.
                if (health.Value > 0)
                {
                    return;
                }

                if (Events.HasBuffer(Effects) && Explosions.TryGetComponent(minion.Pod, out var source) && source.SparkPrefab != Entity.Null)
                {
                    var burst = source.Hit();
                    burst.Trauma = Trauma;
                    Events[Effects].Add(new ExplosionEvent { Position = pose.Position.xy, Explosion = burst });
                }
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
