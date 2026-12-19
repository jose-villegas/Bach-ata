using LunarDeploy.Combat;
using LunarDeploy.Simulation;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Simulation
{
    internal class GameplaySystemGroupTests
    {
        private const float DeltaTime = 0.1f;

        private World world;
        private EntityManager entityManager;
        private GameplaySystemGroup group;
        private Entity mover;
        private Entity gameState;

        [SetUp]
        public void SetUp()
        {
            world = new World("GameplaySystemGroupTest");
            entityManager = world.EntityManager;
            group = world.GetOrCreateSystemManaged<GameplaySystemGroup>();
            group.AddSystemToUpdateList(world.CreateSystem<MovementSystem>());

            entityManager.CreateSingleton(new Playfield { HalfExtents = new float2(5f, 8f) });
            gameState = entityManager.CreateSingleton(new GameState { Lives = 1 });

            mover = entityManager.CreateEntity(typeof(LocalTransform), typeof(Velocity), typeof(Dead));
            entityManager.SetComponentData(mover, LocalTransform.Identity);
            entityManager.SetComponentData(mover, new Velocity { Value = new float2(1f, 0f) });
            entityManager.SetComponentEnabled<Dead>(mover, false);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_Playing_RunsGameplaySystems()
        {
            Step();

            Assert.That(PositionX(), Is.EqualTo(DeltaTime).Within(1e-5f));
        }

        [TestCase(GamePhase.Ready)]
        [TestCase(GamePhase.GameOver)]
        [TestCase(GamePhase.Victory)]
        public void Update_NotPlaying_FreezesGameplaySystems(GamePhase phase)
        {
            entityManager.SetComponentData(gameState, new GameState { Phase = phase });

            Step();

            Assert.That(PositionX(), Is.EqualTo(0f));
        }

        [Test]
        public void Update_PausedMidRound_FreezesGameplaySystems_UntilResumed()
        {
            var pause = entityManager.CreateEntity(typeof(GamePause));

            Step();
            Assert.That(PositionX(), Is.EqualTo(0f), "held still while paused");

            entityManager.DestroyEntity(pause);
            Step();
            Assert.That(PositionX(), Is.EqualTo(DeltaTime).Within(1e-5f), "moving again once resumed");
        }

        // The grid lives in this group so it freezes behind the result dialog; pin that membership.
        [Test]
        public void Update_NotPlaying_FreezesTheGrid()
        {
            group.AddSystemToUpdateList(world.CreateSystem<LunarDeploy.Effects.GridSystem>());
            var grid = entityManager.CreateEntity(typeof(LunarDeploy.Effects.Grid));
            entityManager.SetComponentData(grid, new LunarDeploy.Effects.Grid { Columns = 2, Rows = 2, Spacing = 1f, ScrollSpeed = 1f });
            entityManager.AddBuffer<LunarDeploy.Effects.GridDisplacement>(grid).Resize(4, Unity.Collections.NativeArrayOptions.ClearMemory);
            entityManager.AddBuffer<LunarDeploy.Effects.GridVelocity>(grid).Resize(4, Unity.Collections.NativeArrayOptions.ClearMemory);
            entityManager.SetComponentData(gameState, new GameState { Phase = GamePhase.GameOver });

            Step();

            Assert.That(entityManager.GetComponentData<LunarDeploy.Effects.Grid>(grid).Scroll, Is.EqualTo(0f));
        }

        private void Step()
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            group.Update();
            entityManager.CompleteAllTrackedJobs();
        }

        private float PositionX()
        {
            return entityManager.GetComponentData<LocalTransform>(mover).Position.x;
        }
    }
}
