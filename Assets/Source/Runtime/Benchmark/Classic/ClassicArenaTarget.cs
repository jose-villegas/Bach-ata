using System.Collections.Generic;
using System.Threading;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Benchmark.Classic
{
    /// <summary>
    /// The arena as a typical Unity game would build it: GameObjects, MonoBehaviours, pooling,
    /// SpriteRenderers and Physics2D triggers, on the same 60 Hz fixed step as the ECS simulation.
    /// The ECS game is frozen (Ready phase, empty field) while this runs, so the two don't compete.
    /// </summary>
    public sealed class ClassicArenaTarget : IBenchmarkTarget
    {
        // Unused layers; the matrix below lets only player bullets touch enemies and enemy bullets touch the player.
        private const int PlayerBulletLayer = 28;
        private const int EnemyBulletLayer = 29;
        private const int EnemyLayer = 30;
        private const int PlayerLayer = 31;
        private const float FixedStep = 1f / 60f;
        private const float MaximumStepTime = 0.1f;

        private static readonly int[] Layers = { PlayerBulletLayer, EnemyBulletLayer, EnemyLayer, PlayerLayer };
        private static readonly Color PlayerBulletColor = new(1f, 0.9f, 0.3f);
        private static readonly Color EnemyBulletColor = new(1f, 0.35f, 0.6f);
        private static readonly Color EnemyColor = new(1f, 0.45f, 0.25f);
        private static readonly Color PlayerColor = new(0.35f, 0.8f, 1f);

        private readonly World world;
        private readonly EntityQuery gameState;
        private readonly EntityQuery stress;
        private readonly List<ClassicEmitter> enemyGuns = new();
        private readonly Dictionary<(int, int), bool> ignoredBefore = new();
        private readonly float fixedStepBefore;
        private readonly float maximumStepBefore;
        private readonly GameObject root;
        private readonly Sprite sprite;
        private readonly ClassicPool playerBullets;
        private readonly ClassicPool enemyBullets;

        private ClassicEmitter playerGun;

        public string Name => "Classic GameObjects";

        public ClassicArenaTarget(World world, Vector2 playfieldHalfExtents)
        {
            this.world = world;
            gameState = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<GameState>());
            stress = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<Stress>());
            fixedStepBefore = Time.fixedDeltaTime;
            maximumStepBefore = Time.maximumDeltaTime;
            ConfigureLayers();

            root = new GameObject("ClassicArena");
            sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            var limit = playfieldHalfExtents + Vector2.one * MovementSystem.CullMargin;
            playerBullets = new ClassicPool(BulletTemplate("PlayerBullet", PlayerBulletLayer, PlayerBulletColor, new Vector2(0.12f, 0.45f), BenchmarkArena.PlayerBulletRadius), root.transform, limit);
            enemyBullets = new ClassicPool(BulletTemplate("EnemyBullet", EnemyBulletLayer, EnemyBulletColor, Vector2.one * 0.28f, BenchmarkArena.EnemyBulletRadius), root.transform, limit);
            BuildShips();
        }

        public async Awaitable Reset(int level, CancellationToken cancellation)
        {
            await FreezeEcs(cancellation);

            Time.fixedDeltaTime = FixedStep;
            Time.maximumDeltaTime = MaximumStepTime;
            playerBullets.ReleaseAll();
            enemyBullets.ReleaseAll();

            var multiplier = new Stress { Level = level }.Multiplier;
            for (var i = 0; i < enemyGuns.Count; i++)
            {
                ArmEnemy(enemyGuns[i], i);
                enemyGuns[i].Multiplier = multiplier;
            }

            ArmPlayer();
            playerGun.Multiplier = multiplier;
        }

        public int CountObjects()
        {
            return playerBullets.Active + enemyBullets.Active + enemyGuns.Count + 1;
        }

        public void Shutdown()
        {
            Object.Destroy(root);
            Object.Destroy(sprite);
            Time.fixedDeltaTime = fixedStepBefore;
            Time.maximumDeltaTime = maximumStepBefore;
            foreach (var pair in ignoredBefore)
            {
                Physics2D.IgnoreLayerCollision(pair.Key.Item1, pair.Key.Item2, pair.Value);
            }

            if (world.IsCreated)
            {
                stress.SetSingleton(default(Stress));
                world.EntityManager.CreateEntity(typeof(RestartRequest));
                gameState.Dispose();
                stress.Dispose();
            }
        }

        private static bool CanTouch(int a, int b)
        {
            return (a == PlayerBulletLayer && b == EnemyLayer) || (a == EnemyLayer && b == PlayerBulletLayer)
                || (a == EnemyBulletLayer && b == PlayerLayer) || (a == PlayerLayer && b == EnemyBulletLayer);
        }

        private void ConfigureLayers()
        {
            foreach (var a in Layers)
            {
                foreach (var b in Layers)
                {
                    if (a <= b)
                    {
                        ignoredBefore[(a, b)] = Physics2D.GetIgnoreLayerCollision(a, b);
                        Physics2D.IgnoreLayerCollision(a, b, !CanTouch(a, b));
                    }
                }
            }
        }

        // Empty field and a Ready phase: the ECS simulation does no work while the classic arena runs.
        private async Awaitable FreezeEcs(CancellationToken cancellation)
        {
            if (stress.IsEmptyIgnoreFilter)
            {
                world.EntityManager.CreateEntity(typeof(Stress));
            }

            stress.SetSingleton(new Stress { Arena = true });
            world.EntityManager.CreateEntity(typeof(RestartRequest));
            GameState state;
            do
            {
                await Awaitable.NextFrameAsync(cancellation);
            }
            while (!gameState.TryGetSingleton(out state) || !state.IsPlaying);

            state.Phase = GamePhase.Ready;
            gameState.SetSingleton(state);
        }

        private ClassicBullet BulletTemplate(string name, int layer, Color color, Vector2 size, float radius)
        {
            var bullet = Body(name, layer, color, size, radius);
            var body = bullet.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            bullet.SetActive(false);
            return bullet.AddComponent<ClassicBullet>();
        }

        private void BuildShips()
        {
            for (var i = 0; i < BenchmarkArena.EnemyCount; i++)
            {
                var enemy = Body("Enemy", EnemyLayer, EnemyColor, Vector2.one, BenchmarkArena.EnemyRadius);
                enemyGuns.Add(enemy.AddComponent<ClassicEmitter>());
            }

            playerGun = Body("Player", PlayerLayer, PlayerColor, Vector2.one * 0.5f, BenchmarkArena.PlayerRadius).AddComponent<ClassicEmitter>();
        }

        private void ArmEnemy(ClassicEmitter gun, int index)
        {
            gun.transform.position = BenchmarkArena.EnemyPosition(index);
            gun.Configure(enemyBullets, BenchmarkArena.VolleyPattern, BenchmarkArena.VolleyCount, BenchmarkArena.VolleyInterval,
                BenchmarkArena.FirstVolleyDelay(index), BenchmarkArena.EnemyBulletSpeed, 0f, BenchmarkArena.VolleySpinRadians, Vector2.down);
        }

        private void ArmPlayer()
        {
            playerGun.transform.position = new Vector2(0f, BenchmarkArena.PlayerY);
            playerGun.Configure(playerBullets, EmitterPattern.Aimed, BenchmarkArena.PlayerFanCount, BenchmarkArena.PlayerFireInterval,
                0f, BenchmarkArena.PlayerBulletSpeed, BenchmarkArena.PlayerSpreadRadians, 0f, Vector2.up);
        }

        // Unscaled root, so the collider radius is the arena's radius; the sprite is sized, not scaled.
        private GameObject Body(string name, int layer, Color color, Vector2 size, float radius)
        {
            var body = new GameObject(name) { layer = layer };
            body.transform.SetParent(root.transform, false);

            var renderer = body.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = size;

            var collider = body.AddComponent<CircleCollider2D>();
            collider.isTrigger = true;
            collider.radius = radius;
            return body;
        }
    }
}
