using System;
using System.Collections.Generic;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.InputSystem;
using PlayerInput = BachAta.Input.PlayerInput;

namespace BachAta.Presentation.Audio
{
    /// <summary>
    /// Plays the game's sounds from what the simulation already exposes: the score-popup ring
    /// (kills, heals, power), the round state (hits, lost lives, results) and the fire input. Reads
    /// only, like the HUD. Shots and kills share a small round-robin pool; the one-off cues (hit, lost
    /// life, pickups, results) have their own voices, so a busy wave never cuts them off. A little
    /// pitch jitter keeps repeats from sounding identical. A press on any button taps
    /// (<see cref="PlayTap"/>), and a volume slider sounds the level it sets (<see cref="VolumePreview"/>).
    /// M toggles mute.
    /// The music loads after the round starts or as the options pop-up opens (its own bundle, so it never
    /// delays the start); only a round plays it. It loops
    /// and follows the player's flow through <see cref="MusicFlow"/>; a shockwave flanges it until
    /// the ring leaves the board. Music and effect volumes are player settings, saved in PlayerPrefs.
    /// </summary>
    public class SoundCues : MonoBehaviour
    {
        private const string MusicVolumeKey = "MusicVolume";
        private const string EffectsVolumeKey = "EffectsVolume";

        [SerializeField] private Sound shot;
        [SerializeField] private Sound kill;
        [SerializeField] private Sound minionPop;
        [SerializeField] private Sound hit;
        [SerializeField] private Sound lifeLost;
        [SerializeField] private Sound heal;
        [SerializeField] private Sound powerUp;
        [SerializeField] private Sound gameOver;
        [SerializeField] private Sound victory;

        [Tooltip("A bullet landing on an enemy that survives: keep it quiet, it plays constantly.")]
        [SerializeField] private Sound enemyHit;

        [Tooltip("A hit the shield takes: muffled, as it does no damage.")]
        [SerializeField] private Sound shieldHit;

        [SerializeField] private Sound shieldBreak;

        [Tooltip("A press on any button.")]
        [SerializeField] private Sound tap;

        [Tooltip("Round-robin voices for shots and kills.")]
        [SerializeField, Min(1)] private int effectVoices = 6;

        [Tooltip("Voices for the one-off cues, which the shot and kill stream never steals.")]
        [SerializeField, Min(1)] private int eventVoices = 2;

        [Tooltip("Seconds between shot sounds while firing: slower than the gun, so it doesn't drone.")]
        [SerializeField, Min(0.02f)] private float shotInterval = 0.12f;

        [Tooltip("Seconds between kill sounds: a wave dying at once is one crunch, not a clipping stack.")]
        [SerializeField, Min(0f)] private float killInterval = 0.04f;

        [Tooltip("Seconds between enemy-hit ticks: a bullet stream is a patter, not a buzz.")]
        [SerializeField, Min(0f)] private float enemyHitInterval = 0.06f;

        [Tooltip("Seconds between shield-hit thumps, for the same reason.")]
        [SerializeField, Min(0f)] private float shieldHitInterval = 0.06f;

        [Header("Wave explosions")]
        [Tooltip("Seconds between the pops of enemies the shockwave destroys: a cascade, not a wall.")]
        [SerializeField, Min(0f)] private float waveKillInterval = 0.07f;

        [Tooltip("Voices for wave pops and their echoes, so shots never cut the trails off.")]
        [SerializeField, Min(1)] private int echoVoices = 9;

        [SerializeField] private CueRules.Echo waveEcho = CueRules.Echo.Default;

        [Header("Music")]
        [SerializeField] private AssetReferenceT<AudioClip> music;
        [SerializeField] private MusicFlow.Tuning musicTuning = MusicFlow.Tuning.Default;
        [SerializeField] private MusicFlow.Flanger flanger = MusicFlow.Flanger.Default;

