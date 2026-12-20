using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Input
{
    /// <summary>Singleton: this frame's player intent, decoupled from devices.</summary>
    public struct PlayerInput : IComponentData
    {
        public float2 Move;
        public bool Fire;
        public bool Focus;

        /// <summary>A pointer drag is steering the ship toward <see cref="Target"/> (world space).</summary>
        public bool HasTarget;
        public float2 Target;
    }
}
