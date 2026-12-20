using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Rules
{
    internal class QuitSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity rules;
        private Entity effects;
        private Entity player;
        private Entity grid;
        private BlobAssetReference<ScarShape> shape;

        [SetUp]
        public void SetUp()
        {
            world = new World("QuitSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<QuitSystem>();

            rules = entityManager.CreateEntity(typeof(GameState));
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.Playing, Score = 4200 });

            effects = entityManager.CreateEntity(typeof(Shockwave), typeof(ShockwaveSettings), typeof(ScarMark), typeof(ExplosionEvent));
            entityManager.SetComponentData(effects, new ShockwaveSettings { ScarLife = 1.5f, SparkScale = 0.5f });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(ShipCruise), typeof(Cruising), typeof(LocalTransform));
            entityManager.SetComponentData(player, new ShipCruise { Warmup = 1f, WarmupSeconds = 3f });
            entityManager.SetComponentEnabled<Cruising>(player, false);

            grid = entityManager.CreateEntity(typeof(GridCruise));
            entityManager.SetComponentData(grid, new GridCruise { Blend = 0f, RiseSeconds = 4f });

            var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref root.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            shape = builder.CreateBlobAssetReference<ScarShape>(Allocator.Persistent);
            builder.Dispose();
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            shape.Dispose();
        }

        [Test]
        public void Update_Quit_EveryEnemyDiesAsTheShockwaveKills_WithAScarAndSparks_AndNoShake()
        {
            var enemy = Enemy(new float2(1f, 2f));
            Quit();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.IsComponentEnabled<Dead>(enemy), Is.True);
            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks[0].Position, Is.EqualTo(new float2(1f, 2f)));
            Assert.That(marks[0].Life, Is.EqualTo(1.5f));
            var bursts = entityManager.GetBuffer<ExplosionEvent>(effects);
            Assert.That(bursts.Length, Is.EqualTo(1));
            Assert.That(bursts[0].Explosion.Trauma, Is.EqualTo(0f));
            Assert.That(bursts[0].Explosion.SparkCount, Is.EqualTo(5), "the wave's share of its sparks");
        }

        [Test]
        public void Update_Quit_AnEnemyAlreadyDyingDiesOnce()
        {
            var enemy = Enemy(new float2(1f, 2f));
            entityManager.SetComponentEnabled<Dead>(enemy, true);
            Quit();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_Quit_ClearsBulletsAndPickups_AndTheRequest()
        {
            entityManager.CreateEntity(typeof(PlayerBulletTag));
            entityManager.CreateEntity(typeof(EnemyBulletTag));
            entityManager.CreateEntity(typeof(Pickup));
            entityManager.CreateEntity(typeof(LoomDissolve));
            Quit();

            system.Update(world.Unmanaged);

            Assert.That(Count<PlayerBulletTag>() + Count<EnemyBulletTag>() + Count<Pickup>() + Count<QuitRequest>(), Is.EqualTo(0));
            Assert.That(Count<LoomDissolve>(), Is.Zero);
        }

        [Test]
        public void Update_Quit_ReturnsToTheIntro_TheShipCruisingFromRest_TheGridRising()
        {
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));
            Quit();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Phase, Is.EqualTo(GamePhase.Ready));
            Assert.That(entityManager.GetComponentData<GameState>(rules).Score, Is.EqualTo(4200), "START resets the round");
            Assert.That(entityManager.IsComponentEnabled<Cruising>(player), Is.True);
            Assert.That(entityManager.GetComponentData<ShipCruise>(player).Warmup, Is.EqualTo(0f));
            Assert.That(entityManager.GetComponentData<GridCruise>(grid).Blend, Is.EqualTo(GridCruise.Waking));
            Assert.That(entityManager.GetComponentData<Shockwave>(effects).Active, Is.False, "a wave in flight stops");
        }

        [Test]
        public void Update_QuitAfterAGameOver_TheShipIsWholeWithItsStartingLives_TheScoreKept()
        {
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.GameOver, Lives = 0, Score = 4200 });
            entityManager.AddComponentData(rules, new InitialGameState { Value = new GameState { Phase = GamePhase.Playing, Lives = 3 } });
            entityManager.AddComponentData(player, new Health { Value = 0, Max = 5 });
            Quit();

            system.Update(world.Unmanaged);

            var gameState = entityManager.GetComponentData<GameState>(rules);
            Assert.That(gameState.Phase, Is.EqualTo(GamePhase.Ready));
            Assert.That(gameState.Lives, Is.EqualTo(3));
            Assert.That(gameState.Score, Is.EqualTo(4200), "START resets the rest of the round");
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(5));
        }

        [Test]
        public void Update_NoQuit_DoesNothing()
        {
            Enemy(new float2(1f, 2f));

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Phase, Is.EqualTo(GamePhase.Playing));
            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(0));
        }

        private Entity Enemy(float2 position)
        {
            var enemy = entityManager.CreateEntity(typeof(EnemyTag), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentEnabled<Dead>(enemy, false);
            entityManager.SetComponentData(enemy, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.AddComponentData(enemy, new DeathScar { Shape = shape, Color = new float4(1f, 0.5f, 0.2f, 1f) });
            entityManager.AddComponentData(enemy, new Explosion { SparkCount = 10, Trauma = 0.4f });
            return enemy;
        }

        private void Quit()
        {
            entityManager.CreateEntity(typeof(QuitRequest));
        }

        private int Count<T>()
        {
            using var query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return query.CalculateEntityCount();
        }
    }
}
