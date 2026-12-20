using Unity.Entities;

namespace BachAta.Simulation
{
    /// <summary>
    /// Singleton tag: the player has paused (the options pop-up during a round). While it exists the
    /// whole <see cref="GameplaySystemGroup"/> holds still, as it does after the round ends.
    /// </summary>
    public struct GamePause : IComponentData
    {
    }
}