        [Header("Volume sliders")]
        [SerializeField] private VolumePreview.Tuning previewTuning = VolumePreview.Tuning.Default;

        private readonly List<SoundCue> cues = new();

        private Sound[] sounds;
        private AudioSource[] effects;
        private AudioSource[] events;
        private int nextEffect;
        private int nextEvent;
        private World world;
        private EntityQuery gameStateQuery;
        private EntityQuery playerQuery;
        private EntityQuery shieldQuery;
        private EntityQuery inputQuery;
        private EntityQuery cruisingQuery;
        private EntityQuery popupQuery;
        private CueRules.Snapshot last;
        private bool hasLast;
        private int lastSequence;
        private CueRules.Throttle shots;
        private CueRules.Throttle kills;
        private CueRules.Throttle pops;
        private CueRules.Throttle enemyHits;
        private CueRules.Throttle shieldHits;
        private int lastEnemyHits;
        private CueRules.Throttle waveKills;
        private int lastWaveKills;
        private AudioSource[] echoes;
        private int nextEcho;
        private EntityQuery weaponQuery;
        private AudioSource musicVoice;
        private BattleMusic battle;
        // Copies of the track at 1, 2 and 3 times the delay, at levels 1, feedback and feedback²: the
        // first echoes of a feedback loop, which is what gives a flanger its ringing comb.
        private readonly AudioSource[] flangeVoices = new AudioSource[3];
        private readonly float[] flangeDelays = new float[3];
        private AudioSource flanging;
        private EntityQuery waveQuery;
        private EntityQuery waveSettingsQuery;
        private UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<AudioClip> musicHandle;
        private MusicFlow.State musicState;
        private float musicVolume;
        private float effectsVolume;
        private VolumePreview preview;
        private AudioSource previewVoice;

        /// <summary>The player's music volume, 0 to 1; saved.</summary>
        /// <summary>A cue played, its sound or not: what the haptics follow (<c>HapticCues</c>).</summary>
        internal event Action<SoundCue> Cued;

        internal float MusicVolume
        {
            get => musicVolume;
            set
            {
                musicVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
            }
        }

        /// <summary>The player's sound-effects volume, 0 to 1; saved.</summary>
        internal float EffectsVolume
        {
            get => effectsVolume;
            set
            {
                effectsVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(EffectsVolumeKey, effectsVolume);
            }
        }

        /// <summary>The effects volume the player last saved, before any SoundCues is loaded.</summary>
        internal static float SavedEffectsVolume => PlayerPrefs.GetFloat(EffectsVolumeKey, 1f);

        private void Awake()
        {
            sounds = new[] { shot, kill, minionPop, hit, lifeLost, heal, powerUp, gameOver, victory, enemyHit, shieldHit, shieldBreak, tap };
            effects = CreateVoices(effectVoices);
            events = CreateVoices(eventVoices);
            echoes = CreateVoices(echoVoices);
            musicVoice = CreateVoices(1)[0];
            musicVoice.loop = true;
            battle = new BattleMusic(CreateVoices(1)[0]);
            for (var i = 0; i < flangeVoices.Length; i++)
            {
                flangeVoices[i] = CreateVoices(1)[0];
                flangeVoices[i].loop = true;
            }
            previewVoice = CreateVoices(1)[0];
            previewVoice.loop = true;
            musicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, 1f);
            effectsVolume = PlayerPrefs.GetFloat(EffectsVolumeKey, 1f);

