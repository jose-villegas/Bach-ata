using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Player;
using Unity.Entities;

namespace LunarDeploy.Simulation
{
    /// <summary>
    /// Every gameplay system runs here, on the fixed step, so the simulation is independent of
    /// frame rate. Input is sampled per frame outside this group. Game over, victory and a pause
    /// (<see cref="GamePause"/>) freeze the whole group at one point instead of every system checking.
    /// Behind the start menu (<see cref="GamePhase.Ready"/>) only the ship's cruise, its trail, the
    /// grid and the destroy point run, so the menu has the ship flying over the grid, and enemies a quit
    /// to the menu killed are gone, and nothing else moves.
    /// </summary>
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    public partial class GameplaySystemGroup : ComponentSystemGroup
    {
        // After a hitch the fixed step catches up by running several steps in one frame. The 1/3 s
        // default allows ~20 steps; on single-threaded web that can snowball into more slow frames.
        private const float MaximumCatchUpSeconds = 1f / 10f;

        protected override void OnCreate()
        {
            base.OnCreate();
            World.MaximumDeltaTime = MaximumCatchUpSeconds;
        }

        protected override void OnUpdate()
        {
            var hasState = SystemAPI.TryGetSingleton<GameState>(out var gameState);
            if (SystemAPI.HasSingleton<GamePause>())
            {
                return;
            }

            if (hasState && gameState.Phase == GamePhase.Ready)
            {
                Cruise();
                return;
            }

            if (hasState && !gameState.IsPlaying)
            {
                return;
            }

            base.OnUpdate();
        }

        private void Cruise()
        {
            UpdateIfCreated(World.Unmanaged.GetExistingUnmanagedSystem<ShipCruiseSystem>());
            UpdateIfCreated(World.Unmanaged.GetExistingUnmanagedSystem<TrailSystem>());
            UpdateIfCreated(World.Unmanaged.GetExistingUnmanagedSystem<GridSystem>());
            UpdateIfCreated(World.Unmanaged.GetExistingUnmanagedSystem<DeathSystem>());
        }

        private void UpdateIfCreated(SystemHandle system)
        {
            if (system != SystemHandle.Null)
            {
                system.Update(World.Unmanaged);
            }
        }
    }
}
