using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Player;
using LunarDeploy.Rendering;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Pickups
{
    /// <summary>
    /// Ages every pickup (flashing near the end, gone at zero) and applies the ones the player
    /// touches: health heals up to full, and past full starts a new life with what's left (lives
    /// are stacked health bars; the bar shows the top one), power raises the weapon level, and the
    /// shield adds a level to the shield, and the pickup's outline is stamped on the grid where it
    /// was taken. A handful of pickups at a
    /// time, so one single-threaded job. Runs before <see cref="CollisionSystem"/>, so a heal grabbed
    /// on the same step as a fatal hit lands first and saves the ship. Only runs while a pickup exists.
    /// </summary>
    [BurstCompile]
    [RequireMatchingQueriesForUpdate]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(MovementSystem))]
    [UpdateBefore(typeof(CollisionSystem))]
    public partial struct PickupSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new PickupJob
            {
                Player = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player) ? player : Entity.Null,
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Colliders = SystemAPI.GetComponentLookup<CircleCollider>(true),
                Health = SystemAPI.GetComponentLookup<Health>(),
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(),
                LevelStats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
                Shields = SystemAPI.GetComponentLookup<Shield>(),
                Popups = SystemAPI.GetBufferLookup<ScorePopup>(),
                Scars = SystemAPI.GetComponentLookup<DeathScar>(true),
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                Effects = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects) ? effects : Entity.Null,
                GameStates = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.TryGetSingletonEntity<GameState>(out var gameState) ? gameState : Entity.Null,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        /// <summary>
        /// Heals up to full. Past full, while a life slot is free, the rest starts a new life: the
        /// bar then shows that life holding what was left over (a third, for one pickup).
        /// </summary>
        internal static void Heal(ref Health health, ref GameState state, int amount)
        {
            var healed = math.min(health.Max - health.Value, amount);
            health.Value += healed;
            var rest = amount - healed;
            if (rest > 0 && state.Lives < state.MaxLives)
            {
                state.Lives++;
                health.Value = math.min(rest, health.Max);
            }
        }

        [BurstCompile]
        [WithPresent(typeof(Dead), typeof(SpriteHidden))]
        private partial struct PickupJob : IJobEntity
        {
            public Entity Player;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<CircleCollider> Colliders;
            public ComponentLookup<Health> Health;
            public ComponentLookup<WeaponLevel> Levels;
            [ReadOnly] public BufferLookup<WeaponLevelStats> LevelStats;
            public ComponentLookup<Shield> Shields;
            public BufferLookup<ScorePopup> Popups;
            [ReadOnly] public ComponentLookup<DeathScar> Scars;
            public BufferLookup<ScarMark> ScarMarks;
            public Entity Effects;
            public ComponentLookup<GameState> GameStates;
            public Entity GameStateEntity;
            public float DeltaTime;

            private void Execute(Entity entity, ref Pickup pickup, in LocalTransform transform, in CircleCollider collider, EnabledRefRW<Dead> dead, EnabledRefRW<SpriteHidden> hidden)
            {
                if (dead.ValueRO)
                {
                    return;
                }

                // Collection first: grabbing it on its last step still counts.
                if (Touches(transform.Position.xy, collider.Radius))
                {
                    Apply(pickup, transform.Position.xy);
                    Stamp(entity, transform);
                    dead.ValueRW = true;
                    return;
                }

                pickup.Life -= DeltaTime;
                if (pickup.Life <= 0f)
                {
                    dead.ValueRW = true;
                    return;
                }

                hidden.ValueRW = pickup.Life < pickup.BlinkFrom && PlayerBlinkSystem.IsHidden(pickup.Life, pickup.BlinkInterval);
            }

            private bool Touches(float2 position, float radius)
            {
                if (!Transforms.HasComponent(Player) || !Colliders.HasComponent(Player))
                {
                    return false;
                }

                var reach = radius + Colliders[Player].Radius;
                return math.distancesq(Transforms[Player].Position.xy, position) <= reach * reach;
            }

            private void Apply(in Pickup pickup, float2 position)
            {
                if (pickup.Kind == PickupKind.Health && Health.HasComponent(Player))
                {
                    var health = Health.GetRefRW(Player);
                    if (GameStates.HasComponent(GameStateEntity))
                    {
                        Heal(ref health.ValueRW, ref GameStates.GetRefRW(GameStateEntity).ValueRW, pickup.Amount);
                    }
                    else
                    {
                        health.ValueRW.Value = math.min(health.ValueRO.Max, health.ValueRO.Value + pickup.Amount);
                    }

                    Post(position, pickup.Amount, PopupKind.Heal);
                    return;
                }

                if (pickup.Kind == PickupKind.Power && Levels.HasComponent(Player) && LevelStats.HasBuffer(Player))
                {
                    var level = Levels.GetRefRW(Player);
                    var top = LevelStats[Player].Length - 1;
                    var raised = level.ValueRO.Level < top;
                    level.ValueRW.Level = math.min(top, level.ValueRO.Level + 1);
                    Post(position, level.ValueRO.Level, raised ? PopupKind.PowerUp : PopupKind.MaxPower);
                    return;
                }

                // Reaching the top level is announced as such, as is any pickup taken there.
                if (pickup.Kind == PickupKind.Shield && Shields.HasComponent(Player))
                {
                    var shield = Shields.GetRefRW(Player);
                    ShieldMath.Gain(ref shield.ValueRW);
                    Post(position, shield.ValueRO.Level, ShieldMath.AtTop(shield.ValueRO) ? PopupKind.MaxShield : PopupKind.ShieldUp);
                }
            }

            private void Stamp(Entity entity, in LocalTransform transform)
            {
                if (Scars.HasComponent(entity) && ScarMarks.HasBuffer(Effects))
                {
                    ScarMark.Post(ScarMarks[Effects], Scars[entity], transform);
                }
            }

            private void Post(float2 position, int value, PopupKind kind)
            {
                if (Popups.HasBuffer(Effects))
                {
                    ScorePopup.Post(Popups[Effects], position, value, kind);
                }
            }
        }
    }
}
