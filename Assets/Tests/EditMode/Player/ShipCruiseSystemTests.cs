using LunarDeploy.Effects;
using LunarDeploy.Input;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Player
{
    internal class ShipCruiseSystemTests
    {
        private const float DeltaTime = 1f / 60f;

        private static readonly float3 Spawn = new(0f, -6f, 0f);

        private World world;
        private EntityManager entityManager;
        private SystemHandle cruise;
        private SystemHandle movement;
        private Entity player;
        private Entity rules;

        [SetUp]
        public void SetUp()
        {
            world = new World("ShipCruiseTest");
            entityManager = world.EntityManager;
            cruise = world.CreateSystem<ShipCruiseSystem>();
            movement = world.CreateSystem<PlayerMovementSystem>();

            entityManager.CreateSingleton(new Playfield { HalfExtents = new float2(4.5f, 8f) });
            entityManager.CreateSingleton(new PlayerInput { Move = new float2(1f, 0f) });
            rules = entityManager.CreateSingleton(new GameState { Phase = GamePhase.Ready });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(PlayerMovement), typeof(PlayerSpawn), typeof(ShipCruise), typeof(Cruising));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(Spawn));
            entityManager.SetComponentData(player, new PlayerMovement { Speed = 9f, FocusSpeed = 3f, BoundsMargin = 0.5f, LeanSharpness = 10f });
            entityManager.SetComponentData(player, new PlayerSpawn { Position = Spawn });
            entityManager.SetComponentData(player, new ShipCruise
            {
                Speed = 4.5f, ReturnSpeed = 9f, Centre = new float2(0f, -2f), Reach = new float2(3f, 4f), Periods = new float2(7f, 11f),
                WarmupSeconds = 3f, Warmup = 1f,
            });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Wander_StaysInsideTheLimit_AndCoversTheReach()
        {
            var settings = new ShipCruise { Centre = new float2(0f, -2f), Reach = new float2(3f, 4f), Periods = new float2(7f, 11f) };
            var limit = new float2(2.5f, 7.5f);
            var low = new float2(float.MaxValue);
            var high = new float2(float.MinValue);
            for (var clock = 0f; clock < 77f; clock += 0.05f)
            {
                var point = ShipCruiseSystem.Wander(settings, clock, limit);
                low = math.min(low, point);
                high = math.max(high, point);
            }

            Assert.That(low.x, Is.EqualTo(-2.5f).Within(1e-4f), "clamped to the limit");
            Assert.That(high.x, Is.EqualTo(2.5f).Within(1e-4f));
            Assert.That(low.y, Is.EqualTo(-6f).Within(0.01f));
            Assert.That(high.y, Is.EqualTo(2f).Within(0.01f));
        }

        [Test]
        public void Update_BehindTheMenu_TheShipFliesItself_AndIgnoresTheInput()
        {
            var path = 0f;
            var previous = Spawn.xy;
            for (var i = 0; i < 600; i++)
            {
                Step();
                path += math.distance(previous, Position());
                previous = Position();
            }

            Assert.That(path, Is.GreaterThan(10f), "it kept moving");
            Assert.That(path, Is.LessThanOrEqualTo(4.5f * 10f + 1e-3f), "never faster than its cruise speed");
            Assert.That(entityManager.IsComponentEnabled<Cruising>(player), Is.True);
            Assert.That(math.abs(Position().x), Is.LessThanOrEqualTo(4f), "inside the playfield");
        }

        [Test]
        public void Update_OnceTheRoundStarts_TheShipFliesHome_ThenThePlayerHasIt()
        {
            for (var i = 0; i < 300; i++)
            {
                Step();
            }

            var away = math.distance(Position(), Spawn.xy);
            Assert.That(away, Is.GreaterThan(1f));
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.Playing });

            Step();
            Assert.That(math.distance(Position(), Spawn.xy), Is.EqualTo(away - 9f * DeltaTime).Within(1e-3f), "home at its return speed, the input ignored");

            // Hands off: on the step it lands it is the player's, so the input would carry it on at once.
            SetInput(float2.zero);
            var steps = 1;
            while (entityManager.IsComponentEnabled<Cruising>(player) && steps < 600)
            {
                Step();
                steps++;
            }

            Assert.That(Position(), Is.EqualTo(Spawn.xy));
            Assert.That(entityManager.IsComponentEnabled<Cruising>(player), Is.False);

            SetInput(new float2(1f, 0f));
            Step();
            Assert.That(Position().x, Is.EqualTo(9f * DeltaTime).Within(1e-4f), "the input moves it now");
        }

        [Test]
        public void Settle_HeldBehindTheMenu_ThenEasesToTheGameplayGrid()
        {
            var grid = new GridCruise { SettleSeconds = 1.5f, Blend = 1f };

            Assert.That(GridSystem.Settle(grid, true, 1f), Is.EqualTo(1f));

            grid.Blend = GridSystem.Settle(grid, false, 0.75f);
            Assert.That(grid.Blend, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(grid.Weight, Is.EqualTo(0.5f).Within(1e-5f));

            grid.Blend = GridSystem.Settle(grid, false, 1f);
            Assert.That(grid.Blend, Is.EqualTo(0f));
            Assert.That(grid.Weight, Is.EqualTo(0f));
        }

        [Test]
        public void WarmUp_AfterAQuit_TheShipGathersSpeedOverItsWarmup()
        {
            var cruise = new ShipCruise { WarmupSeconds = 2f, Warmup = 0f };

            cruise.Warmup = ShipCruiseSystem.WarmUp(cruise, 1f);
            Assert.That(cruise.Warmup, Is.EqualTo(0.5f).Within(1e-5f));

            cruise.Warmup = ShipCruiseSystem.WarmUp(cruise, 5f);
            Assert.That(cruise.Warmup, Is.EqualTo(1f));
        }

        [Test]
        public void Update_JustAfterAQuit_TheShipBarelyMoves()
        {
            var start = entityManager.GetComponentData<LocalTransform>(player).Position;
            var cruise = entityManager.GetComponentData<ShipCruise>(player);
            cruise.Warmup = 0f;
            entityManager.SetComponentData(player, cruise);

            Step();

            var moved = math.distance(entityManager.GetComponentData<LocalTransform>(player).Position, start);
            Assert.That(moved, Is.LessThan(4.5f * DeltaTime * 0.01f), "it starts from rest rather than at cruising speed");
        }

        [Test]
        public void Settle_AfterAQuit_TheGridGathersItsMenuSpeedSlowly()
        {
            var grid = new GridCruise { RiseSeconds = 4f, Blend = GridCruise.Waking };

            grid.Blend = GridSystem.Settle(grid, true, 2f);
            Assert.That(grid.Blend, Is.EqualTo(0.5f).Within(1e-3f));

            grid.Blend = GridSystem.Settle(grid, true, 3f);
            Assert.That(grid.Blend, Is.EqualTo(1f));
        }

        private void Step()
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            cruise.Update(world.Unmanaged);
            movement.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private void SetInput(float2 move)
        {
            var input = entityManager.CreateEntityQuery(typeof(PlayerInput)).GetSingletonEntity();
            entityManager.SetComponentData(input, new PlayerInput { Move = move });
        }

        private float2 Position()
        {
            return entityManager.GetComponentData<LocalTransform>(player).Position.xy;
        }
    }
}
