using BachAta.Player;
using BachAta.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine.InputSystem;

namespace BachAta.Input
{
    /// <summary>
    /// The only system that touches devices. Managed (<see cref="SystemBase"/>) because
    /// <see cref="InputAction"/> is a managed type; everything downstream reads the
    /// <see cref="PlayerInput"/> singleton and stays Burst-compiled.
    /// </summary>
    /// <remarks>
    /// Mouse and touch share one model through <see cref="Pointer"/> (a touchscreen's pointer
    /// controls are its primary touch): while pressed, the ship follows the pointer by relative
    /// drag, so a finger never covers it, and fires automatically.
    /// </remarks>
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial class PlayerInputSystem : SystemBase
    {
        private InputAction move;
        private InputAction fire;
        private InputAction focus;
        private EntityQuery playerQuery;
        private Pointer dragPointer;
        private UnityEngine.Vector2 dragScreenStart;
        private float2 dragShipStart;

        protected override void OnCreate()
        {
            EntityManager.CreateSingleton<PlayerInput>();
            playerQuery = GetEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<LocalTransform>());
        }

        // Not in OnCreate: in a player, the default world is created by a BeforeSceneLoad hook, and
        // the Input System's own BeforeSceneLoad hook resets its global action state. When the
        // world happens to be created first, actions enabled there are silently dropped and never
        // see a key again. The editor skips that reset, so only builds broke. First update is
        // after every BeforeSceneLoad hook.
        protected override void OnStartRunning()
        {
            if (move != null)
            {
                return;
            }

            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");

            fire = new InputAction("Fire", InputActionType.Button);
            fire.AddBinding("<Keyboard>/space");
            fire.AddBinding("<Keyboard>/z");

            // Classic bullet-hell "focus": hold to slow down and thread tight patterns.
            focus = new InputAction("Focus", InputActionType.Button);
            focus.AddBinding("<Keyboard>/leftShift");
            focus.AddBinding("<Keyboard>/x");

            move.Enable();
            fire.Enable();
            focus.Enable();
        }

        protected override void OnDestroy()
        {
            move?.Dispose();
            fire?.Dispose();
            focus?.Dispose();
        }

        protected override void OnUpdate()
        {
            if (InputHold.Active)
            {
                dragPointer = null;
                SystemAPI.SetSingleton(default(PlayerInput));
                return;
            }

            var input = new PlayerInput
            {
                Move = move.ReadValue<UnityEngine.Vector2>(),
                Fire = fire.IsPressed(),
                Focus = focus.IsPressed(),
            };

            // Outside Playing the pointer belongs to the UI, so tapping "play again" is not a drag.
            var playing = SystemAPI.TryGetSingleton(out GameState gameState) && gameState.IsPlaying;
            var pointer = playing ? PressedPointer() : null;
            input.Fire |= pointer != null;

            // Keyboard wins: a key press drops the drag, which re-anchors at the ship once keys are released.
            input.HasTarget = TryDragTarget(pointer, math.lengthsq(input.Move) > 0f, out input.Target);
            SystemAPI.SetSingleton(input);
        }

        private Pointer PressedPointer()
        {
            // Stay on the device that started the drag: browsers can emulate mouse events from a
            // touch, which would flip Pointer.current mid-drag and jump the anchor.
            if (dragPointer != null && dragPointer.added && dragPointer.press.isPressed)
            {
                return dragPointer;
            }

            var pointer = Pointer.current;
            return pointer != null && pointer.press.isPressed ? pointer : null;
        }

        private bool TryDragTarget(Pointer pointer, bool keyboardMoving, out float2 target)
        {
            target = default;
            var camera = UnityEngine.Camera.main;
            if (pointer == null || keyboardMoving || camera == null)
            {
                dragPointer = null;
                return false;
            }

            if (pointer != dragPointer && !TryBeginDrag(pointer))
            {
                return false;
            }

            // Both ends go through this frame's camera, so camera motion cancels out of the delta.
            // ScreenToWorldPoint honours the camera's portrait viewport rect.
            var start = camera.ScreenToWorldPoint(dragScreenStart);
            var now = camera.ScreenToWorldPoint(pointer.position.ReadValue());
            target = dragShipStart + new float2(now.x - start.x, now.y - start.y);
            return true;
        }

        private bool TryBeginDrag(Pointer pointer)
        {
            // Last frame's movement job may still write the ship; players skip the safety-check
            // completion that editor builds do. Once per drag, so the sync point is negligible.
            playerQuery.CompleteDependency();
            if (!playerQuery.TryGetSingleton(out LocalTransform ship))
            {
                dragPointer = null;
                return false;
            }

            dragPointer = pointer;
            dragScreenStart = pointer.position.ReadValue();
            dragShipStart = ship.Position.xy;
            return true;
        }
    }
}
