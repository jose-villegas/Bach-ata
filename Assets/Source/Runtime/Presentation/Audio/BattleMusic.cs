using BachAta.Bosses;
using BachAta.Simulation;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace BachAta.Presentation.Audio
{
    internal struct BattleMix
    {
        internal float Normal;
        internal float Boss;

        internal void Tick(in GameState game, bool ready, float fadeStep)
        {
            if (game.BossIncoming)
            {
                // Leave a short silence before the first downbeat.
                Normal = Mathf.SmoothStep(1f, 0f, game.Stage.Warning / 0.85f);
                Boss = 0f;
            }
            else if (game.IsPlaying && game.Objective != BossGoal.None && ready)
            {
                // On time, start at full volume. If the browser decoded late, fade out the fallback.
                Normal = game.Stage.Active ? Mathf.MoveTowards(Normal, 0f, fadeStep) : 0f;
                Boss = 1f - Normal;
            }
            else if (game.Phase != GamePhase.GameOver)
            {
                Normal = Mathf.MoveTowards(Normal, 1f, fadeStep);
                Boss = Mathf.MoveTowards(Boss, 0f, fadeStep);
            }
        }
    }

    internal sealed class BattleMusic
    {
        private readonly AudioSource voice;
        private AsyncOperationHandle<AudioClip> regular;
        private AsyncOperationHandle<AudioClip> major;
        private BattleMix mix = new() { Normal = 1f };

        internal float Normal => mix.Normal;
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
            mix = new BattleMix { Normal = 1f };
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
