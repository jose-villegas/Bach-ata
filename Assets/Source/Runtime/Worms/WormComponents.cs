using BachAta.Looms;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Worms
{
    internal enum Encounter : byte
    {
        Regular,
        Worm,
        Loom,
    }

    public enum WormPhase : byte
    {
        /// <summary>The hole deepens from flat; halfway down, the worm starts to spiral out.</summary>
        Opening,

        /// <summary>Full depth. The worm spirals out to the rim, then crawls off around the field.</summary>
        Open,

        /// <summary>
        /// A shockwave is about to reach it: its links sink into the grid and are gone, and once the
        /// ring has passed the hole the worm comes out again from nothing, growing as it did at first.
        /// </summary>
        Hiding,

        /// <summary>Its wave is over: the worm goes back down the way it came, links vanishing into the centre, worth nothing.</summary>
        Withdrawing,

        /// <summary>Shot down: its links burst one by one from the head back into the hole.</summary>
        Dissolving,

        /// <summary>The pinch lets go: the hole springs back through a bulge to flat, then is gone.</summary>
        Releasing,
    }

    /// <summary>
    /// A worm and the hole it lives in, on one entity with its <see cref="Effects.GridHole"/>, its
    /// <see cref="Combat.Health"/> (every link's hits land here) and its <see cref="Combat.ScoreValue"/>.
    /// </summary>
    public struct WormHole : IComponentData
    {
        public WormPhase Phase;

        /// <summary>Seconds in this phase.</summary>
        public float Age;

        /// <summary>Seconds since it opened: drives the worm's weave.</summary>
        public float Clock;

        /// <summary>
        /// How far along its path the head is, in radians of spiral: 0 is the hole's centre and
        /// <see cref="WormMath.SpiralEnd"/> the rim. Past the rim the path is the head's
        /// <see cref="WormTrail"/>, one radian there being the rim's radius in distance.
        /// </summary>
        public float Emerged;

        /// <summary>How far the spiral has turned. It turns while the head winds out, and stops once the head is past the rim.</summary>
        public float Spin;

        /// <summary>The way the head crawls once out, before the weave is added, in radians; steering turns it.</summary>
        public float Heading;

        /// <summary>How fast the hole's strength is changing while it lets go.</summary>
        public float StrengthVelocity;

        /// <summary>Links so far: the worm grows one more each time its last one comes out of the centre.</summary>
        public int Links;
    }

    /// <summary>
    /// Where a worm's head has been since it left the hole, oldest first, with the distance crawled
    /// to each point: the links behind it follow the same path, all the way back to the rim.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct WormTrail : IBufferElementData
    {
        public float2 Position;
        public float Distance;
    }

    /// <summary>One link of a worm: an enemy that is hit, but whose hits go to the worm (<see cref="Combat.HealthOwner"/>).</summary>
    public struct WormLink : IComponentData
    {
        public Entity Hole;

        /// <summary>0 is the head; the tail is the last, deepest in the hole.</summary>
        public int Index;
    }

    /// <summary>Singleton: how worms look, move and die, as baked by WormSpawnerAuthoring.</summary>
    public struct WormSettings : IComponentData
    {
        /// <summary>Links alternate between these: a loop seen face-on, then one seen edge-on, like a chain.</summary>
        public Entity LoopPrefab;
        public Entity BarPrefab;

        /// <summary>Seconds a wave opens holes for; then its worms withdraw.</summary>
        public float WaveDuration;

        /// <summary>Minimum seconds from a wave's end to the next one's start.</summary>
        public float WaveBreak;

        public float GunshipPauseLead;
        public LoomSettings Loom;
        public Entity LoomPrefab;

        /// <summary>
        /// How long the wave takes to make up a missing worm, in seconds: from this at its start,
        /// shortening to <see cref="LastInterval"/> by its end.
        /// </summary>
        public float FirstInterval;
        public float LastInterval;

        /// <summary>The worms a wave keeps alive: this many as it starts, rising to <see cref="LastWorms"/> by its end.</summary>
        public int FirstWorms;
        public int LastWorms;

        /// <summary>How fast a worm goes back down its hole at a wave's end, units per second along its path.</summary>
        public float WithdrawSpeed;
        public float FirstDelay;

        /// <summary>Worms come from this many rounds cleared on.</summary>
        public int FirstRound;

        public float HoleRadius;

        /// <summary>The hole's strength at full depth (see <see cref="Effects.GridSystem.Hold"/>).</summary>
        public float Depth;

        /// <summary>The grid's swirl at full depth, in radians, wound the same way as the worm.</summary>
        public float Twist;
        public float OpenTime;

        /// <summary>The closest two holes' centres may be; at least two radii, so they never overlap. Holes stay where they open.</summary>
        public float Separation;

        /// <summary>The nearest a new hole opens to the player.</summary>
        public float PlayerClearance;

        /// <summary>The least room between a new hole's rim and the bottom of the field, where the player flies.</summary>
        public float BottomMargin;

        /// <summary>The worm's crawl once out of its hole, units per second, weaving either side of its heading.</summary>
        public float Speed;
        public float WeaveAmplitude;
        public float WeaveFrequency;

        /// <summary>How fast the head turns away from an edge or another worm's head, radians per second.</summary>
        public float TurnRate;

        /// <summary>
        /// A ceiling on a worm's length, for the frame's sake: a worm that has grown this many links
        /// stops where it is. Until then it keeps growing out of its hole.
        /// </summary>
        public int MaxLinks;

        /// <summary>The worm's spiral: its outer end, as a fraction of the hole's radius, and its turns from the centre.</summary>
        public float RimFraction;
        public float Turns;

        /// <summary>The angle between links along the spiral, radians: the spacing is this times the distance out, as is the size.</summary>
        public float LinkStep;

        /// <summary>A link's scale at the rim; it shrinks toward the centre in step with its distance.</summary>
        public float LinkScale;

        /// <summary>A link's hitbox at the rim: it shrinks with the link, so the deep part is hard to hit.</summary>
        public float LinkRadius;

        /// <summary>How close a shockwave's ring comes to any part of a worm before it hides, in units.</summary>
        public float HideLead;

        /// <summary>Seconds a hiding worm's links take to sink into the grid.</summary>
        public float HideTime;

        /// <summary>How fast the head winds out, radians of spiral per second.</summary>
        public float EmergeRate;

        /// <summary>How fast the spiral turns while the worm winds out, radians per second.</summary>
        public float Spin;

        public int Health;
        public int Score;

        /// <summary>A worm shot down always leaves one of these where its hole was: health for a hurt player, else power.</summary>
        public Entity HealthPickup;
        public Entity PowerPickup;

        /// <summary>Seconds between one link bursting and the next; a long worm's are closer, so its burst takes at most <see cref="WormMath.LongestBurst"/>.</summary>
        public float BurstInterval;

        /// <summary>The release spring: stiffness, and its damping as a fraction of critical (under 1 overshoots into a bulge).</summary>
        public float ReleaseStiffness;
        public float ReleaseDamping;
    }

    /// <summary>Singleton: where the waves are, and when the next worm comes.</summary>
    public struct WormSpawner : IComponentData
    {
        /// <summary>
        /// Seconds into the current encounter and its following break. Negative before the first wave.
        /// </summary>
        public float Cycle;

        /// <summary>Seconds to the next hole in this wave.</summary>
        public float Timer;
        public Random Random;
        public bool LoomTurn;
        public int LoomPass;
        public float LoomSide;

        internal readonly float Duration(in WormSettings settings)
        {
            return LoomTurn ? settings.Loom.Duration : settings.WaveDuration;
        }

        internal readonly Encounter Roster(in WormSettings settings, int roundsCleared, float deltaTime)
        {
            if (roundsCleared < settings.FirstRound)
            {
                return Encounter.Regular;
            }

            // The spawn job runs before the clock advances. Include the tick that starts the encounter.
            var next = Cycle + deltaTime;
            var duration = Duration(settings);
            if (Cycle < duration)
            {
                if (LoomTurn)
                {
                    return Encounter.Loom;
                }

                return next >= -settings.GunshipPauseLead ? Encounter.Worm : Encounter.Regular;
            }

            var untilNext = duration + settings.WaveBreak - next;
            if (!LoomTurn && settings.Loom.Passes > 0)
            {
                return untilNext <= settings.Loom.TurretPauseLead ? Encounter.Loom : Encounter.Regular;
            }

            return untilNext <= settings.GunshipPauseLead ? Encounter.Worm : Encounter.Regular;
        }
    }

    /// <summary>The spawner as baked, kept for "play again".</summary>
    public struct InitialWormSpawner : IComponentData
    {
        public WormSpawner Value;
    }
}
