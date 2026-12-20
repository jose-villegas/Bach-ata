using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Simulation
{
    /// <summary>Singleton: the visible play area, centred on the origin, in world units.</summary>
    public struct Playfield : IComponentData
    {
        public float2 HalfExtents;
    }
}
