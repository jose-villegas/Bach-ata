using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Player
{
    /// <summary>
    /// Ticks i-frames; on zero health spends a life, clears the board with a <see cref="Shockwave"/>
    /// from where the ship died and respawns, or ends the round.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    public partial struct PlayerLifeSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new LifeJob
            {
                GameState = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.GetSingletonEntity<GameState>(),
                DeltaTime = SystemAPI.Time.DeltaTime,
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                Effects = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects) ? effects : Entity.Null,
                Movements = SystemAPI.GetComponentLookup<PlayerMovement>(),
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(),
                Waves = SystemAPI.GetComponentLookup<Shockwave>(),
            }.Schedule();
        }

        [BurstCompile]
        [WithAll(typeof(PlayerTag))]
        private partial struct LifeJob : IJobEntity
        {
            public ComponentLookup<GameState> GameState;
            public Entity GameStateEntity;
            public float DeltaTime;
            [Unity.Collections.ReadOnly] public ComponentLookup<Explosion> Explosions;
            public BufferLookup<ExplosionEvent> Events;
            public Entity Effects;
            public ComponentLookup<PlayerMovement> Movements;
            public ComponentLookup<WeaponLevel> Levels;
            public ComponentLookup<Shockwave> Waves;

            private void Execute(Entity entity, ref Health health, ref Invulnerability invulnerability, ref LocalTransform transform, in PlayerSpawn spawn)
            {
                if (invulnerability.Remaining > 0f)
                {
                    invulnerability.Remaining -= DeltaTime;
                }

                if (health.Value > 0)
                {
                    return;
                }

                var gameState = GameState.GetRefRW(GameStateEntity);
                if (!gameState.ValueRO.IsPlaying)
                {
                    return;
                }

                if (Explosions.HasComponent(entity) && Events.HasBuffer(Effects))
                {
                    Events[Effects].Add(new ExplosionEvent { Position = transform.Position.xy, Explosion = Explosions[entity] });
                }

                gameState.ValueRW.LifeLosses++;
                gameState.ValueRW.LastLossPosition = transform.Position.xy;
                gameState.ValueRW.LastLossSeconds = gameState.ValueRO.ElapsedSeconds;
                gameState.ValueRW.Lives--;
                if (Levels.HasComponent(entity))
                {
                    var level = Levels.GetRefRW(entity);
                    level.ValueRW.Level = math.max(0, level.ValueRO.Level - 1);
                }

                if (gameState.ValueRO.Lives <= 0)
                {
                    gameState.ValueRW.Phase = GamePhase.GameOver;
                    return;
                }

                if (Waves.HasComponent(Effects))
                {
                    Waves[Effects] = Shockwave.At(transform.Position.xy);
                }

                health.Value = health.Max;
                transform.Position = spawn.Position;
                transform.Rotation = quaternion.identity;
                invulnerability.Remaining = invulnerability.OnRespawn;

                // A fresh ship starts level, not still banked from the moment it died.
                if (Movements.HasComponent(entity))
                {
                    Movements.GetRefRW(entity).ValueRW.Lean = 0f;
                }
            }
        }
    }
}
