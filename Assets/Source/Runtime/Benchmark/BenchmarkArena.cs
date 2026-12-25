using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Benchmark
{
    /// <summary>
    /// The one workload both implementations run: fixed enemies firing spiral volleys at a
    /// stationary player that fires straight up. Every count, speed, hitbox and bound comes from
    /// here, so the ECS and GameObject numbers measure the same work. Volley sizes are multiplied
    /// by the stress level, as in the game. Hitboxes match the game's bullet prefabs.
    /// </summary>
    public static class BenchmarkArena
    {
        public const int EnemyCount = 4;
        public const float EnemyRadius = 0.5f;
        public const float EnemyRowY = 5f;
        public const float EnemySpacing = 2f;

        public const EmitterPattern VolleyPattern = EmitterPattern.Spiral;
        public const int VolleyCount = 4;
        public const float VolleyInterval = 1f;
        public const float VolleySpinRadians = 0.3f;
        public const float EnemyBulletSpeed = 3f;
        public const float EnemyBulletRadius = 0.09f;

        public const float PlayerY = -6f;
        public const float PlayerRadius = 0.12f;
        public const int PlayerFanCount = 1;
        public const float PlayerFireInterval = 0.1f;
        public const float PlayerSpreadRadians = 0.6f;
        public const float PlayerBulletSpeed = 12f;
        public const float PlayerBulletRadius = 0.15f;

        public static Vector2 EnemyPosition(int index)
        {
            return new Vector2((index - (EnemyCount - 1) * 0.5f) * EnemySpacing, EnemyRowY);
        }

        /// <summary>Staggered first shots, so the volleys don't all land on the same frame.</summary>
        public static float FirstVolleyDelay(int index)
        {
            return index * VolleyInterval / EnemyCount;
        }

        /// <summary>
        /// Restarts the round as one that doesn't count. The score board still holds the player's own run, and an
        /// ordinary round ending here would take that run's place.
        /// </summary>
        internal static void Restart(EntityManager manager)
        {
            manager.AddComponentData(manager.CreateEntity(), new RestartRequest { Assisted = true });
        }
    }
}
