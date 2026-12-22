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
        private float bossFade;
        private bool returning;
        private int nextCue;
        internal float Slowdown;

        internal readonly float Normal => returning
            ? Mathf.SmoothStep(1f, 0f, blend)
            : Mathf.Max(0f, Mathf.Cos(blend * Mathf.PI * .5f));
        internal readonly float Boss => returning ? Mathf.SmoothStep(0f, 1f, bossFade) : Mathf.Sin(blend * Mathf.PI * .5f);

        /// <returns>A cue only on the silent frame that starts a bridge.</returns>
        internal MusicFlow.ReturnCue? Tick(in GameState game, bool ready, float deltaTime, in MusicFlow.Tuning tuning)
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
                bossFade = 1f;
                Slowdown = 0f;
                return NextCue(tuning.BossReturnCues);
            }

            var seconds = returning ? tuning.BossReturnSeconds : tuning.FadeInSeconds;
            blend = Fade(blend, deltaTime, seconds);
            Slowdown = Mathf.Min(Slowdown, blend);
            if (returning)
            {
                bossFade = Fade(bossFade, deltaTime, tuning.BossFadeOutSeconds);
                returning = blend > 0f || bossFade > 0f;
            }

            return null;
        }

        private static float Fade(float remaining, float deltaTime, float seconds)
        {
            return Mathf.MoveTowards(remaining, 0f, seconds > 0f ? deltaTime / seconds : 1f);
        }

        private MusicFlow.ReturnCue NextCue(MusicFlow.ReturnCue[] cues)
        {
            if (cues == null || cues.Length == 0)
            {
                return default;
            }

            var cue = cues[nextCue % cues.Length];
            nextCue = (nextCue + 1) % cues.Length;
            return cue;
        }
    }

    internal sealed class ThemeBridge
    {
        private readonly AudioSource main;
        private readonly AudioSource bridge;
        private MusicFlow.ReturnCue cue;

        internal AudioSource Lead => bridge.clip != null && bridge.volume > main.volume ? bridge : null;

        internal ThemeBridge(AudioSource main, AudioSource bridge)
        {
            this.main = main;
            this.bridge = bridge;
        }

        internal void Begin(in MusicFlow.ReturnCue next)
        {
            Stop();
            var clip = main.clip;
            if (clip == null)
            {
                return;
            }

            main.volume = 0f;
            var start = Mathf.RoundToInt(next.Start * clip.frequency);
            if (!next.CanSplice(clip.length))
            {
                main.timeSamples = start >= 0 && start < clip.samples ? start : 0;
                return;
            }

            // Start the later phrase muted alongside the bridge. Both follow every pitch
            // change together, so the join needs no seek or frame-accurate timer.
            cue = next;
            main.Stop();
            main.timeSamples = Mathf.RoundToInt(cue.EntryStart * clip.frequency);
            bridge.clip = clip;
            bridge.volume = 0f;
            bridge.timeSamples = start;
#if UNITY_WEBGL && !UNITY_EDITOR
            main.Play();
            bridge.Play();
#else
            var when = AudioSettings.dspTime + .05;
            main.PlayScheduled(when);
            bridge.PlayScheduled(when);
#endif
        }

        internal void Update(float volume, float pitch)
        {
            main.pitch = pitch;
            if (bridge.clip != null)
            {
                var blend = cue.Blend(bridge.timeSamples / (float)bridge.clip.frequency);
                if (blend < 1f)
                {
                    bridge.pitch = pitch;
                    bridge.volume = volume * Mathf.Cos(blend * Mathf.PI * .5f);
                    main.volume = volume * Mathf.Sin(blend * Mathf.PI * .5f);
                    return;
                }

                Stop();
            }

            main.volume = volume;
        }

        internal void Stop()
        {
            if (bridge != null && bridge.clip != null)
            {
                bridge.Stop();
                bridge.clip = null;
            }
        }
    }

    internal sealed class BattleMusic
    {
        private readonly ThemeBridge theme;
        private readonly AudioSource voice;
        private AsyncOperationHandle<AudioClip> regular;
        private AsyncOperationHandle<AudioClip> major;
        private BattleMix mix;

        internal AudioSource Lead => mix.Boss > 0.5f ? voice : theme.Lead;

        internal BattleMusic(AudioSource main, AudioSource voice, AudioSource bridge)
        {
            theme = new ThemeBridge(main, bridge);
            this.voice = voice;
            voice.loop = true;
        }

        internal void Update(in GameState game, float volume, float pitch, float deltaTime, in MusicFlow.Tuning tuning)
        {
            var clip = game.IsPlaying && game.Objective != BossGoal.None ? Track(game.Stage.Major) : null;
            var wasPlaying = mix.Boss > 0f;
            var cue = mix.Tick(game, clip != null, deltaTime, tuning);
            if (cue.HasValue)
            {
                theme.Begin(cue.Value);
            }

            theme.Update(volume * mix.Normal, pitch * (1f - tuning.BossPitchDrop * mix.Slowdown));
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
            theme.Stop();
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
