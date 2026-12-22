using System;
using UnityEngine;

namespace BachAta.Presentation.Audio
{
    /// <summary>
    /// How the music follows the player's flow. Kills raise flow, the weapon level holds a floor under
    /// it, hits knock it down, a lost life drops it to a fraction, and it drains slowly when nothing
    /// happens. Volume follows flow, the tempo edges up at the top, a hit dips the pitch for a moment,
    /// and game over winds the track down like a stopping tape. During a shockwave a flanger sweeps
    /// the music, fading as the ring leaves the board. Pure, so the feel is unit-tested without audio.
    /// </summary>
    public static class MusicFlow
    {
        [Serializable]
        public struct Tuning
        {
            [Tooltip("Flow added per kill sound.")]
            public float KillGain;

            [Tooltip("Flow lost when a hit doesn't cost a life.")]
            public float HitLoss;

            [Tooltip("Fraction of flow kept after losing a life.")]
            [Range(0f, 1f)] public float LifeLostKeep;

            [Tooltip("Flow drained per second.")]
            public float DrainPerSecond;

            [Tooltip("Flow never drains below this at max weapon level (scaled down for lower levels).")]
            [Range(0f, 1f)] public float WeaponFloor;

            [Range(0f, 1f)] public float MinVolume;
            [Range(0f, 1f)] public float MaxVolume;

            [Tooltip("Playback speed-up at full flow (0.04 = 4% faster and higher).")]
            [Range(0f, 0.2f)] public float MaxSpeedUp;

            [Tooltip("Pitch dip on a hit, recovering over DipRecoverSeconds.")]
            [Range(0f, 0.5f)] public float HitDip;

            public float DipRecoverSeconds;

            [Tooltip("How fast the heard flow follows the real one, per second.")]
            public float Smoothing;

            public float TapeStopSeconds;
            public float FadeInSeconds;

            [Tooltip("Pitch drop of the outgoing theme as the boss track fades in.")]
            [Range(0f, 0.7f)] public float BossPitchDrop;

            [Tooltip("Seconds to bring the main theme back after a boss falls.")]
            [Min(0f)] public float BossReturnSeconds;

            [Tooltip("Seconds for the boss track to fade away, independent of the main theme's return.")]
            [Min(0f)] public float BossFadeOutSeconds;

            [Tooltip("Successive wins cycle through these phrases in the main clip.")]
            public ReturnCue[] BossReturnCues;

            public static Tuning Default => new()
            {
                KillGain = 0.05f,
                HitLoss = 0.2f,
                LifeLostKeep = 0.35f,
                DrainPerSecond = 0.03f,
                WeaponFloor = 0.35f,
                MinVolume = 0.2f,
                MaxVolume = 0.5f,
                MaxSpeedUp = 0.04f,
                HitDip = 0.12f,
                DipRecoverSeconds = 0.8f,
                Smoothing = 2f,
                TapeStopSeconds = 1.5f,
                FadeInSeconds = 2f,
                BossPitchDrop = 0.32f,
                BossReturnSeconds = 4f,
                BossFadeOutSeconds = 15f,
                BossReturnCues = new[]
                {
                    new ReturnCue { Start = 0f, Exit = 16.87f, Entry = 94.5f, Overlap = .16f },
                    new ReturnCue { Start = 49.88f },
                    new ReturnCue { Start = 47.1f, Exit = 61.27f, Entry = 94.5f, Overlap = .16f },
                    new ReturnCue { Start = 0f, Exit = 16.87f, Entry = 61.27f, Overlap = .16f },
                    new ReturnCue { Start = 5.57f },
                },
            };
        }

        [Serializable]
        public struct ReturnCue
        {
            [Tooltip("Start of the bridge in the main clip, in seconds.")]
            [Min(0f)] public float Start;

            [Tooltip("End of the bridge, in clip seconds. Leave at zero for continuous playback.")]
            [Min(0f)] public float Exit;

            [Tooltip("Position in the later phrase that lines up with Exit, in clip seconds.")]
            [Min(0f)] public float Entry;

            [Tooltip("Seconds to crossfade just before Exit.")]
            [Min(0f)] public float Overlap;

            internal readonly float EntryStart => Start + (Entry - Exit);

            internal readonly bool CanSplice(float length)
            {
                return Start >= 0f && Overlap > 0f && Exit - Start >= Overlap && Entry > Exit && Entry < length;
            }

            internal readonly float Blend(float position)
            {
                return Mathf.InverseLerp(Exit - Overlap, Exit, position);
            }
        }

        /// <summary>
        /// The shockwave flanger: a second copy of the track whose delay behind the music sweeps once
        /// from <see cref="MinDelaySeconds"/> to <see cref="MaxDelaySeconds"/> as the ring crosses the
        /// board, so the whoosh travels with the wave. WebGL audio has no effects, so the sweep is a
        /// playback-rate change on that copy; mixed with the music, it combs. Copies at twice and three
        /// times the delay, at Feedback and Feedback², are the first echoes of a feedback loop: they
        /// sharpen the comb into ringing peaks.
        /// </summary>
        [Serializable]
        public struct Flanger
        {
            public float MinDelaySeconds;
            public float MaxDelaySeconds;

            [Tooltip("The copy's level against the music (1 = equal, the deepest comb).")]
            [Range(0f, 1f)] public float Mix;

            [Tooltip("Feedback: the copies at 2x and 3x the delay play at this and its square. 0 = off.")]
            [Range(0f, 1f)] public float Feedback;

            [Tooltip("How far across (0..1) the ring is when the flanger starts fading out.")]
            [Range(0f, 1f)] public float FadeFrom;

            [Tooltip("Swells in the delay across the wave: the rings of a ripple passing, one whoosh each.")]
            [Min(0f)] public float Ripples;

