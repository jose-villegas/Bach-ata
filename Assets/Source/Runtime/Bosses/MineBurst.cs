using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // The spring impulse lasts one simulation tick. Its debris can outlive the damage window.
    internal struct MineBurst : IComponentData
    {
        public FixedList64Bytes<float2> Centres;
        public float Radius;
        public float Age;
        public float Duration;

        internal readonly float Progress => Duration > 0f ? math.saturate(Age / Duration) : 1f;
        internal readonly float Front => Radius * (0.6f + 1.95f * Progress);

        internal void Step(in BossSpecial special, float dt)
        {
            Age += dt;
            if (Age >= Duration)
            {
                Centres.Clear();
            }

            if (special.TriggeredMines == 0 || special.Kind != SpecialKind.Mines || special.Mounts[0].Part == Entity.Null)
            {
                return;
            }

            Age = 0f;
            Duration = special.Tuning.Patterns.GlitchSeconds;
            Radius = special.Tuning.Patterns.MineRadius;
            Centres.Clear();
            for (var bits = special.TriggeredMines; bits != 0; bits &= bits - 1)
            {
                Centres.Add(special.MineCentre(math.tzcnt(bits)));
            }
        }
    }
}
