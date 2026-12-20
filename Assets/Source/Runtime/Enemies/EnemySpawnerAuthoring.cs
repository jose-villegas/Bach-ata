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
