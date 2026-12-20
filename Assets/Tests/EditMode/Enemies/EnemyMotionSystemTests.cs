using BachAta.Enemies;
using BachAta.Player;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Enemies
{
    internal class EnemyMotionSystemTests
    {
        private const float Step = 1f / 60f;
        private const float BaseScale = 1.5f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;

        [SetUp]
        public void SetUp()
        {
            world = new World("EnemyMotionSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<EnemyMotionSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void TurnToward_AcrossTheWrap_TakesTheShortWay()
        {
            // From +170° to -170° is 20° counter-clockwise, not 340° back round.
            var turned = EnemyMotionSystem.TurnToward(math.radians(170f), math.radians(-170f), math.radians(5f));

            Assert.That(math.degrees(turned), Is.EqualTo(175f).Within(1e-3f));
        }

        [Test]
        public void Update_FacePlayer_EndsPointingAtThePlayer()
        {
            CreatePlayer(new float2(3f, 0f));
            var enemy = CreateEnemy(EnemyMotionMode.FacePlayer, rateDegrees: 360f);

            Tick(60);

            // Sprites point up; the player is to the right, so the up axis must end up along +x.
            var up = math.mul(entityManager.GetComponentData<LocalTransform>(enemy).Rotation, new float3(0f, 1f, 0f));
            Assert.That(up.x, Is.EqualTo(1f).Within(1e-3f));
        }

        // Between lives or before the round starts there is no player: hold the current facing.
        [Test]
        public void Update_FacePlayerWithNoPlayer_HoldsItsFacing()
        {
            var enemy = CreateEnemy(EnemyMotionMode.FacePlayer, rateDegrees: 360f);
            var motion = entityManager.GetComponentData<EnemyMotion>(enemy);
            motion.Angle = 1f;
            entityManager.SetComponentData(enemy, motion);

            Tick(10);

            Assert.That(entityManager.GetComponentData<EnemyMotion>(enemy).Angle, Is.EqualTo(1f));
        }

        [Test]
        public void Update_Spin_KeepsRotating()
        {
            var enemy = CreateEnemy(EnemyMotionMode.Spin, rateDegrees: 90f);

            Tick(1);
            var before = entityManager.GetComponentData<EnemyMotion>(enemy).Angle;
            Tick(30);
            var after = entityManager.GetComponentData<EnemyMotion>(enemy).Angle;

            Assert.That(math.degrees(after - before), Is.EqualTo(45f).Within(2f), "half a second at 90°/s");
        }

        [Test]
        public void Update_Pulse_BreathesAroundItsBaseScale()
        {
            var enemy = CreateEnemy(EnemyMotionMode.Pulse, rateDegrees: 360f, pulseAmount: 0.1f);

            float min = float.MaxValue, max = float.MinValue;
            for (var i = 0; i < 60; i++)
            {
                Tick(1, i);
                var scale = entityManager.GetComponentData<LocalTransform>(enemy).Scale;
                min = math.min(min, scale);
                max = math.max(max, scale);
            }

            Assert.That(max, Is.EqualTo(BaseScale * 1.1f).Within(0.01f));
            Assert.That(min, Is.EqualTo(BaseScale * 0.9f).Within(0.01f));
        }

        [Test]
        public void Update_JustFired_KicksTheScaleThenSettles()
        {
            var enemy = CreateEnemy(EnemyMotionMode.None, rateDegrees: 0f, fireKick: 0.2f);
            entityManager.AddComponentData(enemy, new Emitter { SinceFired = 0f });

            Tick(1);
            Assert.That(entityManager.GetComponentData<LocalTransform>(enemy).Scale, Is.EqualTo(BaseScale * 1.2f).Within(1e-4f));

            entityManager.SetComponentData(enemy, new Emitter { SinceFired = 1f });
            Tick(1);
            Assert.That(entityManager.GetComponentData<LocalTransform>(enemy).Scale, Is.EqualTo(BaseScale).Within(1e-4f));
        }

        private void CreatePlayer(float2 position)
        {
            var player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(position, 0f)));
        }

        private Entity CreateEnemy(EnemyMotionMode mode, float rateDegrees, float pulseAmount = 0f, float fireKick = 0f)
        {
            var enemy = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(enemy, LocalTransform.FromScale(BaseScale));
            entityManager.AddComponentData(enemy, new EnemyMotion
            {
                Mode = mode,
                Rate = math.radians(rateDegrees),
                PulseAmount = pulseAmount,
                FireKick = fireKick,
                FireKickTime = 0.15f,
                BaseScale = BaseScale,
            });
            return enemy;
        }

        private void Tick(int steps, int firstStep = 0)
        {
            for (var i = firstStep; i < firstStep + steps; i++)
            {
                world.SetTime(new TimeData(i * Step, Step));
                system.Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }
    }
}
