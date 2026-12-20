using BachAta.Bosses;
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

        [Header("Boss practice")]
        [SerializeField] private BossSettings boss = DefaultBoss;

        internal static BossSettings DefaultBoss => new()
        {
            FirstSeed = 19,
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
            Core = new BossModule(120, 32, 6, new float2(1.9f, 2.2f), new float2(1.1f, 1.25f), 1f, new float3(2f, 0.16f, 0.65f)),
            Projector = new BossModule(32, 21, 4, new float2(1, 1.3f), new float2(0.8f, 1), new float2(0.83f, 1), new float3(1f, 0.36f, 2f)),
            Drive = new BossModule(28, 20, 4, new float2(6.5f, 8), new float2(6.7f, 8.7f), new float2(1, 0.8f), new float3(2f, 1f, 0.16f)),
            Fan = new BossModule(36, 22, 3, new float2(0.6f, 0.9f), new float2(0.9f, 1.2f), new float2(1, 0.85f), new float3(0.12f, 1.5f, 2f)),
            Spiral = new BossModule(42, 23, new int2(7, 9), new float2(0.8f, 1.1f), new float2(0.7f, 1), 1f, new float3(0.12f, 1.5f, 2f)),
            Aimed = new BossModule(30, 21, 2, new float2(0.8f, 1.2f), new float2(1, 1.3f), new float2(0.64f, 1), new float3(0.12f, 1.5f, 2f)),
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
                AddComponent(entity, authoring.boss);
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
