using BachAta.Input;
using BachAta.Player;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Player
{
    internal class PlayerMovementSystemTests
    {
        private const float DeltaTime = 0.1f;
        private const float Speed = 10f;
        private const float FocusSpeed = 4f;
        private const float Margin = 0.5f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("PlayerMovementTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<PlayerMovementSystem>();

            entityManager.CreateSingleton(new Playfield { HalfExtents = new float2(5f, 8f) });
            entityManager.CreateSingleton<PlayerInput>();

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(PlayerMovement));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            entityManager.SetComponentData(player, new PlayerMovement
            {
                Speed = Speed,
                FocusSpeed = FocusSpeed,
                BoundsMargin = Margin,
            });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_MoveRight_TravelsSpeedTimesDeltaTime()
        {
            Step(new PlayerInput { Move = new float2(1f, 0f) });

            Assert.That(Position().x, Is.EqualTo(Speed * DeltaTime).Within(1e-5f));
            Assert.That(Position().y, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void Update_DiagonalInput_IsNotFasterThanStraight()
        {
            Step(new PlayerInput { Move = new float2(1f, 1f) });

            Assert.That(math.length(Position()), Is.EqualTo(Speed * DeltaTime).Within(1e-5f));
        }

        [Test]
        public void Update_FocusHeld_UsesFocusSpeed()
        {
            Step(new PlayerInput { Move = new float2(0f, 1f), Focus = true });

            Assert.That(Position().y, Is.EqualTo(FocusSpeed * DeltaTime).Within(1e-5f));
        }

        [Test]
        public void Update_PushingPastEdge_ClampsInsidePlayfieldMinusMargin()
        {
            for (var i = 0; i < 100; i++)
            {
                Step(new PlayerInput { Move = new float2(1f, -1f) });
            }

            Assert.That(Position().x, Is.EqualTo(5f - Margin).Within(1e-5f));
            Assert.That(Position().y, Is.EqualTo(-(8f - Margin)).Within(1e-5f));
        }

        [Test]
        public void StepToward_FarTarget_MovesMaxDistanceAlongTheLine()
        {
            var next = PlayerMovementSystem.StepToward(float2.zero, new float2(3f, 4f), 1f);

            Assert.That(next.x, Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(next.y, Is.EqualTo(0.8f).Within(1e-5f));
        }

        [Test]
        public void StepToward_TargetWithinReach_LandsOnItWithoutOvershoot()
        {
            var next = PlayerMovementSystem.StepToward(float2.zero, new float2(0.5f, 0f), 1f);

            Assert.That(next, Is.EqualTo(new float2(0.5f, 0f)));
        }

        [Test]
        public void StepToward_AtTarget_StaysPut()
        {
            var target = new float2(1f, 2f);

            Assert.That(PlayerMovementSystem.StepToward(target, target, 1f), Is.EqualTo(target));
        }

        [Test]
        public void Update_Target_MovesTowardItAtSpeedAndStopsThere()
        {
            var input = new PlayerInput { HasTarget = true, Target = new float2(3f, 0f) };

            Step(input);
            Assert.That(Position().x, Is.EqualTo(Speed * DeltaTime).Within(1e-5f));

            for (var i = 0; i < 10; i++)
            {
                Step(input);
            }

            Assert.That(Position().x, Is.EqualTo(3f).Within(1e-5f));
            Assert.That(Position().y, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void Update_TargetOutsidePlayfield_StaysClamped()
        {
            for (var i = 0; i < 100; i++)
            {
                Step(new PlayerInput { HasTarget = true, Target = new float2(-50f, 50f) });
            }

            Assert.That(Position().x, Is.EqualTo(-(5f - Margin)).Within(1e-5f));
            Assert.That(Position().y, Is.EqualTo(8f - Margin).Within(1e-5f));
        }

        [Test]
        public void Update_KeyboardAndTarget_KeyboardWins()
        {
            Step(new PlayerInput { Move = new float2(1f, 0f), HasTarget = true, Target = new float2(-3f, 0f) });

            Assert.That(Position().x, Is.EqualTo(Speed * DeltaTime).Within(1e-5f));
        }

        [Test]
        public void Update_MovingRight_LeansNoseRightAndSettlesWhenStopped()
        {
            SetLean(rollDegrees: 30f, tiltDegrees: 8f);

            // Three steps: 3 units, still short of the wall (a ship against it isn't moving, so it doesn't lean).
            for (var i = 0; i < 3; i++)
            {
                Step(new PlayerInput { Move = new float2(1f, 0f) });
            }

            // Nose (up axis) turned clockwise toward +x; the bank narrows the ship's width.
            var rotation = entityManager.GetComponentData<LocalTransform>(player).Rotation;
            Assert.That(math.mul(rotation, new float3(0f, 1f, 0f)).x, Is.GreaterThan(0.1f));
            Assert.That(math.abs(math.mul(rotation, new float3(1f, 0f, 0f)).x), Is.LessThan(0.95f));

            for (var i = 0; i < 40; i++)
            {
                Step(default);
            }

            Assert.That(entityManager.GetComponentData<PlayerMovement>(player).Lean, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void Update_PushingIntoWall_DoesNotLean()
        {
            SetLean(rollDegrees: 30f, tiltDegrees: 8f);
            var transform = LocalTransform.FromPosition(new float3(5f - Margin, 0f, 0f));
            entityManager.SetComponentData(player, transform);

            Step(new PlayerInput { Move = new float2(1f, 0f) });

            Assert.That(entityManager.GetComponentData<PlayerMovement>(player).Lean, Is.EqualTo(0f));
        }

        private void SetLean(float rollDegrees, float tiltDegrees)
        {
            var movement = entityManager.GetComponentData<PlayerMovement>(player);
            movement.LeanRoll = math.radians(rollDegrees);
            movement.LeanTilt = math.radians(tiltDegrees);
            movement.LeanSharpness = 10f;
            entityManager.SetComponentData(player, movement);
        }

        private void Step(PlayerInput input)
        {
            var inputEntity = entityManager.CreateEntityQuery(typeof(PlayerInput)).GetSingletonEntity();
            entityManager.SetComponentData(inputEntity, input);
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private float2 Position()
        {
            return entityManager.GetComponentData<LocalTransform>(player).Position.xy;
        }
    }
}
