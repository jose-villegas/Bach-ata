using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Effects
{
    /// <summary>
    /// Makes an enemy or the player burst into sparks and shake the screen when it dies, spark when hit,
    /// and shed a trail of the same sparks while it moves. On the player, it also tunes the
    /// board-clearing wave and its neon ring.
    /// </summary>
    public class ExplosionAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject sparkPrefab;
        [SerializeField, Min(1)] private int sparkCount = 24;
        [SerializeField] private float sparkSpeed = 7f;
        [SerializeField, Range(0f, 1f)] private float trauma = 0.2f;

        [Header("Hit (not a kill)")]
        [SerializeField, Min(0)] private int hitSparkCount = 5;
        [SerializeField] private float hitSparkSpeed = 4f;
        [SerializeField, Range(0f, 1f)] private float hitTrauma;

        [Header("Trail (sparks shed while moving)")]
        [Tooltip("Units travelled per spark: smaller is a denser trail. 0 turns the trail off.")]
        [SerializeField, Min(0f)] private float trailSpacing = 0.15f;

        [SerializeField, Min(0f)] private float trailSpeed = 3f;
        [SerializeField, Min(0.01f)] private float trailLife = 0.6f;

        [Tooltip("Fraction of the spark prefab's size.")]
        [SerializeField, Range(0f, 1f)] private float trailScale = 0.5f;

        [SerializeField, Range(0f, 90f)] private float trailSpreadDegrees = 20f;

        [Tooltip("A steady climb added to the real movement, units per second, so the trail flows even while hovering.")]
        [SerializeField, Min(0f)] private float trailCruise;

        [Tooltip("Extra sparks per unit/s the velocity changes in a step: starting, turning and stopping throw a puff.")]
        [SerializeField, Min(0f)] private float trailKick;

        [Tooltip("Where sparks leave, in local space: the ship's exhaust rather than its centre.")]
        [SerializeField] private Vector2 trailOffset;

        [Tooltip("Seconds of sustained movement for the trail to build to full; 0 = always full.")]
        [SerializeField, Min(0f)] private float trailRampSeconds;

        [Tooltip("Speed plus velocity change (units/s) that counts as full stress.")]
        [SerializeField, Min(0.1f)] private float trailFullStressSpeed = 8f;

        [Header("Shockwave (player: clears the board; speed 0 = none)")]
        [SerializeField, Min(0f)] private float shockwaveSpeed;
        [SerializeField, Min(0f)] private float shockwaveMaxRadius = 24f;

        [Tooltip("Grid points within this distance of the ring are pushed outward.")]
        [SerializeField, Min(0.01f)] private float shockwaveGridBand = 1.5f;

        [SerializeField, Min(0f)] private float shockwaveGridKick = 60f;
        [SerializeField, Min(0.01f)] private float shockwaveRingThickness = 0.12f;
        [SerializeField] private Material shockwaveRingMaterial;

        [Tooltip("Scars of enemies the ring destroys last this many times as long as a normal kill's.")]
        [SerializeField, Min(1f)] private float shockwaveScarLife = 1.5f;

        [Tooltip("Enemies the ring destroys burst with this fraction of their sparks: a full board dies at once.")]
        [SerializeField, Range(0.05f, 1f)] private float shockwaveSparkScale = 0.5f;

        [Header("Death scar (enemies: the outline left on the grid)")]
        [Tooltip("The sprite's vertex-to-vertex lines (x1, y1, x2, y2) in its quad's local space, -0.5..0.5. Empty = no scar.")]
        [SerializeField] private Vector4[] scarSegments = new Vector4[0];

        [SerializeField, ColorUsage(false, true)] private Color scarColor = Color.white;

        private class Baker : Baker<ExplosionAuthoring>
        {
            public override void Bake(ExplosionAuthoring authoring)
            {
                if (authoring.sparkPrefab == null)
                {
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Explosion
                {
                    SparkPrefab = GetEntity(authoring.sparkPrefab, TransformUsageFlags.Dynamic),
                    SparkCount = authoring.sparkCount,
                    SparkSpeed = authoring.sparkSpeed,
                    Trauma = authoring.trauma,
                    HitSparkCount = authoring.hitSparkCount,
                    HitSparkSpeed = authoring.hitSparkSpeed,
                    HitTrauma = authoring.hitTrauma,
                });

                new ScarOutline(authoring.scarSegments, authoring.scarColor).Bake(this, entity);

                if (authoring.shockwaveSpeed > 0f)
                {
                    AddComponent(entity, new ShockwaveSettings
                    {
                        Speed = authoring.shockwaveSpeed,
                        MaxRadius = authoring.shockwaveMaxRadius,
                        GridBand = authoring.shockwaveGridBand,
                        GridKick = authoring.shockwaveGridKick,
                        RingThickness = authoring.shockwaveRingThickness,
                        RingMaterial = authoring.shockwaveRingMaterial,
                        ScarLife = authoring.shockwaveScarLife,
                        SparkScale = authoring.shockwaveSparkScale,
                    });
                }

                if (authoring.trailSpacing > 0f)
                {
                    AddComponent(entity, new Trail
                    {
                        Spacing = authoring.trailSpacing,
                        Speed = authoring.trailSpeed,
                        Life = authoring.trailLife,
                        Scale = authoring.trailScale,
                        SpreadRadians = math.radians(authoring.trailSpreadDegrees),
                        Cruise = authoring.trailCruise,
                        Kick = authoring.trailKick,
                        Offset = authoring.trailOffset,
                        RampSeconds = authoring.trailRampSeconds,
                        FullStressSpeed = authoring.trailFullStressSpeed,
                    });
                }
            }
        }
    }
}