            world = World.DefaultGameObjectInjectionWorld;
            var entityManager = world.EntityManager;
            gameStateQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<Health>());
            shieldQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<Shield>());
            inputQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerInput>());
            cruisingQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<Cruising>());
            popupQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ScorePopup>());
            waveQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Shockwave>());
            waveSettingsQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ShockwaveSettings>());
            weaponQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<WeaponLevel>(), ComponentType.ReadOnly<WeaponLevelStats>());
        }

        private void LateUpdate()
        {
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            {
                AudioListener.volume = AudioListener.volume > 0f ? 0f : 1f;
            }

            UpdateMusicPreview();
            if (!gameStateQuery.TryGetSingleton(out GameState state))
            {
                return;
            }

            kills.Tick(Time.deltaTime);
            pops.Tick(Time.deltaTime);
            enemyHits.Tick(Time.deltaTime);
            shieldHits.Tick(Time.deltaTime);
            waveKills.Tick(Time.deltaTime);
            PlayStateChanges(state);
            if (CueRules.NewCount(state.EnemyHits, ref lastEnemyHits, ref enemyHits, enemyHitInterval))
            {
                Play(SoundCue.EnemyHit);
            }

            if (CueRules.NewCount(state.WaveKills, ref lastWaveKills, ref waveKills, waveKillInterval))
            {
                PlayWaveKill();
            }

            PlayPopups();
            PlayShots(state);
            UpdateMusic(state);
        }

        private void OnDestroy()
        {
            battle?.Release();
            if (musicHandle.IsValid())
            {
                Addressables.Release(musicHandle);
            }

            if (world != null && world.IsCreated)
            {
                gameStateQuery.Dispose();
                playerQuery.Dispose();
                shieldQuery.Dispose();
                inputQuery.Dispose();
                cruisingQuery.Dispose();
                popupQuery.Dispose();
                waveQuery.Dispose();
                waveSettingsQuery.Dispose();
                weaponQuery.Dispose();
            }
        }

        /// <summary>The tap of a button press, on the one-off voices so the shots never cut it off.</summary>
        internal void PlayTap()
        {
            if (tap.Clip == null)
            {
                return;
            }

            var voice = NextVoice(false);
            voice.clip = tap.Clip;
            voice.volume = tap.Volume * effectsVolume;
            voice.pitch = 1f + UnityEngine.Random.Range(-tap.PitchJitter, tap.PitchJitter);
            voice.Play();
        }

        /// <summary>The effects slider moved: a kill crunch at the new volume, spaced so a drag is a patter.</summary>
        internal void PreviewEffects()
        {
            if (kill.Clip == null || !preview.EffectsTick(Time.unscaledTime, previewTuning))
            {
                return;
            }

            var voice = NextVoice(false);
            voice.clip = kill.Clip;
            voice.volume = kill.Volume * effectsVolume;
            voice.pitch = 1f + UnityEngine.Random.Range(-kill.PitchJitter, kill.PitchJitter);
            voice.Play();
        }

        /// <summary>
        /// The music slider moved. In a round the playing track already follows the volume; with none playing,
        /// the track plays at the new level until the slider rests (loading it if no round has yet).
        /// </summary>
        internal void PreviewMusic()
        {
            preview.MusicMoved(Time.unscaledTime);
            LoadMusic();
        }

        /// <summary>Starts loading the track if it isn't yet: the options pop-up asks, so a music slider's preview is ready.</summary>
        internal void LoadMusic()
        {
            if (!musicHandle.IsValid() && music.RuntimeKeyIsValid())
            {
                musicHandle = music.LoadAssetAsync();
            }
        }

        /// <summary>
        /// Starts loading any clip not loaded yet and returns the loaded fraction (1 = every clip
        /// plays on time). On WebGL the browser decodes clips asynchronously after the HUD arrives,
        /// and a clip played before that is silent, so the loader waits on this before the round.
        /// </summary>
        internal float LoadClips()
        {
            var loaded = 0;
            var total = 0;
            foreach (var sound in sounds)
            {
                if (sound.Clip == null)
                {
                    continue;
                }

                total++;
                switch (sound.Clip.loadState)
                {
                    case AudioDataLoadState.Loaded:
                        loaded++;
                        break;
                    case AudioDataLoadState.Failed:
                        throw new InvalidOperationException("audio clip failed to load: " + sound.Clip.name);
                    case AudioDataLoadState.Unloaded:
                        sound.Clip.LoadAudioData();
                        break;
                }
            }

            return total == 0 ? 1f : (float)loaded / total;
        }

        private void PlayStateChanges(in GameState state)
        {
            var now = new CueRules.Snapshot
            {
                Phase = state.Phase,
                Lives = state.Lives,
                Health = playerQuery.TryGetSingleton(out Health health) ? health.Value : 0,
                ShieldPoints = shieldQuery.TryGetSingleton(out Shield shield) ? shield.Points : 0,
            };

            // A new run (the first start or play again) restarts the music; continuing after a victory keeps it going.
            if (now.Phase == GamePhase.Playing && (!hasLast || (last.Phase != GamePhase.Playing && last.Phase != GamePhase.Victory)))
            {
                RestartMusic();
            }

            if (hasLast)
            {
                cues.Clear();
                CueRules.Changes(last, now, cues);
                foreach (var cue in cues)
                {
                    if (cue != SoundCue.ShieldHit || shieldHits.TryPlay(shieldHitInterval))
                    {
                        Play(cue);
                    }
                }
            }

            last = now;
            hasLast = true;
        }

        private void PlayPopups()
        {
            if (!popupQuery.TryGetSingletonEntity<ScorePopup>(out var ring))
            {
                return;
            }

            cues.Clear();
            var popups = world.EntityManager.GetBuffer<ScorePopup>(ring, true).AsNativeArray();
            CueRules.NewCues(popups, ref lastSequence, ref kills, killInterval, cues);
            foreach (var cue in cues)
            {
                if (cue != SoundCue.MinionPop || pops.TryPlay(killInterval))
                {
                    Play(cue);
                }
            }
        }

        private void PlayShots(in GameState state)
        {
            var fireHeld = inputQuery.TryGetSingleton(out PlayerInput input) && input.Fire;
            var firing = CueRules.Firing(state.IsPlaying, fireHeld, !cruisingQuery.IsEmpty);
            if (!firing)
            {
                // Released: the next press sounds at once.
                shots.Remaining = 0f;
                return;
            }

            shots.Tick(Time.deltaTime);
            if (shots.TryPlay(shotInterval))
            {
                Play(SoundCue.Shot);
            }
        }

        private void Play(SoundCue cue)
        {
            MusicFlow.OnCue(ref musicState, cue, musicTuning);
            Cued?.Invoke(cue);
            var sound = SoundFor(cue);
            if (sound.Clip == null)
            {
                return;
            }

            var voice = NextVoice(cue is SoundCue.Shot or SoundCue.Kill or SoundCue.MinionPop or SoundCue.EnemyHit or SoundCue.ShieldHit);
            voice.clip = sound.Clip;
            voice.volume = sound.Volume * effectsVolume;
            voice.pitch = 1f + UnityEngine.Random.Range(-sound.PitchJitter, sound.PitchJitter);
            voice.Play();
        }

        private void RestartMusic()
        {
            musicState = MusicFlow.Start();
            StopFlanger();
            battle.Stop();
            if (musicVoice.clip != null)
            {
                musicVoice.time = 0f;
                musicVoice.Play();
            }
        }

        // Loads on the first round, then starts once the browser has decoded it; until then it's silent.
        private void UpdateMusic(in GameState state)
        {
            if (state.Phase == GamePhase.Ready)
            {
                StopFlanger();
                battle.Stop();
                if (musicVoice.isPlaying)
                {
                    musicVoice.Stop();
                }

                return;
            }

            if (state.IsPlaying && musicVoice.clip == null)
            {
                LoadMusic();
                var clip = BattleMusic.Decoded(musicHandle);
                if (clip != null)
                {
                    musicVoice.clip = clip;
                    if (battle.Lead == null)
                    {
                        musicState.FadeIn = 0f;
                    }

                    musicVoice.Play();
                }
            }

            MusicFlow.Tick(ref musicState, WeaponFraction(), Time.deltaTime, musicTuning);
            var volume = MusicFlow.Volume(musicState, musicTuning) * musicVolume;
            var pitch = MusicFlow.Pitch(musicState, musicTuning);
            var fadeStep = musicTuning.FadeInSeconds > 0f ? Time.deltaTime / musicTuning.FadeInSeconds : 1f;
            battle.Update(state, volume, pitch, fadeStep);
            musicVoice.pitch = pitch * (1f - musicTuning.BossPitchDrop * battle.Slowdown);
            musicVoice.volume = volume * battle.Normal;
            if (musicState.Stop >= 1f)
            {
                musicVoice.Pause();
                battle.Stop();
            }

            // Victory freezes any exit wave behind the dialog.
            UpdateFlanger(battle.Lead ?? musicVoice, state.IsPlaying ? WaveProgress() : -1f);
        }

        // While a shockwave runs, the ring drives the sweep: the copy's delay behind the music follows
        // the ring's progress, so the whoosh travels with the wave; it stops once the ring has left.
        private void UpdateFlanger(AudioSource lead, float progress)
        {
            var mix = MusicFlow.FlangeMix(progress, flanger);
            if (mix <= 0f || !lead.isPlaying)
            {
                StopFlanger();
                return;
            }

            if (flanging != lead)
            {
                StopFlanger();
                StartFlanger(lead);
            }

            var delay = MusicFlow.FlangeDelay(progress, flanger);
            for (var i = 0; i < flangeVoices.Length; i++)
            {
                // Copy i sits (i + 1) times the delay behind, at feedback^i: the loop's i-th echo.
                var tapDelay = delay * (i + 1);
                flangeVoices[i].pitch = lead.pitch * MusicFlow.FlangeRate(flangeDelays[i], tapDelay, Time.deltaTime);
                flangeVoices[i].volume = lead.volume * mix * Mathf.Pow(flanger.Feedback, i);
                flangeDelays[i] = tapDelay;
            }
        }

        // Unconditional: a voice scheduled but not started yet reports isPlaying false, and Stop
        // is what cancels its pending start.
        private void StopFlanger()
        {
            if (flanging == null)
            {
                return;
            }

            flanging = null;
            foreach (var voice in flangeVoices)
            {
                voice.Stop();
            }
        }

        private float WaveProgress()
        {
            if (!waveQuery.TryGetSingleton(out Shockwave wave) || !waveSettingsQuery.TryGetSingleton(out ShockwaveSettings settings))
            {
                return -1f;
            }

            return MusicFlow.WaveProgress(wave.Active && !wave.Entrance, wave.Radius, settings.MaxRadius);
        }

        // Scheduled a moment ahead, each copy cued to where the music will be then minus its delay,
        // so all start in step to the sample: a few milliseconds apart is a comb, more is an echo.
        // A WebGL player drops the schedule, starting the copy at once and then again later, ahead
        // of the music. There the copies start now, at the music's position now: the browser reads
        // that position and starts the copy on the same audio clock, so they are in step without a lead.
        private void StartFlanger(AudioSource track)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            const double lead = 0;
