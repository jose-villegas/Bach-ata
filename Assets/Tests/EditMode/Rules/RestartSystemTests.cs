using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Rules
{
    internal class RestartSystemTests
    {
        private static readonly float3 SpawnPosition = new(0f, -6f, 0f);

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity rules;
        private Entity spawner;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("RestartSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<RestartSystem>();

            rules = entityManager.CreateEntity(typeof(GameState), typeof(InitialGameState));
            entityManager.SetComponentData(rules, new InitialGameState { Value = new GameState { Lives = 3 } });
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.GameOver, Score = 4200, Kills = 30, RoundsCleared = 2, ElapsedSeconds = 80f });

            spawner = entityManager.CreateEntity(typeof(EnemySpawner), typeof(InitialEnemySpawner));
            entityManager.SetComponentData(spawner, new InitialEnemySpawner { Value = new EnemySpawner { Interval = 1f, Timer = 1f } });
            entityManager.SetComponentData(spawner, new EnemySpawner { Interval = 0.4f, Phase = SpawnerPhase.Break });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(Health), typeof(LocalTransform), typeof(Invulnerability), typeof(PlayerSpawn));
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 3 });
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(4f, 2f, 0f)));
            entityManager.SetComponentData(player, new Invulnerability { OnRespawn = 2f });
            entityManager.SetComponentData(player, new PlayerSpawn { Position = SpawnPosition });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_Requested_NewRunCountsAgain()
        {
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.GameOver, Assisted = true });
            Request();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Ranked, Is.True);
        }

        [Test]
        public void Update_RequestedWithACheat_NeverCounts()
        {
            entityManager.AddComponentData(entityManager.CreateEntity(), new RestartRequest { Wins = 6, Assisted = true });

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Ranked, Is.False);
        }

        [Test]
        public void Update_Requested_ClearsLeftoverPickupsAndSparks()
        {
            entityManager.CreateEntity(typeof(Pickup));
            entityManager.CreateEntity(typeof(Spark));
            Request();

            system.Update(world.Unmanaged);

            Assert.That(Count<Pickup>() + Count<Spark>(), Is.EqualTo(0));
        }

        [Test]
        public void Update_Requested_ReturnsToTheStartingGun()
        {
            entityManager.AddComponentData(player, new Weapon { Timer = 0.5f });
            entityManager.AddComponentData(player, new WeaponLevel { Level = 2, Applied = 2 });
            Request();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<Weapon>(player).Timer, Is.EqualTo(0f));
            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Level, Is.EqualTo(0));
        }

        [Test]
        public void Update_NoRequest_ChangesNothing()
        {
            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Phase, Is.EqualTo(GamePhase.GameOver));
        }

        [Test]
        public void Update_Requested_ClearsEnemiesAndBulletsOnly()
        {
            entityManager.CreateEntity(typeof(EnemyTag));
            entityManager.CreateEntity(typeof(PlayerBulletTag));
            entityManager.CreateEntity(typeof(EnemyBulletTag));
            Request();

            system.Update(world.Unmanaged);

            Assert.That(Count<EnemyTag>() + Count<PlayerBulletTag>() + Count<EnemyBulletTag>(), Is.EqualTo(0));
            Assert.That(entityManager.Exists(player), Is.True);
            Assert.That(entityManager.Exists(spawner), Is.True);
        }

        [Test]
        public void Update_Requested_ResetsStateSpawnerAndPlayer()
        {
            Request();

            system.Update(world.Unmanaged);

            var state = entityManager.GetComponentData<GameState>(rules);
            Assert.That(state.Phase, Is.EqualTo(GamePhase.Playing));
            Assert.That(state.Lives, Is.EqualTo(3));
            Assert.That(state.Score + state.Kills + state.RoundsCleared, Is.EqualTo(0));
            Assert.That(state.ElapsedSeconds, Is.EqualTo(0f));

            Assert.That(entityManager.GetComponentData<EnemySpawner>(spawner).Interval, Is.EqualTo(1f));
            Assert.That(entityManager.GetComponentData<EnemySpawner>(spawner).Phase, Is.EqualTo(SpawnerPhase.Spawning));

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
            Assert.That(entityManager.GetComponentData<LocalTransform>(player).Position, Is.EqualTo(SpawnPosition));
            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.EqualTo(2f));
        }

        [Test]
        public void RunSeedVariesBothStreamsAndReplaysFromTheBakedValues()
        {
            var enemies = new EnemySpawner { Random = Random.CreateFromIndex(1942), RoundTarget = 8 };
            var worms = new WormSpawner { Random = Random.CreateFromIndex(7), Cycle = -4f };
            entityManager.SetComponentData(spawner, new InitialEnemySpawner { Value = enemies });
            var holes = entityManager.CreateEntity(typeof(WormSpawner), typeof(InitialWormSpawner));
            entityManager.SetComponentData(holes, new InitialWormSpawner { Value = worms });

            var first = RestartWithSeed(holes, 1);
            var second = RestartWithSeed(holes, uint.MaxValue);
            Assert.That(first.x, Is.Not.Zero.And.Not.EqualTo(first.y));
            Assert.That(first.y, Is.Not.Zero);
            Assert.That(second.x, Is.Not.Zero.And.Not.EqualTo(first.x));
            Assert.That(second.y, Is.Not.Zero.And.Not.EqualTo(first.y));
            Assert.That(RestartWithSeed(holes, 1), Is.EqualTo(first));

            var baked = new uint2(enemies.Random.state, worms.Random.state);
            Assert.That(RestartWithSeed(holes, 0), Is.EqualTo(baked));
            Assert.That(RestartWithSeed(holes, 1, BossGoal.Core), Is.EqualTo(baked));
        }

        [Test]
        public void Update_Requested_AShipStillCruisingStaysWhereItIs_ToFlyItselfHome()
        {
            entityManager.AddComponent<Cruising>(player);
            Request();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<LocalTransform>(player).Position, Is.EqualTo(new float3(4f, 2f, 0f)));
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
            Assert.That(entityManager.GetComponentData<GameState>(rules).Phase, Is.EqualTo(GamePhase.Playing));
        }

        // Restart resets the round, not the player's progress: the saved win count comes in on the request.
        [Test]
        public void Update_RequestedWithWins_KeepsTheWinCount()
        {
            entityManager.AddComponentData(entityManager.CreateEntity(), new RestartRequest { Wins = 2 });

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<GameState>(rules).Wins, Is.EqualTo(2));
        }

        [Test]
        public void Update_Requested_ConsumesTheRequest()
        {
            Request();

            system.Update(world.Unmanaged);

            Assert.That(Count<RestartRequest>(), Is.EqualTo(0));
        }

        [Test]
        public void Update_Requested_StopsALeftoverShockwaveAndDropsScarMarks()
        {
            var effects = entityManager.CreateEntity(typeof(Shockwave));
            entityManager.SetComponentData(effects, new Shockwave { Origin = new float2(1f, 2f), Radius = 6f, Active = true });
            entityManager.AddBuffer<ScarMark>(effects).Add(new ScarMark { Life = 1f });
            Request();

            system.Update(world.Unmanaged);

            Assert.That(entityManager.GetComponentData<Shockwave>(effects).Active, Is.False, "a frozen wave must not resume into the new round");
            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_RestartDuringLoom_ClearsTheRowAndStartsWithWorms()
        {
            entityManager.CreateEntity(typeof(EnemyTag), typeof(LoomFold));
            entityManager.CreateEntity(typeof(LoomDissolve));
            var waves = entityManager.CreateEntity(typeof(WormSpawner), typeof(InitialWormSpawner));
            entityManager.SetComponentData(waves, new WormSpawner { LoomTurn = true, LoomPass = 2, LoomSide = -1f });
            Request();

            system.Update(world.Unmanaged);

            Assert.That(Count<LoomFold>(), Is.Zero);
            Assert.That(Count<LoomDissolve>(), Is.Zero);
            var clock = entityManager.GetComponentData<WormSpawner>(waves);
            Assert.That(clock.LoomTurn, Is.False);
            Assert.That(clock.LoomPass, Is.Zero);
            Assert.That(clock.LoomSide, Is.Zero);
        }

        [Test]
        public void Update_Requested_ClosesEveryHole_AndTheWormsStartTheirClockAgain()
        {
            entityManager.CreateEntity(typeof(WormHole), typeof(GridHole));
            var worms = entityManager.CreateEntity(typeof(WormSpawner), typeof(InitialWormSpawner));
            entityManager.SetComponentData(worms, new InitialWormSpawner { Value = new WormSpawner { Timer = 4f } });
            Request();

            system.Update(world.Unmanaged);

            Assert.That(Count<WormHole>(), Is.EqualTo(0));
            Assert.That(entityManager.GetComponentData<WormSpawner>(worms).Timer, Is.EqualTo(4f));
        }

        private uint2 RestartWithSeed(Entity holes, uint seed, BossGoal practice = BossGoal.None)
        {
            var request = new RestartRequest { Seed = new RunSeed(seed), Practice = practice };
            entityManager.AddComponentData(entityManager.CreateEntity(), request);
            system.Update(world.Unmanaged);
            var game = entityManager.GetComponentData<GameState>(rules);
            Assert.That(game.Seed.Value, Is.EqualTo(practice == BossGoal.None ? seed : 0u));
            var wave = entityManager.GetComponentData<EnemySpawner>(spawner);
            var worms = entityManager.GetComponentData<WormSpawner>(holes);
            Assert.That(wave.RoundTarget, Is.EqualTo(8));
            Assert.That(worms.Cycle, Is.EqualTo(-4f));
            return new uint2(wave.Random.state, worms.Random.state);
        }

        private void Request()
        {
            entityManager.CreateEntity(typeof(RestartRequest));
        }

        private int Count<T>() where T : unmanaged, IComponentData
        {
            using var query = entityManager.CreateEntityQuery(typeof(T));
            return query.CalculateEntityCount();
        }
    }
}
