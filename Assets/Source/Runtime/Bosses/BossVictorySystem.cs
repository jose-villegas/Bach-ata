using BachAta.Combat;
using BachAta.Effects;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;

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
            new VictoryJob
            {
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                Health = SystemAPI.GetComponentLookup<Health>(true),
                Settings = SystemAPI.GetSingleton<BossSettings>(),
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
            public BossSettings Settings;
            public ComponentLookup<GameState> Games;
            public Entity Game;
            public ComponentLookup<Shockwave> Waves;
            public Entity Wave;
            // Only record this system-owned handle. The ECB evaluates the query on the main thread.
            [NativeDisableUnsafePtrRestriction] public EntityQuery Bullets;
            public EntityCommandBuffer Commands;

            private void Execute(Entity root, in BossBody body, ref DynamicBuffer<BossJoint> joints, in DynamicBuffer<BossPlate> plates)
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
                Disconnect(joints, defeat);
                if (!defeat)
                {
                    return;
                }

                Finish(ref game.ValueRW, joints[0]);
                Dead.SetComponentEnabled(root, true);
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
