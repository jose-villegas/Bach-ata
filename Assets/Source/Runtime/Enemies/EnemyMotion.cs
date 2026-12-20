using Unity.Entities;

namespace BachAta.Enemies
{
    public enum EnemyMotionMode : byte
    {
        None,

        /// <summary>Turns to point at the player, at <see cref="EnemyMotion.Rate"/> radians per second.</summary>
        FacePlayer,

        /// <summary>Rotates at <see cref="EnemyMotion.Rate"/> radians per second.</summary>
        Spin,

        /// <summary>Scale breathes by <see cref="EnemyMotion.PulseAmount"/>, <see cref="EnemyMotion.Rate"/> radians of phase per second.</summary>
        Pulse,
    }

    /// <summary>How an enemy's body moves on the spot, plus a scale kick each time it fires.</summary>
    public struct EnemyMotion : IComponentData
    {
        public EnemyMotionMode Mode;
        public float Rate;
        public float PulseAmount;

        /// <summary>Extra scale right after a volley, fading over <see cref="FireKickTime"/> seconds.</summary>
        public float FireKick;
        public float FireKickTime;

        public float BaseScale;
        public float Angle;
    }
}
