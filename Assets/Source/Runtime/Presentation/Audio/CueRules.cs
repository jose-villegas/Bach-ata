using System.Collections.Generic;
using BachAta.Effects;
using BachAta.Simulation;
using Unity.Collections;
using UnityEngine;

namespace BachAta.Presentation.Audio
{
    public enum SoundCue
    {
        Shot,
        Kill,
        Hit,
        LifeLost,
        Heal,
        PowerUp,
        GameOver,
        Victory,

        /// <summary>A player bullet landing on an enemy that survives it.</summary>
        EnemyHit,

        /// <summary>A hit the shield takes for the ship: muffled, as it does no damage.</summary>
        ShieldHit,

        /// <summary>The shield running dry.</summary>
        ShieldBreak,
        MinionPop,
    }

    /// <summary>
    /// Which sounds a change between two frames calls for. Pure, so the rules (a lost life is a boom,
    /// not also a hit; a restart is silent) are unit-tested without audio.
    /// </summary>
    public static class CueRules
    {
        public struct Snapshot
        {
            public GamePhase Phase;
            public int Lives;
            public int Health;
            public int ShieldPoints;
        }

        /// <summary>At most one sound per interval: the shot while firing, and kills when a wave dies at once.</summary>
        public struct Throttle
        {
            public float Remaining;

            public void Tick(float deltaTime)
            {
                Remaining = Mathf.Max(0f, Remaining - deltaTime);
            }

            public bool TryPlay(float interval)
            {
                if (Remaining > 0f)
                {
                    return false;
                }

                Remaining = interval;
                return true;
            }
        }

        /// <summary>
        /// The cues for popups newer than <paramref name="lastSequence"/>, which it advances. Kills go
        /// through <paramref name="kills"/> so a wave dying at once is one crunch, not a clipping stack.
        /// </summary>
        public static void NewCues(NativeArray<ScorePopup> popups, ref int lastSequence, ref Throttle kills, float killInterval, List<SoundCue> cues)
        {
            foreach (var popup in popups)
            {
                if (popup.Sequence <= lastSequence)
                {
                    continue;
                }

                lastSequence = popup.Sequence;
                var cue = ForPopup(popup.Kind);
                if (cue != SoundCue.Kill || kills.TryPlay(killInterval))
                {
                    cues.Add(cue);
                }
            }
        }

        /// <summary>
        /// Whether the gun sounds: the round is on, fire is held, and the ship is the player's. Flying itself home
        /// after START it doesn't fire, though the touch that pressed START still holds fire.
        /// </summary>
        public static bool Firing(bool playing, bool fireHeld, bool cruising)
        {
            return playing && fireHeld && !cruising;
        }

        /// <summary>
        /// True when an ever-increasing count (enemy hits, wave kills) rose since
        /// <paramref name="last"/> (which it advances) and the throttle allows a sound: a stream is a
        /// patter, not a buzz. A restart lowers the count, which just resyncs.
        /// </summary>
        public static bool NewCount(int count, ref int last, ref Throttle throttle, float interval)
        {
            var rose = count > last;
            last = count;
            return rose && throttle.TryPlay(interval);
        }

        /// <summary>
        /// A stylised Doppler for explosions the shockwave sets off: the further out the ring, the
        /// lower they sound, as if the wave carried them away. <paramref name="progress"/> is 0 at the
        /// ship to 1 at the ring's reach.
        /// </summary>
        public static float DopplerPitch(float progress, float lowest)
        {
            return Mathf.Lerp(1f, lowest, Mathf.Clamp01(progress));
        }

        /// <summary>
        /// The trail behind a wave explosion: <see cref="Repeats"/> echoes <see cref="DelaySeconds"/>
        /// apart, each <see cref="Decay"/> as loud and <see cref="PitchDrop"/> lower than the last;
        /// <see cref="DopplerLowest"/> is the pitch at the ring's reach.
        /// </summary>
        [System.Serializable]
        public struct Echo
        {
            [Min(0)] public int Repeats;
            [Min(0f)] public float DelaySeconds;
            [Range(0f, 1f)] public float Decay;
            [Range(0f, 0.5f)] public float PitchDrop;
            [Range(0.1f, 1f)] public float DopplerLowest;

            public static Echo Default => new()
            {
                Repeats = 2,
                DelaySeconds = 0.14f,
                Decay = 0.45f,
                PitchDrop = 0.05f,
                DopplerLowest = 0.7f,
            };
        }

        public static void Changes(in Snapshot before, in Snapshot after, List<SoundCue> cues)
        {
            if (before.Phase == GamePhase.Playing && after.Phase == GamePhase.GameOver)
            {
                cues.Add(SoundCue.GameOver);
            }
            else if (before.Phase == GamePhase.Playing && after.Phase == GamePhase.Victory)
            {
                cues.Add(SoundCue.Victory);
            }

            // Only losses during play: a restart refills lives and health silently.
            if (before.Phase != GamePhase.Playing)
            {
                return;
            }

            // The fatal hit and the respawn land in one step: lives drop and health refills.
            if (after.Lives < before.Lives)
            {
                cues.Add(SoundCue.LifeLost);
            }
            else if (after.Health < before.Health)
            {
                cues.Add(SoundCue.Hit);
            }

            // Pickups raise it silently: they have their own sound.
            if (after.ShieldPoints < before.ShieldPoints)
            {
                cues.Add(after.ShieldPoints <= 0 ? SoundCue.ShieldBreak : SoundCue.ShieldHit);
            }
        }

        public static SoundCue ForPopup(PopupKind kind)
        {
            switch (kind)
            {
                case PopupKind.MinionScore:
                    return SoundCue.MinionPop;
                case PopupKind.Heal:
                    return SoundCue.Heal;
                case PopupKind.PowerUp:
                case PopupKind.MaxPower:
                case PopupKind.ShieldUp:
                case PopupKind.MaxShield:
                    return SoundCue.PowerUp;
                default:
                    return SoundCue.Kill;
            }
        }
    }
}
