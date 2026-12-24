using BachAta.Input;
using BachAta.Player;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using PlayerInput = BachAta.Input.PlayerInput;

namespace BachAta.Tests.Player
{
    /// <summary>
    /// Device-level: virtual mouse and touchscreen devices drive the real input system, so these
    /// prove a finger or a mouse actually reaches the drag maths, not just that the maths is right.
    /// </summary>
    internal class PlayerInputSystemTests : InputTestFixture
    {
        private static readonly float2 ShipStart = new(0f, -5f);

        private World world;
        private PlayerInputSystem system;
        private GameObject cameraObject;
        private Entity gameState;

        public override void Setup()
        {
            base.Setup();

            cameraObject = new GameObject("TestCamera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);

            world = new World("PlayerInputSystemTest");
            var entityManager = world.EntityManager;
            gameState = entityManager.CreateEntity(typeof(GameState));
            entityManager.SetComponentData(gameState, new GameState { Phase = GamePhase.Playing, Lives = 3 });
            var player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(ShipStart, 0f)));
            system = world.CreateSystemManaged<PlayerInputSystem>();
        }

        public override void TearDown()
        {
            world.Dispose();
            Object.DestroyImmediate(cameraObject);
            base.TearDown();
        }

        [Test]
        public void MouseDrag_TargetFollowsRelativelyAndFires()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            Set(mouse.position, new Vector2(100f, 100f));
            Press(mouse.leftButton);
            Step();

            Set(mouse.position, new Vector2(300f, 100f));
            var input = Step();

            Assert.That(input.HasTarget, Is.True);
            Assert.That(input.Fire, Is.True);
            Assert.That(input.Target.x, Is.GreaterThan(ShipStart.x), "pointer moved right, so the target does");
            Assert.That(input.Target.y, Is.EqualTo(ShipStart.y).Within(1e-3f), "relative drag: no jump to the finger");
        }

        [Test]
        public void TouchDrag_TargetFollowsTheFinger()
        {
            InputSystem.AddDevice<Touchscreen>();
            BeginTouch(1, new Vector2(100f, 100f));
            Step();

            MoveTouch(1, new Vector2(100f, 400f));
            var input = Step();

            Assert.That(input.HasTarget, Is.True);
            Assert.That(input.Fire, Is.True);
            Assert.That(input.Target.y, Is.GreaterThan(ShipStart.y));
            Assert.That(input.Target.x, Is.EqualTo(ShipStart.x).Within(1e-3f));
        }

        [Test]
        public void MenuOverTheGame_DropsTheDragAndAnchorsAnew()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            Set(mouse.position, new Vector2(100f, 100f));
            Press(mouse.leftButton);
            Step();

            PlayerInput held;
            InputHold.Active = true;
            try
            {
                Set(mouse.position, new Vector2(300f, 300f));
                held = Step();
            }
            finally
            {
                InputHold.Active = false;
            }

            Assert.That(held.HasTarget, Is.False);
            Assert.That(held.Fire, Is.False);
            var after = Step();
            Assert.That(after.Target.x, Is.EqualTo(ShipStart.x).Within(1e-3f), "no jump to where the pointer went meanwhile");
            Assert.That(after.Target.y, Is.EqualTo(ShipStart.y).Within(1e-3f));
        }

        [Test]
        public void PointerReleased_NoTargetNoFire()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            Press(mouse.leftButton);
            Step();

            Release(mouse.leftButton);
            var input = Step();

            Assert.That(input.HasTarget, Is.False);
            Assert.That(input.Fire, Is.False);
        }

        // Tapping "play again" on the result dialog must not also steer or fire.
        [Test]
        public void RoundOver_PointerIgnored()
        {
            world.EntityManager.SetComponentData(gameState, new GameState { Phase = GamePhase.GameOver });
            var mouse = InputSystem.AddDevice<Mouse>();
            Press(mouse.leftButton);

            var input = Step();

            Assert.That(input.HasTarget, Is.False);
            Assert.That(input.Fire, Is.False);
        }

        private PlayerInput Step()
        {
            system.Update();
            using var query = world.EntityManager.CreateEntityQuery(typeof(PlayerInput));
            return query.GetSingleton<PlayerInput>();
        }
    }
}
