using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Simulation
{
    public struct Velocity : IComponentData
    {
        public float2 Value;
    }
}
