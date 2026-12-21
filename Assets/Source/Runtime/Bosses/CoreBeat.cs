using Unity.Mathematics;

namespace BachAta.Bosses
{
    [System.Serializable]
    internal struct CoreBeatSettings
    {
        public int BeatsPerOrbit;
        public float Expansion;
        public float RippleRadius;
        public float RippleKick;
        public float ScarLife;
    }

    internal readonly struct CoreBeat
    {
        private readonly float expansion;
        internal readonly bool Peak;
        internal float Scale => 1f + expansion;

        internal CoreBeat(float previous, float phase, in CoreBeatSettings settings)
        {
            const float crest = 0.25f;
            var beats = math.max(0, settings.BeatsPerOrbit);
            var t = math.frac(phase * beats);
            // Detect the crossing even when a fixed step skips over the peak or the orbit wraps.
            Peak = math.frac(t - crest) < math.frac(previous * beats - crest);
            var rise = math.smoothstep(0f, crest, t);
            var fall = 1f - math.smoothstep(crest, 0.8f, t);
            // Keep the outline inside the separate projector shield.
            expansion = math.clamp(settings.Expansion, 0f, 0.2f) * rise * fall;
        }
    }
}
