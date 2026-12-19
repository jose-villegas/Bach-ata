using System;
using UnityEngine;

namespace LunarDeploy.Presentation.Audio
{
    /// <summary>
    /// What a volume slider sounds while it moves, so the player hears the level they are setting. The effects
    /// slider ticks a game sound, spaced so a drag is a patter rather than a buzz. The music slider plays the
    /// track when none is playing (the start menu, after a game over), held while the slider moves and faded
    /// out after it stops. Times are unscaled seconds. Pure, so the timing is unit-tested without audio.
    /// </summary>
    public struct VolumePreview
    {
        private float nextTick;
        private float musicTouched;
        private bool musicMoved;

        [Serializable]
        public struct Tuning
        {
            [Tooltip("Seconds between the effects slider's ticks while it moves.")]
            [Min(0f)] public float TickSeconds;

            [Tooltip("Seconds the music preview holds at full level after the slider last moved.")]
            [Min(0f)] public float HoldSeconds;

            [Tooltip("Seconds the music preview then takes to fade out.")]
            [Min(0f)] public float FadeSeconds;

            [Tooltip("The preview's level before the player's music volume: the track as it plays mid-flow.")]
            [Range(0f, 1f)] public float MusicLevel;

            public static Tuning Default => new()
            {
                TickSeconds = 0.12f,
                HoldSeconds = 0.8f,
                FadeSeconds = 0.6f,
                MusicLevel = 0.35f,
            };
        }

        /// <summary>Whether the effects slider's move at <paramref name="now"/> sounds a tick.</summary>
        public bool EffectsTick(float now, in Tuning tuning)
        {
            if (now < nextTick)
            {
                return false;
            }

            nextTick = now + tuning.TickSeconds;
            return true;
        }

        public void MusicMoved(float now)
        {
            musicTouched = now;
            musicMoved = true;
        }

        /// <summary>The music preview's level at <paramref name="now"/>, 0 to 1: full while held, then fading out.</summary>
        public float MusicFade(float now, in Tuning tuning)
        {
            if (!musicMoved)
            {
                return 0f;
            }

            var fading = now - musicTouched - tuning.HoldSeconds;
            if (fading <= 0f)
            {
                return 1f;
            }

            return tuning.FadeSeconds > 0f ? Mathf.Clamp01(1f - fading / tuning.FadeSeconds) : 0f;
        }
    }
}