#else
            const double lead = 0.05;
#endif
            var clip = track.clip;
            var ahead = (int)(lead * clip.frequency * track.pitch);
            var when = AudioSettings.dspTime + lead;
            flanging = track;
            for (var i = 0; i < flangeVoices.Length; i++)
            {
                flangeDelays[i] = MusicFlow.FlangeDelay(0f, flanger) * (i + 1);
                var delay = Mathf.RoundToInt(flangeDelays[i] * clip.frequency);
                var voice = flangeVoices[i];
                voice.clip = clip;
                voice.timeSamples = Mathf.Clamp(track.timeSamples + ahead - delay, 0, clip.samples - 1);
                voice.pitch = track.pitch;
                voice.volume = 0f;
#if UNITY_WEBGL && !UNITY_EDITOR
                voice.Play();
#else
                voice.PlayScheduled(when);
#endif
            }
        }

        // The music slider's preview: only while no track plays, at the player's volume, faded after the slider rests.
        private void UpdateMusicPreview()
        {
            var fade = preview.MusicFade(Time.unscaledTime, previewTuning);
            if (fade <= 0f || musicVoice.isPlaying || battle.Lead != null)
            {
                if (previewVoice.isPlaying)
                {
                    previewVoice.Stop();
                }

                return;
            }

            if (!previewVoice.isPlaying)
            {
                var clip = BattleMusic.Decoded(musicHandle);
                if (clip == null)
                {
                    return;
                }

                previewVoice.clip = clip;
                previewVoice.time = 0f;
                previewVoice.Play();
            }

            previewVoice.volume = previewTuning.MusicLevel * musicVolume * fade;
        }

        // The weapon level over the top level, so a maxed gun holds the most flow.
        private float WeaponFraction()
        {
            if (!weaponQuery.TryGetSingletonEntity<WeaponLevel>(out var player))
            {
                return 0f;
            }

            var entityManager = world.EntityManager;
            var levels = entityManager.GetBuffer<WeaponLevelStats>(player, true).Length;
            return levels > 1 ? (float)entityManager.GetComponentData<WeaponLevel>(player).Level / (levels - 1) : 0f;
        }

        // An enemy the shockwave set off: the kill crunch, lowered by how far out the ring is (a
        // Doppler, as if the wave carried it away), trailing echoes scheduled to the sample.
        private void PlayWaveKill()
        {
            Cued?.Invoke(SoundCue.Kill);
            if (kill.Clip == null)
            {
                return;
            }

            var pitch = CueRules.DopplerPitch(Mathf.Max(0f, WaveProgress()), waveEcho.DopplerLowest)
                * (1f + UnityEngine.Random.Range(-kill.PitchJitter, kill.PitchJitter));
            var start = AudioSettings.dspTime + 0.02;
            for (var i = 0; i <= waveEcho.Repeats; i++)
            {
                nextEcho = (nextEcho + 1) % echoes.Length;
                var voice = echoes[nextEcho];
                voice.clip = kill.Clip;
                voice.pitch = pitch * (1f - waveEcho.PitchDrop * i);
                voice.volume = kill.Volume * effectsVolume * Mathf.Pow(waveEcho.Decay, i);
                voice.PlayScheduled(start + waveEcho.DelaySeconds * i);
            }
        }

        private AudioSource NextVoice(bool effect)
        {
            if (effect)
            {
                nextEffect = (nextEffect + 1) % effects.Length;
                return effects[nextEffect];
            }

            nextEvent = (nextEvent + 1) % events.Length;
            return events[nextEvent];
        }

        private AudioSource[] CreateVoices(int count)
        {
            var voices = new AudioSource[count];
            for (var i = 0; i < count; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }

            return voices;
        }

        private Sound SoundFor(SoundCue cue)
        {
            switch (cue)
            {
                case SoundCue.Shot:
                    return shot;
                case SoundCue.Kill:
                    return kill;
                case SoundCue.MinionPop:
                    return minionPop;
                case SoundCue.Hit:
                    return hit;
                case SoundCue.LifeLost:
                    return lifeLost;
                case SoundCue.Heal:
                    return heal;
                case SoundCue.PowerUp:
                    return powerUp;
                case SoundCue.GameOver:
                    return gameOver;
                case SoundCue.EnemyHit:
                    return enemyHit;
                case SoundCue.ShieldHit:
                    return shieldHit;
                case SoundCue.ShieldBreak:
                    return shieldBreak;
                default:
                    return victory;
            }
        }

        [Serializable]
        private struct Sound
        {
            public AudioClip Clip;
            [Range(0f, 1f)] public float Volume;
            [Range(0f, 0.3f)] public float PitchJitter;
        }
    }
}
