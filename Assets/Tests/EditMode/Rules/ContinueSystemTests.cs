using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Rules
{
    internal class ContinueSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity game;
        private Entity player;
        private Entity effects;

        [SetUp]
        public void SetUp()
        {
            world = new World("ContinueSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<ContinueSystem>();

            game = entityManager.CreateEntity(typeof(GameState));
            entityManager.SetComponentData(game, new GameState
            {
                Phase = GamePhase.Victory, Score = 12000, Kills = 40, RoundsCleared = 5, ElapsedSeconds = 90f, Wins = 1, Lives = 2,
            });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(Invulnerability));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(1f, -6f, 0f)));
            entityManager.SetComponentData(player, new Invulnerability { OnRespawn = 2f });

            effects = entityManager.CreateEntity(typeof(Shockwave));
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_AfterVictory_KeepsTheRun_RaisesTheLevel_ResetsObjectives()
        {
            entityManager.CreateEntity(typeof(ContinueRequest));

            system.Update(world.Unmanaged);

            var state = entityManager.GetComponentData<GameState>(game);
            Assert.That(state.Phase, Is.EqualTo(GamePhase.Playing));
            Assert.That(state.Wins, Is.EqualTo(2), "targets grow with the level");
            Assert.That(state.Score, Is.EqualTo(12000), "the run keeps its score");
            Assert.That(state.Lives, Is.EqualTo(2));
            Assert.That(WinConditions.Progress(WinConditionKind.ReachScore, state), Is.EqualTo(0f), "objectives start over");
            Assert.That(WinConditions.Progress(WinConditionKind.ClearRounds, state), Is.EqualTo(0f));
        }

        [Test]
        public void ContinuePreservesTheRunSeedAndBothAdvancedStreams()
        {
            var state = entityManager.GetComponentData<GameState>(game);
            state.Seed = new RunSeed(123);
            entityManager.SetComponentData(game, state);
            var waves = state.Seed.Stream(Random.CreateFromIndex(1942));
            var worms = state.Seed.Stream(Random.CreateFromIndex(7));
            waves.NextUInt();
            worms.NextUInt();
            var enemies = entityManager.CreateSingleton(new EnemySpawner { Random = waves });
            var holes = entityManager.CreateSingleton(new WormSpawner { Random = worms });
            entityManager.CreateEntity(typeof(ContinueRequest));

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(game).Seed, Is.EqualTo(state.Seed));
            Assert.That(entityManager.GetComponentData<EnemySpawner>(enemies).Random.state, Is.EqualTo(waves.state));
            Assert.That(entityManager.GetComponentData<WormSpawner>(holes).Random.state, Is.EqualTo(worms.state));
        }

        [Test]
        public void Update_AfterVictory_ClearsTheBoardFromTheShip()
        {
            entityManager.CreateEntity(typeof(ContinueRequest));

            system.Update(world.Unmanaged);

            var wave = entityManager.GetComponentData<Shockwave>(effects);
            Assert.That(wave.Active, Is.True);
            Assert.That(wave.Origin, Is.EqualTo(new float2(1f, -6f)));
            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.EqualTo(2f));
        }

        [Test]
        public void Update_NotAVictory_OnlyConsumesTheRequest()
        {
            var state = entityManager.GetComponentData<GameState>(game);
            state.Phase = GamePhase.GameOver;
            entityManager.SetComponentData(game, state);
            entityManager.CreateEntity(typeof(ContinueRequest));

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(game).Phase, Is.EqualTo(GamePhase.GameOver));
            Assert.That(entityManager.GetComponentData<Shockwave>(effects).Active, Is.False);
            using var requests = entityManager.CreateEntityQuery(typeof(ContinueRequest));
            Assert.That(requests.IsEmpty, Is.True);
        }

        [Test]
        public void Update_AfterVictory_WithAWaveAlreadyOut_RestartsItFromTheShip()
        {
            entityManager.SetComponentData(effects, new Shockwave { Origin = new float2(-3f, 4f), Radius = 5f, Active = true });
            entityManager.CreateEntity(typeof(ContinueRequest));

            system.Update(world.Unmanaged);

            var wave = entityManager.GetComponentData<Shockwave>(effects);
            Assert.That(wave.Origin, Is.EqualTo(new float2(1f, -6f)));
            Assert.That(wave.Radius, Is.EqualTo(0f));
        }
    }
}
