using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Effects
{
    // Generated shapes have no baked sprite. Keep their world points for one presentation frame.
    [InternalBufferCapacity(0)]
    internal struct ScarLoop : IBufferElementData
    {
        internal FixedList512Bytes<float2> Points;
        internal float3 Tint;
        internal float Life;
    }
}
