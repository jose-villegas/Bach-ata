using BachAta.Combat;
using BachAta.Rules;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace BachAta.Bosses
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(GameRulesSystem))]
    [UpdateBefore(typeof(DeathSystem))]
    internal partial struct BossVictorySystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossBody>();
            state.RequireForUpdate<GameState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new VictoryJob
            {
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                Health = SystemAPI.GetComponentLookup<Health>(true),
                Games = SystemAPI.GetComponentLookup<GameState>(),
                Game = SystemAPI.GetSingletonEntity<GameState>(),
            }.Schedule();
        }

        [BurstCompile]
        private partial struct VictoryJob : IJobEntity
        {
            public ComponentLookup<Dead> Dead;
            [ReadOnly] public ComponentLookup<Health> Health;
            public ComponentLookup<GameState> Games;
            public Entity Game;

            private void Execute(Entity root, ref DynamicBuffer<BossJoint> joints)
            {
                var game = Games.GetRefRW(Game);
                var alive = 0;
                for (var i = 0; i < joints.Length; i++)
                {
                    ref var joint = ref joints.ElementAt(i);
                    if (joint.Part == Entity.Null)
                    {
                        continue;
                    }

                    if (Dead.IsComponentEnabled(joint.Part))
                    {
                        joint.Part = Entity.Null;
                    }
                    else
                    {
                        alive++;
                    }
                }

                var core = joints[0].Part;
                game.ValueRW.BossRemaining = game.ValueRO.Practice == BossGoal.Core
                    ? (core == Entity.Null ? 0 : Health[core].Value) : alive;
                if (game.ValueRO.BossRemaining != 0 || !game.ValueRO.IsPlaying)
                {
                    return;
                }

                game.ValueRW.Phase = GamePhase.Victory;
                game.ValueRW.RoundsCleared++;
                Dead.SetComponentEnabled(root, true);
                foreach (var joint in joints)
                {
                    if (joint.Part != Entity.Null)
                    {
                        Dead.SetComponentEnabled(joint.Part, true);
                    }
                }
            }
        }
    }
}
