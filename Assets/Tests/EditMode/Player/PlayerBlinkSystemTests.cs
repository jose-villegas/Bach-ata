using BachAta.Player;
using BachAta.Rendering;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Entities;

namespace BachAta.Tests.Player
{
    internal class PlayerBlinkSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("PlayerBlinkSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<PlayerBlinkSystem>();
            player = entityManager.CreateEntity(typeof(Invulnerability), typeof(SpriteHidden));
            entityManager.SetComponentEnabled<SpriteHidden>(player, false);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [TestCase(0.05f, false)]
        [TestCase(0.12f, true)]
        [TestCase(0.21f, false)]
        [TestCase(0f, false)]
        public void IsHidden_AlternatesEachInterval(float remaining, bool hidden)
        {
            Assert.That(PlayerBlinkSystem.IsHidden(remaining, 0.08f), Is.EqualTo(hidden));
        }

        [Test]
        public void Update_Invulnerable_HidesOnTheOffBeat()
        {
            entityManager.SetComponentData(player, new Invulnerability { Remaining = 0.12f, BlinkInterval = 0.08f });

            Update();

            Assert.That(entityManager.IsComponentEnabled<SpriteHidden>(player), Is.True);
        }

        [Test]
        public void Update_WindowOver_ShowsTheShip()
        {
            entityManager.SetComponentEnabled<SpriteHidden>(player, true);
            entityManager.SetComponentData(player, new Invulnerability { Remaining = 0f, BlinkInterval = 0.08f });

            Update();

            Assert.That(entityManager.IsComponentEnabled<SpriteHidden>(player), Is.False);
        }

        // Gameplay freezes at game over; a frozen off-beat must not leave the ship invisible.
        [Test]
        public void Update_RoundOver_ShowsTheShipEvenMidBlink()
        {
            entityManager.CreateSingleton(new GameState { Phase = GamePhase.GameOver });
            entityManager.SetComponentData(player, new Invulnerability { Remaining = 0.12f, BlinkInterval = 0.08f });

            Update();

            Assert.That(entityManager.IsComponentEnabled<SpriteHidden>(player), Is.False);
        }

        private void Update()
        {
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