            [Tooltip("The first swell's size, as a fraction of MaxDelaySeconds; later ones shrink to nothing at the edge.")]
            [Range(0f, 1f)] public float RippleDepth;

            public static Flanger Default => new()
            {
                MinDelaySeconds = 0.0003f,
                MaxDelaySeconds = 0.01f,
                Mix = 1f,
                Feedback = 0.7f,
                FadeFrom = 0.75f,
                Ripples = 4f,
                RippleDepth = 0.3f,
            };
        }

        public struct State
        {
            /// <summary>0 to 1: how well the player is doing right now.</summary>
            public float Flow;

            /// <summary>Flow as heard: eased toward <see cref="Flow"/> so kills swell the music instead of stepping it.</summary>
            public float Heard;

            public float Dip;

            /// <summary>0 = playing, 1 = fully wound down.</summary>
            public float Stop;
            public bool Stopping;

            /// <summary>0 to 1 over the fade-in after (re)starting.</summary>
            public float FadeIn;
        }

        /// <summary>A fresh round: silent, fading in from no flow.</summary>
        public static State Start()
        {
            return default;
        }

        public static void OnCue(ref State state, SoundCue cue, in Tuning tuning)
        {
            switch (cue)
            {
                case SoundCue.Kill:
                case SoundCue.MinionPop:
                    state.Flow = Mathf.Min(1f, state.Flow + tuning.KillGain);
                    break;
                case SoundCue.Hit:
                    state.Flow = Mathf.Max(0f, state.Flow - tuning.HitLoss);
                    state.Dip = tuning.HitDip;
                    break;
                case SoundCue.LifeLost:
                    state.Flow *= tuning.LifeLostKeep;
                    state.Dip = tuning.HitDip;
                    break;
                case SoundCue.Victory:
                    state.Flow = 1f;
                    break;
                case SoundCue.GameOver:
                    state.Stopping = true;
                    break;
            }
        }

        /// <param name="weaponFraction">The weapon level over the top level, 0 to 1.</param>
        public static void Tick(ref State state, float weaponFraction, float deltaTime, in Tuning tuning)
        {
            var floor = tuning.WeaponFloor * Mathf.Clamp01(weaponFraction);
            state.Flow = Mathf.Max(Mathf.Min(state.Flow, 1f) - tuning.DrainPerSecond * deltaTime, Mathf.Min(floor, 1f));
            state.Heard += (state.Flow - state.Heard) * (1f - Mathf.Exp(-tuning.Smoothing * deltaTime));
            state.Dip = tuning.DipRecoverSeconds > 0f
                ? Mathf.Max(0f, state.Dip - tuning.HitDip * deltaTime / tuning.DipRecoverSeconds)
                : 0f;
            state.FadeIn = tuning.FadeInSeconds > 0f ? Mathf.Min(1f, state.FadeIn + deltaTime / tuning.FadeInSeconds) : 1f;
            if (state.Stopping)
            {
                state.Stop = tuning.TapeStopSeconds > 0f ? Mathf.Min(1f, state.Stop + deltaTime / tuning.TapeStopSeconds) : 1f;
            }
        }

        public static float Volume(in State state, in Tuning tuning)
        {
            var level = Mathf.Lerp(tuning.MinVolume, tuning.MaxVolume, state.Heard);
            return level * state.FadeIn * (1f - state.Stop);
        }

        /// <summary>How far across the board the ring is, 0 at the ship to 1 at its reach; -1 without a wave.</summary>
        public static float WaveProgress(bool waveActive, float radius, float maxRadius)
        {
            return waveActive && maxRadius > 0f ? Mathf.Clamp01(radius / maxRadius) : -1f;
        }

        /// <summary>The flanger's level: full while the ring crosses, fading out over its last stretch; 0 without a wave.</summary>
        public static float FlangeMix(float progress, in Flanger flanger)
        {
            if (progress < 0f)
            {
                return 0f;
            }

            return flanger.Mix * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flanger.FadeFrom, 1f, progress)));
        }

        /// <summary>
        /// The copy's delay behind the music at a progress: one eased sweep across the wave, with a
        /// decaying train of swells riding it, like the rings of a ripple passing one after another.
        /// </summary>
        public static float FlangeDelay(float progress, in Flanger flanger)
        {
            var t = Mathf.Clamp01(progress);
            var sweep = Mathf.Lerp(flanger.MinDelaySeconds, flanger.MaxDelaySeconds, Mathf.SmoothStep(0f, 1f, t));
            var ripple = flanger.RippleDepth * flanger.MaxDelaySeconds * (1f - t) * Mathf.Sin(2f * Mathf.PI * flanger.Ripples * t);
            return Mathf.Max(flanger.MinDelaySeconds, sweep + ripple);
        }

        /// <summary>
        /// The copy's playback rate, relative to the music's, that moves its delay from
        /// <paramref name="fromDelay"/> to <paramref name="toDelay"/> over <paramref name="deltaTime"/>:
        /// falling behind by d over t means playing at 1 - d/t.
        /// </summary>
        public static float FlangeRate(float fromDelay, float toDelay, float deltaTime)
        {
            return deltaTime > 0f ? 1f - (toDelay - fromDelay) / deltaTime : 1f;
        }

        /// <summary>WebGL plays pitch as playback rate, so this is speed and pitch together.</summary>
        public static float Pitch(in State state, in Tuning tuning)
        {
            var speedUp = 1f + tuning.MaxSpeedUp * state.Heard * state.Heard;

            // A stopping tape slows toward a low growl, not to zero (a zero rate is silence, not a stop).
            return speedUp * (1f - state.Dip) * (1f - 0.7f * state.Stop);
        }
    }
}
