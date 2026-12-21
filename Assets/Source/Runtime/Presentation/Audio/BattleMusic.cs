using BachAta.Bosses;
using BachAta.Simulation;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace BachAta.Presentation.Audio
{
    internal struct BattleMix
    {
        private float blend;
        private bool returning;
        private int nextCue;
        internal float Slowdown;

        // Let the drums die away quickly while the quieter phrase eases in under the breakup.
        internal readonly float Normal => returning
            ? Mathf.SmoothStep(1f, 0f, blend)
            : Mathf.Max(0f, Mathf.Cos(blend * Mathf.PI * .5f));
        internal readonly float Boss => returning ? blend * blend : Mathf.Sin(blend * Mathf.PI * .5f);

        /// <returns>A clip position only on the silent frame that starts a bridge.</returns>
        internal float? Tick(in GameState game, bool ready, float deltaTime, in MusicFlow.Tuning tuning)
        {
            if (game.Phase == GamePhase.GameOver)
            {
                return null;
            }

            var fighting = game.IsPlaying && game.Objective != BossGoal.None;
            if (fighting && ready)
            {
                returning = false;
                // Keep the main theme audible through the last sweep. Limit the change if
                // the browser only finishes decoding halfway through the warning.
                var target = game.BossIncoming ? Mathf.SmoothStep(0f, 1f, game.Stage.Warning) : 1f;
                var fadeStep = tuning.FadeInSeconds > 0f ? deltaTime / tuning.FadeInSeconds : 1f;
                blend = game.Stage.Active ? Mathf.MoveTowards(blend, target, fadeStep) : 1f;
                Slowdown = game.Stage.Active ? blend : 0f;
                return null;
            }

            // A late boss decode can leave the main theme audible. Never seek through it.
            if (!fighting && !returning && blend == 1f)
            {
                returning = true;
                Slowdown = 0f;
                return NextCue(tuning.BossReturnCues);
            }

            var seconds = returning ? tuning.BossReturnSeconds : tuning.FadeInSeconds;
            blend = Mathf.MoveTowards(blend, 0f, seconds > 0f ? deltaTime / seconds : 1f);
            Slowdown = Mathf.Min(Slowdown, blend);
            returning &= blend > 0f;
            return null;
        }

        private float NextCue(float[] cues)
        {
            if (cues == null || cues.Length == 0)
            {
                return 0f;
            }

            var cue = cues[nextCue % cues.Length];
            nextCue = (nextCue + 1) % cues.Length;
            return cue;
        }
    }

    internal sealed class BattleMusic
    {
        private readonly AudioSource main;
        private readonly AudioSource voice;
        private AsyncOperationHandle<AudioClip> regular;
        private AsyncOperationHandle<AudioClip> major;
        private BattleMix mix;

        internal AudioSource Lead => mix.Boss > 0.5f ? voice : null;

        internal BattleMusic(AudioSource main, AudioSource voice)
        {
            this.main = main;
            this.voice = voice;
            voice.loop = true;
        }

        internal void Update(in GameState game, float volume, float pitch, float deltaTime, in MusicFlow.Tuning tuning)
        {
            var clip = game.IsPlaying && game.Objective != BossGoal.None ? Track(game.Stage.Major) : null;
            var wasPlaying = mix.Boss > 0f;
            var cue = mix.Tick(game, clip != null, deltaTime, tuning);
            main.pitch = pitch * (1f - tuning.BossPitchDrop * mix.Slowdown);
            main.volume = volume * mix.Normal;
            if (cue.HasValue && main.clip != null)
            {
                var position = Mathf.RoundToInt(cue.Value * main.clip.frequency);
                main.timeSamples = position >= 0 && position < main.clip.samples ? position : 0;
            }

            if (mix.Boss <= 0f)
            {
                if (wasPlaying)
                {
                    StopVoice();
                }

                return;
            }

            voice.volume = volume * mix.Boss;
            voice.pitch = pitch;
            if (clip != null && clip != voice.clip)
            {
                voice.clip = clip;
                voice.Play();
            }
        }

        internal void Stop()
        {
            StopVoice();
            mix = default;
        }

        internal void Release()
        {
            Stop();
            if (regular.IsValid())
            {
                Addressables.Release(regular);
            }

            if (major.IsValid())
            {
                Addressables.Release(major);
            }
        }

        internal static AudioClip Decoded(AsyncOperationHandle<AudioClip> handle)
        {
            if (!handle.IsValid() || !handle.IsDone || handle.Result == null)
            {
                return null;
            }

            var clip = handle.Result;
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }

            return clip.loadState == AudioDataLoadState.Loaded ? clip : null;
        }

        private void StopVoice()
        {
            if (voice != null && voice.clip != null)
            {
                voice.Stop();
                voice.clip = null;
            }
        }

        private AudioClip Track(bool stronger)
        {
            ref var handle = ref (stronger ? ref major : ref regular);
            if (!handle.IsValid())
            {
                handle = Addressables.LoadAssetAsync<AudioClip>(stronger ? "Audio/IronChoir" : "Audio/Undertow");
            }

            return Decoded(handle);
        }
    }
}
