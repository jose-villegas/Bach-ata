using BachAta.Presentation.Audio;
using Shared.Haptics;
using UnityEngine;

namespace BachAta.Presentation.Vibration
{
    /// <summary>
    /// The game's haptics: a pulse for each cue the sounds play (<see cref="SoundCues.Cued"/>) that a player should
    /// feel, and for a press on any button. Shots and bullets landing on enemies play none, as they run all the time.
    /// A heavier pulse is never cut short by the ticks of kills around it (<see cref="Haptics"/>). The intensity is a
    /// player setting, saved in PlayerPrefs: the options' VIBRATION slider sets it, answered by a hit's pulse at the
    /// new strength, and is hidden where the device can't vibrate.
    /// </summary>
    [RequireComponent(typeof(SoundCues))]
    public class HapticCues : MonoBehaviour
    {
        private const string IntensityKey = "HapticIntensity";

        [Tooltip("An enemy destroyed, by a bullet or by the shockwave: light, as a wave can be dozens.")]
        [SerializeField] private HapticPulse kill = new(HapticPrimitive.Tick, 0.5f, 15);

        [Tooltip("The ship hit; also what the slider plays as it moves.")]
        [SerializeField] private HapticPulse hit = new(HapticPrimitive.Click, 1f, 50);

        [SerializeField] private HapticPulse lifeLost = new(HapticPrimitive.Thud, 1f, 200);
        [SerializeField] private HapticPulse heal = new(HapticPrimitive.QuickRise, 0.5f, 60);
        [SerializeField] private HapticPulse powerUp = new(HapticPrimitive.QuickRise, 0.9f, 80);
        [SerializeField] private HapticPulse gameOver = new(HapticPrimitive.Thud, 1f, 300);
        [SerializeField] private HapticPulse victory = new(HapticPrimitive.SlowRise, 1f, 250);

        [Tooltip("A hit the shield takes: muffled, as it does no damage.")]
        [SerializeField] private HapticPulse shieldHit = new(HapticPrimitive.LowTick, 0.6f, 20);

        [SerializeField] private HapticPulse shieldBreak = new(HapticPrimitive.Click, 0.9f, 60);

        [Tooltip("A press on any button.")]
        [SerializeField] private HapticPulse tap = new(HapticPrimitive.Tick, 0.7f, 12);

        [Tooltip("Seconds between the pulses the slider plays while dragged.")]
        [SerializeField, Min(0f)] private float previewInterval = 0.15f;

        private SoundCues sounds;
        private Haptics haptics;
        private float lastPreview = float.NegativeInfinity;

        /// <summary>The device can vibrate, so the VIBRATION row shows.</summary>
        internal bool Supported => Haptics.Supported;

        internal float Intensity
        {
            get => Haptics.Intensity;
            set
            {
                Haptics.Intensity = value;
                PlayerPrefs.SetFloat(IntensityKey, Haptics.Intensity);
            }
        }

        // Made on first use, as the presenter reads the setting before this component's Awake may have run.
        private Haptics Haptics => haptics ??= new Haptics { Intensity = PlayerPrefs.GetFloat(IntensityKey, 1f) };

        private void Awake()
        {
            sounds = GetComponent<SoundCues>();
        }

        private void OnEnable()
        {
            sounds.Cued += Play;
        }

        private void OnDisable()
        {
            sounds.Cued -= Play;
        }

        internal void PlayTap()
        {
            Haptics.Play(tap);
        }

        /// <summary>The slider moved: a hit's pulse at the new intensity, spaced so a drag isn't a buzz.</summary>
        internal void Preview()
        {
            if (Time.unscaledTime - lastPreview < previewInterval)
            {
                return;
            }

            lastPreview = Time.unscaledTime;
            Haptics.Play(hit);
        }

        /// <summary>The pulse a cue plays: none for shots and for bullets on enemies.</summary>
        internal HapticPulse PulseFor(SoundCue cue)
        {
            switch (cue)
            {
                case SoundCue.Kill:
                case SoundCue.MinionPop:
                    return kill;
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
                case SoundCue.Victory:
                    return victory;
                case SoundCue.ShieldHit:
                    return shieldHit;
                case SoundCue.ShieldBreak:
                    return shieldBreak;
                default:
                    return default;
            }
        }

        private void Play(SoundCue cue)
        {
            Haptics.Play(PulseFor(cue));
        }
    }
}
