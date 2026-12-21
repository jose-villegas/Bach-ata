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
        internal float Slowdown;

        internal readonly float Normal => Mathf.Max(0f, Mathf.Cos(blend * Mathf.PI * .5f));
        internal readonly float Boss => Mathf.Sin(blend * Mathf.PI * .5f);

        internal void Tick(in GameState game, bool ready, float fadeStep)
        {
            if (game.Phase == GamePhase.GameOver)
            {
                return;
            }

            if (game.IsPlaying && game.Objective != BossGoal.None && ready)
            {
                // Keep the main theme audible through the last sweep. Limit the change if
                // the browser only finishes decoding halfway through the warning.
                var target = game.BossIncoming ? Mathf.SmoothStep(0f, 1f, game.Stage.Warning) : 1f;
                blend = game.Stage.Active ? Mathf.MoveTowards(blend, target, fadeStep) : 1f;
                Slowdown = game.Stage.Active ? blend : 0f;
            }
            else
            {
                Slowdown = 0f;
                blend = Mathf.MoveTowards(blend, 0f, fadeStep);
            }
        }
    }

    internal sealed class BattleMusic
    {
        private readonly AudioSource voice;
        private AsyncOperationHandle<AudioClip> regular;
        private AsyncOperationHandle<AudioClip> major;
        private BattleMix mix;

        internal float Normal => mix.Normal;
        internal float Slowdown => mix.Slowdown;
        internal AudioSource Lead => mix.Boss > 0.5f ? voice : null;

        internal BattleMusic(AudioSource voice)
        {
            this.voice = voice;
            voice.loop = true;
        }

        internal void Update(in GameState game, float volume, float pitch, float fadeStep)
        {
            var clip = game.IsPlaying && game.Objective != BossGoal.None ? Track(game.Stage.Major) : null;
            var wasPlaying = mix.Boss > 0f;
            mix.Tick(game, clip != null, fadeStep);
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
