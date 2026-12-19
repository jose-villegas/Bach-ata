using LunarDeploy.Combat;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Player
{
    internal class PlayerLifeSystemTests
    {
        private const float DeltaTime = 0.1f;
        private const float OnRespawn = 2f;
        private static readonly float3 SpawnPosition = new(0f, -6f, 0f);

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("PlayerLifeSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<PlayerLifeSystem>();

            entityManager.CreateSingleton(new GameState { Score = 0, Lives = 3 });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(Health), typeof(Invulnerability), typeof(LocalTransform), typeof(PlayerSpawn));
            entityManager.SetComponentData(player, new Health { Value = 5, Max = 5 });
            entityManager.SetComponentData(player, new Invulnerability { Remaining = 0f, OnHit = 1f, OnRespawn = OnRespawn });
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(3f, 3f, 0f)));
            entityManager.SetComponentData(player, new PlayerSpawn { Position = SpawnPosition });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_HealthAtZeroWithLivesRemaining_SpendsLifeAndRespawns()
        {
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 5 });

            Step();

            Assert.That(GetGameState().Lives, Is.EqualTo(2));
            Assert.That(GetGameState().LifeLosses, Is.EqualTo(1));
            Assert.That(GetGameState().LastLossPosition, Is.EqualTo(new float2(3f, 3f)));
            Assert.That(GetGameState().Phase, Is.EqualTo(GamePhase.Playing));
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(5));
            Assert.That(entityManager.GetComponentData<LocalTransform>(player).Position, Is.EqualTo(SpawnPosition));
            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.EqualTo(OnRespawn));
        }

        [Test]
        public void Update_Respawn_ComesBackLevelNotBanked()
        {
            entityManager.AddComponentData(player, new PlayerMovement { Lean = 0.9f });
            var banked = LocalTransform.FromPositionRotation(new float3(3f, 3f, 0f), quaternion.RotateY(0.5f));
            entityManager.SetComponentData(player, banked);
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 5 });

            Step();

            Assert.That(entityManager.GetComponentData<PlayerMovement>(player).Lean, Is.EqualTo(0f));
            Assert.That(entityManager.GetComponentData<LocalTransform>(player).Rotation, Is.EqualTo(quaternion.identity));
        }

        [Test]
        public void Update_LifeLost_DropsOneWeaponLevel()
        {
            entityManager.AddComponentData(player, new WeaponLevel { Level = 2, Applied = 2 });
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 5 });

            Step();

            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Level, Is.EqualTo(1));
        }

        [Test]
        public void Update_HealthAtZeroOnLastLife_SetsPhaseGameOver()
        {
            SetLives(1);
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 5 });

            Step();

            Assert.That(GetGameState().Lives, Is.EqualTo(0));
            Assert.That(GetGameState().Phase, Is.EqualTo(GamePhase.GameOver));
            Step();
            Assert.That(GetGameState().LifeLosses, Is.EqualTo(1));
            Assert.That(GetGameState().LastLossPosition, Is.EqualTo(new float2(3f, 3f)));
        }

        [Test]
        public void Update_AlreadyGameOver_DoesNotSpendAnotherLife()
        {
            SetLives(0);
            SetGameOver(true);
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 5 });

            Step();

            Assert.That(GetGameState().Lives, Is.EqualTo(0));
        }

        [Test]
        public void Update_InvulnerabilityRemaining_TicksDownByDeltaTime()
        {
            entityManager.SetComponentData(player, new Invulnerability { Remaining = 1f, OnHit = 1f, OnRespawn = OnRespawn });

            Step();

            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.EqualTo(1f - DeltaTime).Within(1e-5f));
        }

        private void SetLives(int lives)
        {
            var gameStateEntity = entityManager.CreateEntityQuery(typeof(GameState)).GetSingletonEntity();
            var gameState = entityManager.GetComponentData<GameState>(gameStateEntity);
            gameState.Lives = lives;
            entityManager.SetComponentData(gameStateEntity, gameState);
        }

        private void SetGameOver(bool gameOver)
        {
            var gameStateEntity = entityManager.CreateEntityQuery(typeof(GameState)).GetSingletonEntity();
            var gameState = entityManager.GetComponentData<GameState>(gameStateEntity);
            gameState.Phase = gameOver ? GamePhase.GameOver : GamePhase.Playing;
            entityManager.SetComponentData(gameStateEntity, gameState);
        }

        private GameState GetGameState()
        {
            return entityManager.CreateEntityQuery(typeof(GameState)).GetSingleton<GameState>();
        }

        private void Step()
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
