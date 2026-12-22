using BachAta.Looms;
using BachAta.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Worms
{
    /// <summary>
    /// The worms: how often holes open in the grid, how they move, and the worm in each (see
    /// <see cref="WormSystem"/>). One per gameplay scene.
    /// </summary>
    public class WormSpawnerAuthoring : MonoBehaviour
    {
        [Header("Links (alternating, like a chain)")]
        [SerializeField] private GameObject loopPrefab;
        [SerializeField] private GameObject barPrefab;

        [Header("Waves")]
        [Tooltip("Seconds a wave opens holes for. Then every worm still out goes back down its hole, worth nothing, and the hole closes.")]
        [SerializeField, Min(1f)] private float waveDuration = 30f;

        [Tooltip("Minimum seconds from a wave's end to the next one's start.")]
        [SerializeField, Min(0f)] private float waveBreak = 20f;

        [Tooltip("Stop spawning Gunships this many seconds before a wave. The wave waits for any still on the field.")]
        [SerializeField, Min(0f)] private float gunshipPauseLead = 4f;

        [Tooltip("The worms a wave keeps alive as it starts.")]
        [SerializeField, Range(1, 6)] private int firstWorms = 3;

        [Tooltip("The worms it keeps alive by its end, rising from the first count as it goes on.")]
        [SerializeField, Range(1, 6)] private int lastWorms = 5;

        [Tooltip("Seconds a wave takes to make up a missing worm as it starts.")]
        [SerializeField, Min(0.2f)] private float firstInterval = 3f;

        [Tooltip("Seconds it takes by its end, shortening as it goes on.")]
        [SerializeField, Min(0.2f)] private float lastInterval = 0.5f;

        [Tooltip("How fast a worm goes back down its hole at a wave's end, units per second along its path.")]
        [SerializeField, Min(0.5f)] private float withdrawSpeed = 8f;

        [Tooltip("Seconds before the first wave, once worms have started.")]
        [SerializeField, Min(0f)] private float firstDelay = 4f;

        [Tooltip("Rounds cleared before worms come: 1 starts them in the second round.")]
        [SerializeField, Min(0)] private int firstRound = 1;

        [SerializeField] private uint seed = 7;

        [Header("Loom (alternate waves)")]
        [SerializeField] private GameObject loomPrefab;
        [SerializeField] private Material threadMaterial;
        [SerializeField] private LoomSettings loom;

        [Header("Hole")]
        [SerializeField, Min(0.5f)] private float holeRadius = 2f;

        [Tooltip("Strength at full depth: near -1 the middle falls almost to a point.")]
        [SerializeField, Range(-0.99f, -0.1f)] private float depth = -0.99f;

        [Tooltip("How far the grid swirls into it at full depth, in degrees, wound the same way as the worm.")]
        [SerializeField, Range(0f, 180f)] private float twistDegrees = 90f;

        [Tooltip("Seconds to ease from flat to full depth.")]
        [SerializeField, Min(0.1f)] private float openTime = 1.5f;

        [Tooltip("The closest two holes' centres come. Kept to at least two radii, so holes never overlap. Holes stay where they open.")]
        [SerializeField, Min(0f)] private float separation = 4.5f;

        [Tooltip("The nearest a new hole opens to the player.")]
        [SerializeField, Min(0f)] private float playerClearance = 3f;

        [Tooltip("The least room between a new hole's rim and the bottom of the field, so the player can still slip past underneath.")]
        [SerializeField, Min(0f)] private float bottomMargin = 2.5f;

        [Header("Crawl (snake-like, once out of the hole)")]
        [Tooltip("Units per second.")]
        [SerializeField, Min(0f)] private float speed = 1.4f;
        [SerializeField, Range(0f, 90f)] private float weaveDegrees = 40f;

        [Tooltip("Weaves per second, side to side and back.")]
        [SerializeField, Min(0f)] private float weaveFrequency = 0.5f;

        [Tooltip("How fast the head turns from an edge or another worm, degrees per second.")]
        [SerializeField, Min(0f)] private float turnDegrees = 120f;

        [Header("Worm")]
        [Tooltip("A ceiling on a worm's length: one that has grown this many links stops where it is. Until then it keeps growing.")]
        [SerializeField, Range(16, 1000)] private int maxLinks = 400;

        [Tooltip("The spiral's outer end, as a fraction of the hole's radius.")]
        [SerializeField, Range(0.3f, 1f)] private float rimFraction = 0.8f;

        [Tooltip("The spiral's turns from the centre to the rim.")]
        [SerializeField, Range(0.25f, 3f)] private float turns = 1f;

        [Tooltip("Degrees of spiral between one link and the next: smaller packs them closer.")]
        [SerializeField, Range(2f, 45f)] private float linkStepDegrees = 18f;

        [Tooltip("A link's scale at the rim; it shrinks toward the centre.")]
        [SerializeField, Min(0.05f)] private float linkScale = 0.825f;

        [Tooltip("A link's hitbox radius at the rim.")]
        [SerializeField, Min(0.01f)] private float linkRadius = 0.3f;

        [Header("Hiding from a shockwave")]
        [Tooltip("How close a shockwave's ring comes to any part of a worm before it hides, in units. At the ring's 8 units/s, 2.5 is about 0.3 s, so a worm is under the grid before the ring gets there.")]
        [SerializeField, Min(0f)] private float hideLead = 2.5f;

        [Tooltip("Seconds a hiding worm's links take to sink into the grid. It comes out again from nothing once the ring has passed its hole.")]
        [SerializeField, Min(0.01f)] private float hideTime = 0.2f;

        [Tooltip("How fast the head winds out of the hole, degrees of spiral per second.")]
        [SerializeField, Min(1f)] private float emergeDegrees = 220f;

        [Tooltip("How fast the spiral turns while the worm winds out, degrees per second; it stops once the head is out.")]
        [SerializeField] private float spinDegrees = 60f;

        [Tooltip("Player bullet hits to bring it down, at one damage each.")]
        [SerializeField, Min(1)] private int health = 60;
        [SerializeField, Min(0)] private int score = 2500;

        [Header("Death")]
        [Tooltip("A worm shot down always leaves a pickup where its hole was: this one for a hurt player...")]
        [SerializeField] private GameObject healthPickup;

        [Tooltip("...else this one.")]
        [SerializeField] private GameObject powerPickup;

        [Tooltip("Seconds between one link bursting and the next; a long worm's come closer, so it bursts in at most 3 s.")]
        [SerializeField, Min(0f)] private float burstInterval = 0.05f;

        [Tooltip("The release spring's stiffness: higher snaps back faster.")]
        [SerializeField, Min(1f)] private float releaseStiffness = 40f;

        [Tooltip("Its damping, as a fraction of critical: lower overshoots further into a bulge.")]
        [SerializeField, Range(0.05f, 1f)] private float releaseDamping = 0.3f;

        private class Baker : Baker<WormSpawnerAuthoring>
        {
            public override void Bake(WormSpawnerAuthoring authoring)
            {
                if (authoring.loopPrefab == null || authoring.barPrefab == null)
                {
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.None);
                var fold = authoring.loom;
                var loomPrefab = Entity.Null;
                if (authoring.threadMaterial == null || authoring.loomPrefab == null || fold.Passes <= 0)
                {
                    fold = default;
                }
                else
                {
                    fold.Warning = math.max(0.1f, fold.Warning);
                    fold.WarpSeconds = math.clamp(fold.WarpSeconds, 0f, fold.Warning);
                    fold.GrowSeconds = math.clamp(fold.GrowSeconds, 0f, fold.Warning - fold.WarpSeconds);
                    fold.WeaveSeconds = math.clamp(fold.WeaveSeconds, 0f, fold.Warning - fold.WarpSeconds - fold.GrowSeconds);
                    fold.Sweep = math.max(0.1f, fold.Sweep);
                    fold.Recovery = math.max(0.1f, fold.Recovery);
                    fold.DissolveSeconds = math.clamp(fold.DissolveSeconds, 0f, fold.Interval);
                    fold.ReleaseKick = math.max(0f, fold.ReleaseKick);
                    fold.Health = math.max(1, fold.Health);
                    fold.CoreRadius = math.clamp(fold.CoreRadius, 0.1f, 1f);
                    fold.GapWidth = math.max(fold.CoreRadius * 2f, fold.GapWidth);
                    fold.PullRadius = math.max(0.1f, fold.PullRadius);
                    fold.PullStrength = math.saturate(fold.PullStrength);
                    fold.TurretPauseLead = math.max(0f, fold.TurretPauseLead);
                    fold.HalfThickness = math.max(0.01f, fold.HalfThickness);
                    fold.StartInset = math.max(fold.CoreRadius, fold.StartInset);
                    loomPrefab = GetEntity(authoring.loomPrefab, TransformUsageFlags.Dynamic);
                    AddComponent(entity, new LoomLook { Material = authoring.threadMaterial });
                }

                AddComponent(entity, new WormSettings
                {
                    Loom = fold,
                    LoomPrefab = loomPrefab,
                    LoopPrefab = GetEntity(authoring.loopPrefab, TransformUsageFlags.Dynamic),
                    BarPrefab = GetEntity(authoring.barPrefab, TransformUsageFlags.Dynamic),
                    WaveDuration = authoring.waveDuration,
                    WaveBreak = authoring.waveBreak,
                    GunshipPauseLead = authoring.gunshipPauseLead,
                    FirstInterval = authoring.firstInterval,
                    LastInterval = authoring.lastInterval,
                    FirstWorms = authoring.firstWorms,
                    LastWorms = authoring.lastWorms,
                    WithdrawSpeed = authoring.withdrawSpeed,
                    FirstDelay = authoring.firstDelay,
                    FirstRound = authoring.firstRound,
                    HoleRadius = authoring.holeRadius,
                    Depth = authoring.depth,
                    Twist = math.radians(authoring.twistDegrees),
                    OpenTime = authoring.openTime,
                    Separation = math.max(authoring.separation, 2f * authoring.holeRadius),
                    PlayerClearance = authoring.playerClearance,
                    BottomMargin = authoring.bottomMargin,
                    Speed = authoring.speed,
                    WeaveAmplitude = math.radians(authoring.weaveDegrees),
                    WeaveFrequency = 2f * math.PI * authoring.weaveFrequency,
                    TurnRate = math.radians(authoring.turnDegrees),
                    MaxLinks = authoring.maxLinks,
                    RimFraction = authoring.rimFraction,
                    Turns = authoring.turns,
                    LinkStep = math.radians(authoring.linkStepDegrees),
                    LinkScale = authoring.linkScale,
                    LinkRadius = authoring.linkRadius,
                    HideLead = authoring.hideLead,
                    HideTime = authoring.hideTime,
                    EmergeRate = math.radians(authoring.emergeDegrees),
                    Spin = math.radians(authoring.spinDegrees),
                    Health = authoring.health,
                    Score = authoring.score,
                    HealthPickup = authoring.healthPickup != null ? GetEntity(authoring.healthPickup, TransformUsageFlags.Dynamic) : Entity.Null,
                    PowerPickup = authoring.powerPickup != null ? GetEntity(authoring.powerPickup, TransformUsageFlags.Dynamic) : Entity.Null,
                    BurstInterval = authoring.burstInterval,
                    ReleaseStiffness = authoring.releaseStiffness,
                    ReleaseDamping = authoring.releaseDamping,
                });

                var spawner = new WormSpawner { Cycle = -authoring.firstDelay, Random = Unity.Mathematics.Random.CreateFromIndex(authoring.seed) };
                AddComponent(entity, spawner);
                AddComponent(entity, new InitialWormSpawner { Value = spawner });
            }
        }
    }
}
