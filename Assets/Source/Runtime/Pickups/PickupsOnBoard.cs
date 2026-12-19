using LunarDeploy.Combat;
using LunarDeploy.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace LunarDeploy.Pickups
{
    /// <summary>
    /// The cap on pickups lying on the board (<see cref="WinRules.MaxPickups"/>), every kind
    /// together: what drops them counts those there first (<see cref="CountPickupsJob"/>), then
    /// asks <see cref="TryTake"/> before each drop.
    /// </summary>
    internal static class PickupsOnBoard
    {
        /// <summary>False while the board holds <paramref name="max"/> (0 = no cap); otherwise counts this one.</summary>
        internal static bool TryTake(NativeReference<int> onBoard, int max)
        {
            if (max > 0 && onBoard.Value >= max)
            {
                return false;
            }

            onBoard.Value++;
            return true;
        }
    }

    /// <summary>Pickups still on the board, every kind; one collected or expiring this step is already gone.</summary>
    [BurstCompile]
    [WithPresent(typeof(Dead))]
    internal partial struct CountPickupsJob : IJobEntity
    {
        public NativeReference<int> Count;

        private void Execute(in Pickup pickup, EnabledRefRO<Dead> dead)
        {
            if (!dead.ValueRO)
            {
                Count.Value++;
            }
        }
    }
}
