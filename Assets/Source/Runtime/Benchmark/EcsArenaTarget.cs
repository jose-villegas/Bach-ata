using System.Threading;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace BachAta.Benchmark
{
    /// <summary>
    /// The arena on the real game: the same systems, jobs and renderer as play. Each reset restarts
    /// the round (the play-again path), then places the arena's enemies from the game's own enemy
    /// prefab with the arena's values, and sets the player's gun to the arena's.
    /// </summary>
    public sealed class EcsArenaTarget : IBenchmarkTarget
    {
        private readonly World world;
        private readonly EntityQuery gameState;
        private readonly EntityQuery stress;
        private readonly EntityQuery spawner;
        private readonly EntityQuery player;
        private readonly EntityQuery objects;
        private readonly Weapon originalWeapon;
        private readonly CircleCollider originalHitbox;

        public string Name => "ECS";

        public EcsArenaTarget(World world)
        {
            this.world = world;
            var entityManager = world.EntityManager;
            gameState = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            stress = entityManager.CreateEntityQuery(ComponentType.ReadWrite<Stress>());
            spawner = entityManager.CreateEntityQuery(ComponentType.ReadOnly<EnemySpawner>(), ComponentType.ReadOnly<EnemyPrefabElement>());
            player = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadWrite<Weapon>());

            // What the classic arena counts too: ships and bullets, not singletons or prefabs.
            objects = entityManager.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new[]
                {
                    ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<EnemyTag>(),
                    ComponentType.ReadOnly<PlayerBulletTag>(), ComponentType.ReadOnly<EnemyBulletTag>(),
                },
            });

            // Restart does not reset the gun or hitbox, so the arena's values are undone in Shutdown.
            var playerEntity = player.GetSingletonEntity();
            originalWeapon = entityManager.GetComponentData<Weapon>(playerEntity);
            originalHitbox = entityManager.GetComponentData<CircleCollider>(playerEntity);
        }

        public async Awaitable Reset(int level, CancellationToken cancellation)
        {
            SetStress(new Stress { Level = level, Arena = true });
            world.EntityManager.CreateEntity(typeof(RestartRequest));
            do
            {
                await Awaitable.NextFrameAsync(cancellation);
            }
            while (!gameState.TryGetSingleton(out GameState state) || !state.IsPlaying || state.ElapsedSeconds > 1f);

            SpawnEnemies();
            ArmPlayer();
        }

        public int CountObjects()
        {
            return objects.CalculateEntityCountWithoutFiltering();
        }

        public void Shutdown()
        {
            if (!world.IsCreated)
            {
                return;
            }

            SetStress(default);
            var entityManager = world.EntityManager;
            var playerEntity = player.GetSingletonEntity();
            entityManager.SetComponentData(playerEntity, originalWeapon);
            entityManager.SetComponentData(playerEntity, originalHitbox);
            entityManager.CreateEntity(typeof(RestartRequest));
            gameState.Dispose();
            stress.Dispose();
            spawner.Dispose();
            player.Dispose();
            objects.Dispose();
        }

        private void SetStress(Stress value)
        {
            if (stress.IsEmptyIgnoreFilter)
            {
                world.EntityManager.CreateEntity(typeof(Stress));
            }

            stress.SetSingleton(value);
        }

        // Direct EntityManager calls, not a command buffer: this runs between frames from managed
        // benchmark code, outside any system update, so there is no job it could race.
        private void SpawnEnemies()
        {
            var entityManager = world.EntityManager;
            var prefab = entityManager.GetBuffer<EnemyPrefabElement>(spawner.GetSingletonEntity())[0].Prefab;
            var bulletPrefab = entityManager.GetComponentData<Emitter>(prefab).BulletPrefab;
            var prefabTransform = entityManager.GetComponentData<LocalTransform>(prefab);

            for (var i = 0; i < BenchmarkArena.EnemyCount; i++)
            {
                var enemy = entityManager.Instantiate(prefab);
                var transform = prefabTransform;
                transform.Position.xy = (Vector2)BenchmarkArena.EnemyPosition(i);
                entityManager.SetComponentData(enemy, transform);
                entityManager.SetComponentData(enemy, new Velocity { Value = float2.zero });
                entityManager.SetComponentData(enemy, new CircleCollider { Radius = BenchmarkArena.EnemyRadius });
                entityManager.SetComponentData(enemy, new Emitter
                {
                    BulletPrefab = bulletPrefab,
                    Pattern = BenchmarkArena.VolleyPattern,
                    Count = BenchmarkArena.VolleyCount,
                    Interval = BenchmarkArena.VolleyInterval,
                    Timer = BenchmarkArena.FirstVolleyDelay(i),
                    BulletSpeed = BenchmarkArena.EnemyBulletSpeed,
                    SpinRadians = BenchmarkArena.VolleySpinRadians,
                });
            }
        }

        private void ArmPlayer()
        {
            var entityManager = world.EntityManager;
            var entity = player.GetSingletonEntity();

            var transform = entityManager.GetComponentData<LocalTransform>(entity);
            transform.Position.xy = new float2(0f, BenchmarkArena.PlayerY);
            entityManager.SetComponentData(entity, transform);
            entityManager.SetComponentData(entity, new CircleCollider { Radius = BenchmarkArena.PlayerRadius });

            // Restart grants respawn i-frames, which turn enemy-bullet collision off: not in the arena.
            var invulnerability = entityManager.GetComponentData<Invulnerability>(entity);
            invulnerability.Remaining = 0f;
            entityManager.SetComponentData(entity, invulnerability);

            var weapon = entityManager.GetComponentData<Weapon>(entity);
            weapon.Count = BenchmarkArena.PlayerFanCount;
            weapon.Interval = BenchmarkArena.PlayerFireInterval;
            weapon.SpreadRadians = BenchmarkArena.PlayerSpreadRadians;
            weapon.BulletSpeed = BenchmarkArena.PlayerBulletSpeed;
            weapon.Timer = 0f;
            entityManager.SetComponentData(entity, weapon);
        }
    }
}
