using BachAta.Bosses;
using BachAta.Effects;
using BachAta.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Enemies
{
    public class EnemySpawnerAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject[] enemyPrefabs = new GameObject[0];
        [SerializeField] private float interval = 1f;
        [SerializeField] private int enemiesPerRound = 8;
        [SerializeField] private float roundBreak = 2.5f;

        [Tooltip("Each round's spawn interval is the previous one times this, down to Min Interval.")]
        [SerializeField] private float intervalScalePerRound = 0.88f;

        [SerializeField, Min(0.02f)] private float minInterval = 0.35f;

        [Tooltip("Each round spawns this many more enemies than the last, up to Max Enemies Per Round.")]
        [SerializeField, Min(0)] private int enemiesPerRoundGrowth = 2;

        [SerializeField, Min(1)] private int maxEnemiesPerRound = 30;

        [Tooltip("Each round rolls a spawn multiplier between 1 and a cap that grows with the player's power: 1 at the starting gun, this at max power.")]
        [SerializeField, Min(1f)] private float maxSpawnMultiplier = 3f;

        // Fixed seed: the same run spawns the same enemies, which keeps play-testing reproducible.
        [SerializeField] private uint seed = 1942;

        [Header("Flank waves")]
        [Tooltip("Share of enemies entering from the left or right edge in round 1; grows each round up to Max Side Chance.")]
        [SerializeField, Range(0f, 1f)] private float sideChance;

        [SerializeField, Range(0f, 1f)] private float sideChancePerRound = 0.1f;
        [SerializeField, Range(0f, 1f)] private float maxSideChance = 0.5f;

        [Tooltip("Entry height range, as fractions of the playfield's half-height (0 is the middle, 1 the top). "
            + "Low entries stay outside a bottom-centre fan longest. Clamped to -1..1.")]
        [SerializeField] private Vector2 sideHeight = new(-0.3f, 0.35f);

        [Tooltip("Entry angle range below horizontal, degrees: low skims across, high dives. Clamped to 0..80.")]
        [SerializeField] private Vector2 sideAngleDegrees = new(15f, 40f);

        [Header("Boss encounters")]
        [SerializeField] private BossStages stages = DefaultStages;
        [SerializeField] private BossSettings boss = DefaultBoss;
        [SerializeField] private BossPlating plating = BossPlating.Default;
        [SerializeField] private Material bossMaterial;

        internal static BossStages DefaultStages => new()
        {
            EveryRounds = 5, MajorEvery = 3, WarningSeconds = 4f, Sweeps = 3f,
            HealthGrowth = 0.05f, MaxHealthScale = 1.5f, MajorHealthScale = 1.35f,
            WarningTint = new float3(0.86f, 0.25f, 1.25f),
            MajorTint = new float3(2.4f, 0.31f, 0.06f),
        };

        internal static BossSettings DefaultBoss => new()
        {
            FirstSeed = 19,
            Bias = new BossBias
            {
                Halo = 1f, Spine = 1f, Pincer = 1f, Comet = 1f,
                Wing = 1f, Carrier = 1f, Octopus = 1f, Spider = 1f,
                Focus = 10f,
            },
            Period = 6f,
            Travel = 25f,
            DriveShare = 0.3f,
            OpenFraction = new float2(0.25f, 0.6f),
            ScorePerHealth = 20,
            ContactDamage = 1,
            VolleyInterval = 2.1f,
            FirstShot = 1.6f,
            Stagger = 0.43f,
            FanCount = 5,
            SpiralCount = 12,
            SpreadDegrees = 62f,
            SpinDegrees = 13f,
            Entrance = new EntranceSettings
            {
                BeatSeconds = 60f / 136f, MajorBeatSeconds = 60f / 150f,
                RevealBeats = 4, WalkBeats = 7, WalkCeiling = .78f, HoverHeight = 0.6f,
                MinorShake = 0.19f, PairShake = 0.43f, SlamShake = 0.72f,
                Rise = 0.85f, CurlDegrees = 72f, RippleRadius = 2.2f, RippleKick = 14f,
            },
            Heartbeat = new CoreBeatSettings
            {
                BeatsPerOrbit = 5, Expansion = 0.18f, RippleRadius = 2.2f, RippleKick = 8f, ScarLife = 1.15f,
            },
            Breakup = new BreakupSettings
            {
                LinkDelay = .065f, FallSeconds = 1.24f, Gravity = 9.5f, TravelDrag = .332f, Spread = 2.4f, Spin = 5.4f,
                FinalScale = .25f, ScarLife = .72f, MajorScarLife = 1.65f,
                Blasts = 8, BurstInterval = .125f, BurstSeconds = .42f, BurstRadius = .54f, BurstSpread = 1.12f,
                BurstShake = .13f,
            },
            Rewards = new RewardSettings
            {
                MinorTwoChance = .3f, MinorThreeChance = .1f,
                FlightSeconds = 1.5f, Spread = 2.1f, Lift = 2.6f, Descent = .25f, ExtraLife = 3.5f,
                TrailSpacing = .05f, TrailLife = .68f, TrailScale = .82f, TrailSpeed = 1.45f, TrailDegrees = 14f,
            },
            Weight = new BossWeight
            {
                SettleSeconds = 0.65f,
                Spread = 1.4f,
                Sag = 0.38f,
                Pull = 0.4f,
                Armor = 1.6f,
                Modules = 3.2f,
                Arms = 0.48f,
                MinSpacingFraction = 0.1f,
                Pulse = 1.65f,
                RamKick = 4.8f,
                RamHalfWidth = 4.2f,
                RamBand = 1.65f,
            },
            Routes = new RouteSettings
            {
                FirstMove = 1.6f, Warning = 0.95f, Rest = 1f, Retreat = 1.45f,
                Dive = 5.6f, DashSeconds = 0.58f, HuntSeconds = 3.1f, TrackingSpeed = 3.2f, SafeStrip = 2.4f,
            },
            Specials = new SpecialSettings
            {
                FirstMove = 1f, Recovery = 2.6f, Warning = 1.15f, SweepTime = 2.7f,
                BeamRadius = 0.15f, TentacleRadius = 0.19f, GateWidth = 1.95f, WaveDelay = 0.94f,
                WebRadius = 2.15f, WebDepth = -0.78f, WebTwistDegrees = 90f, WebFadeCells = 3f,
                WebTint = new float3(0.56f, 0.49f, 1.65f), WebSpeed = 0.42f, WebSeconds = 3.6f,
                BurstInterval = 0.21f, BurstCount = 9, Shots = 16, SpinDegrees = 9f,
                ShotWarning = 0.48f, Release = 0.32f,
                Patterns = new PatternSettings
                {
                    Chain = true, PivotDistance = 2.8f,
                    RingReach = 6.5f, GapDegrees = 62f, JawHeight = 3.2f,
                    MineRadius = 1.1f, MineDelay = 0.75f, MineHold = 0.43f,
                    MineKick = 13f, GlitchSeconds = 0.68f,
                    WarpStrength = 1.1f, WarpSpread = 2.5f,
                    RotorRadius = 3.7f, RotorHub = 0.95f, RotorDegrees = 165f,
                },
            },
            Arms = new ArmSettings
            {
                FirstMove = 1.2f,
                Recovery = 0.85f,
                Retract = 0.55f,
                RepeatWeight = 0.18f,
                LaneOffset = 1.85f,
                PinLength = 3.5f,
                Guard = new ArmAction
                {
                    Weight = 1f, Warning = 0.6f, Hold = 1.5f, Radius = 0.62f,
                    PullRadius = 2.2f, PullStrength = 0.78f, Impact = 1.5f,
                },
                Pin = new ArmAction
                {
                    Weight = 1.1f, Warning = 1.15f, Hold = 1.65f, Radius = 0.28f,
                    PullRadius = 1.65f, PullStrength = 0.85f, Impact = 2.5f,
                },
                Strike = new ArmAction
                {
                    Weight = 1.4f, Warning = 1.15f, Hold = 0.28f, Radius = 0.72f,
                    PullRadius = 2.5f, PullStrength = 0.56f, Impact = 8f,
                },
            },
            Swarm = new SwarmSettings
            {
                PairChance = 0.5f, FirstBeat = 2.4f, Period = 6f, EchoDelay = 0.65f, Count = 5, Limit = 12,
                Radius = 0.155f, Lifespan = 7.8f, Speed = 2.55f, Acceleration = 9f, PopTrauma = .04f, Score = 50,
                HealthChance = .03f,
                Sight = 1.85f, Spacing = 0.6f, Separation = 2.4f, Alignment = 0.45f, Cohesion = 0.65f,
            },
            Core = new BossModule(120, 32, new int2(5, 6), new float2(3.2f, 3.8f), new float2(4.5f, 5.2f), 1.08f, new float3(2f, 0.16f, 0.65f))
            {
                Curl = 0.95f,
            },
            Projector = new BossModule(40, 21, 4, new float2(2.6f, 3f), new float2(5.3f, 6f), new float2(1.15f, 1.06f), new float3(0.86f, 0.36f, 2f))
            {
                Neck = 0.25f, Flare = 0.36f, Curl = -0.76f, Bend = 0.18f,
            },
            Drive = new BossModule(35, 20, 2, new float2(2.2f, 2.7f), new float2(1.1f, 1.4f), new float2(1.26f, 1f), new float3(2f, 0.76f, 0.16f))
            {
                Neck = 0.21f, Flare = -0.42f, Bend = 0.59f,
            },
            Brood = new BossModule(48, 23, new int2(3, 5), new float2(2.3f, 2.8f), new float2(4.3f, 5.3f), new float2(1.13f, 1.08f), new float3(0.47f, 2f, 0.2f))
            {
                Neck = 0.26f, Flare = 0.12f, Curl = 0.54f,
            },
            Fan = new BossModule(45, 22, 3, new float2(2.2f, 2.5f), new float2(5.5f, 6.2f), new float2(1.06f, 1.1f), new float3(0.12f, 1.5f, 2f))
            {
                Neck = 0.22f, Flare = 0.4f, Bend = 0.18f,
            },
            Spiral = new BossModule(53, 23, new int2(5, 7), new float2(2.9f, 3.3f), new float2(5.2f, 5.8f), 1.1f, new float3(0.12f, 1.5f, 2f))
            {
                Neck = 0.21f, Flare = 0.16f, Curl = 1.3f,
            },
            Aimed = new BossModule(38, 21, 2, new float2(1.4f, 1.8f), new float2(0.8f, 1f), new float2(1.28f, 0.91f), new float3(0.12f, 1.5f, 2f))
            {
                Neck = 0.18f, Flare = -0.3f, Bend = -0.18f,
            },
        };

        private class Baker : Baker<EnemySpawnerAuthoring>
        {
            public override void Bake(EnemySpawnerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                var spawner = new EnemySpawner
                {
                    Interval = authoring.interval,
                    Timer = authoring.interval,
                    Random = Unity.Mathematics.Random.CreateFromIndex(authoring.seed),
                    EnemiesPerRound = Mathf.Max(1, authoring.enemiesPerRound),
                    RoundBreak = authoring.roundBreak,
                    IntervalScalePerRound = authoring.intervalScalePerRound,
                    MinInterval = authoring.minInterval,
                    EnemiesPerRoundGrowth = authoring.enemiesPerRoundGrowth,
                    MaxEnemiesPerRound = Mathf.Max(authoring.enemiesPerRound, authoring.maxEnemiesPerRound),
                    Phase = SpawnerPhase.Spawning,
                    MaxMultiplier = authoring.maxSpawnMultiplier,
                };

                BakePrefabs(entity, authoring.enemyPrefabs, ref spawner);
                // The first round starts at the starting gun: 1x, nothing to roll.
                SpawnerRounds.BeginRound(ref spawner, 1f);
                AddComponent(entity, spawner);
                AddComponent(entity, authoring.stages);
                AddComponent(entity, authoring.boss);
                AddComponent(entity, authoring.plating);
                var stroke = new ScarOutline(new[] { new Vector4(-.5f, 0f, .5f, 0f) }, Color.white);
                AddComponent(entity, new BossTrail { Stroke = stroke.BakeShape(this) });
                AddComponent(entity, new BossLook { Material = authoring.bossMaterial });
                AddComponent(entity, new InitialEnemySpawner { Value = spawner });
                AddComponent(entity, new EnemyEntry
                {
                    SideChance = authoring.sideChance,
                    SideChancePerRound = authoring.sideChancePerRound,
                    MaxSideChance = authoring.maxSideChance,
                    SideHeight = math.clamp((float2)authoring.sideHeight, -1f, 1f),
                    SideAngleRadians = math.radians(math.clamp((float2)authoring.sideAngleDegrees, 0f, 80f)),
                });
            }

            // Each roster keeps duplicate entries as weights and uses one random draw per enemy.
            private void BakePrefabs(Entity entity, GameObject[] enemies, ref EnemySpawner spawner)
            {
                var prefabs = AddBuffer<EnemyPrefabElement>(entity);
                foreach (var prefab in enemies)
                {
                    if (prefab == null)
                    {
                        continue;
                    }

                    var slot = new EnemyPrefabElement { Prefab = GetEntity(prefab, TransformUsageFlags.Dynamic) };
                    var enemy = GetComponent<EnemyAuthoring>(prefab);
                    var role = enemy != null ? enemy.Role : EnemyRole.Scout;
                    if (role == EnemyRole.Gunship)
                    {
                        prefabs.Add(slot);
                        spawner.GunshipSlots++;
                    }
                    else if (role == EnemyRole.Turret)
                    {
                        prefabs.Insert(prefabs.Length - spawner.GunshipSlots, slot);
                        spawner.TurretSlots++;
                    }
                    else
                    {
                        prefabs.Insert(prefabs.Length - spawner.GunshipSlots - spawner.TurretSlots, slot);
                    }
                }
            }
        }
    }
}
