using Unity.Entities;

namespace BachAta.Simulation
{
    /// <summary>
    /// Diagnostics load, written by the cheat menu and the benchmark. Every enemy volley and the player's fan carry
    /// <see cref="Multiplier"/> times the bullets, and the player fires on its own. Collision still
    /// runs in full, but no damage is applied and the round cannot end, so the load holds steady
    /// for as long as it is measured. Absent singleton = level 0 = normal play.
    /// </summary>
    public struct Stress : IComponentData
    {
        public const int MaxLevel = 5;

        public int Level;

        /// <summary>Benchmark arena: the spawner pauses and the benchmark places its own enemies.</summary>
        public bool Arena;

        /// <summary>Auto-fire, no damage, no victory: any stress level, and the arena even at ×1.</summary>
        public bool IsActive => Level > 0 || Arena;

        /// <summary>1, 4, 16, 64, 256, 1024 for levels 0 to 5.</summary>
        public int Multiplier => 1 << (2 * Level);
    }
}
