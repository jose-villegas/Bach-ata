using BachAta.Combat;
using BachAta.Effects;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerLifeSystem))]
    [UpdateBefore(typeof(GameRulesSystem))]
    [UpdateBefore(typeof(DeathSystem))]
    internal partial struct BossVictorySystem : ISystem
    {
        private EntityQuery bullets;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            bullets = SystemAPI.QueryBuilder().WithAll<EnemyBulletTag>().Build();
            state.RequireForUpdate<BossBody>();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingleton<WinRules>(out var rules);
            new VictoryJob
            {
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                Health = SystemAPI.GetComponentLookup<Health>(true),
                Settings = SystemAPI.GetSingleton<BossSettings>(),
                Prefabs = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Pickups = SystemAPI.GetComponentLookup<Pickup>(true),
                Field = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                Seed = state.GlobalSystemVersion,
                Rules = rules,
                Popups = SystemAPI.GetBufferLookup<ScorePopup>(),
                Effects = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects) ? effects : Entity.Null,
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Games = SystemAPI.GetComponentLookup<GameState>(),
                Game = SystemAPI.GetSingletonEntity<GameState>(),
                Waves = SystemAPI.GetComponentLookup<Shockwave>(),
                Wave = SystemAPI.TryGetSingletonEntity<Shockwave>(out var wave) ? wave : Entity.Null,
                Bullets = bullets,
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
            }.Schedule();
        }

        [BurstCompile]
        private partial struct VictoryJob : IJobEntity
        {
            public ComponentLookup<Dead> Dead;
            [ReadOnly] public ComponentLookup<Health> Health;
            [ReadOnly] public ComponentLookup<Explosion> Explosions;
            [ReadOnly] public ComponentLookup<LocalTransform> Prefabs;
            [ReadOnly] public ComponentLookup<Pickup> Pickups;
            public float2 Field;
            public uint Seed;
            public WinRules Rules;
            public BufferLookup<ScorePopup> Popups;
            public Entity Effects;
            public BossSettings Settings;
            public ComponentLookup<GameState> Games;
            public Entity Game;
            public ComponentLookup<Shockwave> Waves;
            public Entity Wave;
            // Only record this system-owned handle. The ECB evaluates the query on the main thread.
            [NativeDisableUnsafePtrRestriction] public EntityQuery Bullets;
            public EntityCommandBuffer Commands;

            private void Execute(Entity root, in BossBody body, in BossLoot loot, ref DynamicBuffer<BossJoint> joints, in DynamicBuffer<BossPlate> plates)
            {
                var game = Games.GetRefRW(Game);
                var alive = 0;
                var broken = Entity.Null;
                foreach (var joint in joints)
                {
                    if (joint.Part == Entity.Null)
                    {
                        continue;
                    }

                    if (Dead.IsComponentEnabled(joint.Part))
                    {
                        broken = joint.Part;
                    }
                    else
                    {
                        alive++;
                    }
                }

                var core = joints[0].Part;
                game.ValueRW.BossRemaining = game.ValueRO.Objective == BossGoal.Core
                    ? (core == Entity.Null || Dead.IsComponentEnabled(core) ? 0 : Health[core].Value) : alive;
                var defeat = game.ValueRO.BossRemaining == 0 && game.ValueRO.IsPlaying;
                if (broken == Entity.Null && !defeat)
                {
                    return;
                }

                var breakup = new BossBreakup { Body = body, Joints = joints, Plates = plates, Settings = Settings };
                breakup.Shed(Commands, root, Dead, defeat, game.ValueRO.Stage.Major,
                    Explosions.HasComponent(broken) ? Explosions[broken] : default);
                // A last-life trade still earns the kill. Only a victory can launch prizes.
                if (core != Entity.Null && Dead.IsComponentEnabled(core))
                {
                    PayCore(ref game.ValueRW, joints);
                }

                Disconnect(joints, defeat);
                if (!defeat)
                {
                    return;
                }

                Reward(loot, joints[0].Position, math.hash(new uint2(Seed, body.Seed)), game.ValueRO.Stage.Major);
                Finish(ref game.ValueRW, joints[0]);
                Dead.SetComponentEnabled(root, true);
            }

            private void PayCore(ref GameState game, DynamicBuffer<BossJoint> joints)
            {
                var total = 0;
                foreach (var joint in joints)
                {
                    // A simultaneous hit on another module has already paid through CollisionSystem.
                    if (joint.Part == Entity.Null || (joint.Role != BossRole.Core && Dead.IsComponentEnabled(joint.Part)))
                    {
                        continue;
                    }

                    var value = Settings.ScorePerHealth * Health[joint.Part].Max;
                    total += WinConditions.KillScore(value, game.RoundsCleared, Rules.ScoreBonusPerRound, Rules.ScoreStep);
                }

                game.Score += total;
                game.Kills++;
                if (Popups.HasBuffer(Effects))
                {
                    ScorePopup.Post(Popups[Effects], joints[0].Position, total, PopupKind.Score);
                }
            }

            private void Disconnect(DynamicBuffer<BossJoint> joints, bool defeat)
            {
                for (var i = 0; i < joints.Length; i++)
                {
                    ref var joint = ref joints.ElementAt(i);
                    if (joint.Part != Entity.Null && (defeat || Dead.IsComponentEnabled(joint.Part)))
                    {
                        Dead.SetComponentEnabled(joint.Part, true);
                        joint.Part = Entity.Null;
                    }
                }
            }

            // One guaranteed prize roll per victory, independent of ordinary drop caps and cooldowns.
            private void Reward(in BossLoot loot, float2 origin, uint seed, bool major)
            {
                var tuning = Settings.Rewards;
                var prizes = loot.Roll(seed, major, tuning);
                for (var i = 0; i < prizes.Length; i++)
                {
                    var prefab = prizes[i];
                    var pose = Prefabs[prefab];
                    pose.Position.xy = origin;
                    var pickup = Pickups[prefab];
                    pickup.Life += math.max(0f, tuning.ExtraLife);
                    var prize = Commands.Instantiate(prefab);
                    Commands.SetComponent(prize, pose);
                    Commands.SetComponent(prize, pickup);
                    Commands.AddComponent(prize, BossReward.Launch(tuning, origin, Field, i, prizes.Length));
                    if (loot.Spark != Entity.Null && tuning.TrailSpacing > 0f)
                    {
                        Commands.AddComponent(prize, new Explosion { SparkPrefab = loot.Spark });
                        Commands.AddComponent(prize, new Trail
                        {
                            LastPosition = origin, Started = true, Spacing = tuning.TrailSpacing,
                            Speed = tuning.TrailSpeed, Life = tuning.TrailLife, Scale = tuning.TrailScale,
                            SpreadRadians = math.radians(tuning.TrailDegrees),
                        });
                    }
                }
            }

            private void Finish(ref GameState game, in BossJoint centre)
            {
                game.RoundsCleared++;
                if (game.Practice != BossGoal.None)
                {
                    game.Phase = GamePhase.Victory;
                    return;
                }

                // GameRules sees both this round and its score before deciding if the level ended.
                game.Stage = default;
                Commands.DestroyEntity(Bullets, EntityQueryCaptureMode.AtPlayback);
                if (Waves.HasComponent(Wave))
                {
                    Waves[Wave] = Shockwave.At(centre.Position);
                }
            }
        }
    }
}
