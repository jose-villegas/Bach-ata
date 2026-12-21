using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Effects
{
    /// <summary>
    /// Grows the <see cref="Shockwave"/> and clears the board with it: every enemy and enemy bullet
    /// inside the ring is marked <see cref="Dead"/> as the edge reaches it, and enemies burst into
    /// their own sparks (no shake, no score: the wave is a reset, not a reward). Cleared enemies go
    /// back to the spawner, so the wave buys a breather but never finishes a round. Everything it
    /// clears leaves its outline on the grid, lasting <see cref="ShockwaveSettings.ScarLife"/> times
    /// a kill's, and pickups are stamped as the edge crosses them (they stay collectible). After the
    /// life and continue systems that start it, before the grid (which pushes along the ring) and the
    /// deaths. Chained jobs, so reading the wave never stalls the main thread: the few enemies and
    /// pickups in one job each (they write shared state), the bullets in parallel (their scars queue
    /// up, then one small job posts them). While no wave runs, every chunk is skipped at its first check.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerLifeSystem))]
    [UpdateBefore(typeof(GridSystem))]
    public partial struct ShockwaveSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Shockwave>();
            state.RequireForUpdate<ShockwaveSettings>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var effects = SystemAPI.GetSingletonEntity<Shockwave>();
            var settings = SystemAPI.GetSingleton<ShockwaveSettings>();
            state.Dependency = new GrowJob
            {
                Waves = SystemAPI.GetComponentLookup<Shockwave>(),
                Effects = effects,
                Settings = settings,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule(state.Dependency);

            state.Dependency = new ClearEnemiesJob
            {
                Waves = SystemAPI.GetComponentLookup<Shockwave>(true),
                Effects = effects,
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                SparkScale = settings.SparkScale,
                Spawners = SystemAPI.GetComponentLookup<EnemySpawner>(),
                Spawner = SystemAPI.TryGetSingletonEntity<EnemySpawner>(out var spawner) ? spawner : Entity.Null,
                Scars = SystemAPI.GetComponentLookup<DeathScar>(true),
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                ScarLife = settings.ScarLife,
                GameStates = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.TryGetSingletonEntity<GameState>(out var gameState) ? gameState : Entity.Null,
            }.Schedule(state.Dependency);

            // After the enemies: both write Dead bits, and job safety is per component type.
            var bulletScars = new NativeQueue<ScarMark>(state.WorldUpdateAllocator);
            state.Dependency = new ClearBulletsJob
            {
                Waves = SystemAPI.GetComponentLookup<Shockwave>(true),
                Effects = effects,
                Scars = SystemAPI.GetComponentLookup<DeathScar>(true),
                ScarMarks = bulletScars.AsParallelWriter(),
                ScarLife = settings.ScarLife,
            }.ScheduleParallel(state.Dependency);

            state.Dependency = new PostBulletScarsJob
            {
                Queued = bulletScars,
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                Effects = effects,
            }.Schedule(state.Dependency);

            state.Dependency = new StampPickupsJob
            {
                Waves = SystemAPI.GetComponentLookup<Shockwave>(true),
                Effects = effects,
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                ScarLife = settings.ScarLife,
                Step = settings.Speed * SystemAPI.Time.DeltaTime,
            }.Schedule(state.Dependency);
        }

        /// <summary>The radius after a step, and whether the wave is still running.</summary>
        internal static Shockwave Grow(Shockwave wave, in ShockwaveSettings settings, float deltaTime)
        {
            if (!wave.Active)
            {
                return wave;
            }

            wave.Radius += settings.Speed * deltaTime;
            wave.Active = wave.Radius < settings.MaxRadius;
            return wave;
        }

        /// <summary>Whether the ring has reached a position: inside it, while a wave runs.</summary>
        internal static bool Reached(in Shockwave wave, float2 position)
        {
            return wave.Active && !wave.Entrance && math.distancesq(position, wave.Origin) <= wave.Radius * wave.Radius;
        }

        /// <summary>Whether the ring's edge crossed a position this step, having grown by <paramref name="step"/>.</summary>
        internal static bool Crossed(in Shockwave wave, float2 position, float step)
        {
            return Reached(wave, position) && math.distance(position, wave.Origin) > wave.Radius - step;
        }

        /// <summary>A full board dies at once, so each enemy bursts with a fraction of its sparks (at least one).</summary>
        internal static int WaveSparks(int sparks, float scale)
        {
            return math.max(1, (int)math.round(sparks * scale));
        }

        [BurstCompile]
        private struct GrowJob : IJob
        {
            public ComponentLookup<Shockwave> Waves;
            public Entity Effects;
            public ShockwaveSettings Settings;
            public float DeltaTime;

            public void Execute()
            {
                Waves[Effects] = Grow(Waves[Effects], Settings, DeltaTime);
            }
        }

        [BurstCompile]
        [WithAll(typeof(EnemyTag))]
        [WithNone(typeof(HealthOwner), typeof(LoomFold), typeof(BossPart))]
        [WithPresent(typeof(Dead))]
        private partial struct ClearEnemiesJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public Entity Effects;
            [ReadOnly] public ComponentLookup<Explosion> Explosions;
            public BufferLookup<ExplosionEvent> Events;
            public float SparkScale;
            public ComponentLookup<EnemySpawner> Spawners;
            public Entity Spawner;
            [ReadOnly] public ComponentLookup<DeathScar> Scars;
            public BufferLookup<ScarMark> ScarMarks;
            public float ScarLife;
            public ComponentLookup<GameState> GameStates;
            public Entity GameStateEntity;
            private Shockwave wave;
            private bool minions;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                wave = Waves[Effects];
                minions = chunk.Has<Minion>();
                return wave.Active;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(Entity entity, in LocalTransform transform, EnabledRefRW<Dead> dead)
            {
                if (dead.ValueRO || !Reached(wave, transform.Position.xy))
                {
                    return;
                }

                dead.ValueRW = true;
                ReturnToRound();
                if (Scars.HasComponent(entity) && ScarMarks.HasBuffer(Effects))
                {
                    ScarMark.Post(ScarMarks[Effects], Scars[entity], transform, ScarLife);
                }

                if (Explosions.HasComponent(entity) && Events.HasBuffer(Effects))
                {
                    var burst = Explosions[entity];
                    burst.Trauma = 0f;
                    burst.SparkCount = WaveSparks(burst.SparkCount, SparkScale);
                    Events[Effects].Add(new ExplosionEvent { Position = transform.Position.xy, Explosion = burst });
                }
            }

            // Only regular enemies have a place in the round to give back.
            private void ReturnToRound()
            {
                if (!minions && Spawners.HasComponent(Spawner))
                {
                    SpawnerRounds.GiveBack(ref Spawners.GetRefRW(Spawner).ValueRW, 1);
                }

                if (GameStates.HasComponent(GameStateEntity))
                {
                    GameStates.GetRefRW(GameStateEntity).ValueRW.WaveKills++;
                }
            }
        }

        // Bullets only die and queue their scar: tens of thousands clear in parallel, and only the
        // few the ring reaches this step look up their outline.
        [BurstCompile]
        [WithAll(typeof(EnemyBulletTag))]
        [WithPresent(typeof(Dead))]
        private partial struct ClearBulletsJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public Entity Effects;
            [ReadOnly] public ComponentLookup<DeathScar> Scars;
            public NativeQueue<ScarMark>.ParallelWriter ScarMarks;
            public float ScarLife;
            private Shockwave wave;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                wave = Waves[Effects];
                return wave.Active;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(Entity entity, in LocalTransform transform, EnabledRefRW<Dead> dead)
            {
                if (dead.ValueRO || !Reached(wave, transform.Position.xy))
                {
                    return;
                }

                dead.ValueRW = true;
                if (Scars.TryGetComponent(entity, out var scar) && scar.Shape.IsCreated)
                {
                    ScarMarks.Enqueue(ScarMark.From(scar, transform, ScarLife));
                }
            }
        }

        [BurstCompile]
        private struct PostBulletScarsJob : IJob
        {
            public NativeQueue<ScarMark> Queued;
            public BufferLookup<ScarMark> ScarMarks;
            public Entity Effects;

            public void Execute()
            {
                if (!ScarMarks.HasBuffer(Effects))
                {
                    return;
                }

                var marks = ScarMarks[Effects];
                while (marks.Length < ScarMark.Capacity && Queued.TryDequeue(out var mark))
                {
                    marks.Add(mark);
                }
            }
        }

        // Pickups survive the wave: each is stamped once, on the step the edge crosses it. One
        // collected or expired this step already left (or never gets) its own mark.
        [BurstCompile]
        [WithAll(typeof(Pickup))]
        [WithPresent(typeof(Dead))]
        private partial struct StampPickupsJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public Entity Effects;
            public BufferLookup<ScarMark> ScarMarks;
            public float ScarLife;
            public float Step;
            private Shockwave wave;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                wave = Waves[Effects];
                return wave.Active && ScarMarks.HasBuffer(Effects);
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(in LocalTransform transform, in DeathScar scar, EnabledRefRO<Dead> dead)
            {
                if (!dead.ValueRO && Crossed(wave, transform.Position.xy, Step))
                {
                    ScarMark.Post(ScarMarks[Effects], scar, transform, ScarLife);
                }
            }
        }
    }
}
