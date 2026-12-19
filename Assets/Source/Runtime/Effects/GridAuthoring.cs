using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace LunarDeploy.Effects
{
    /// <summary>
    /// The background grid: covers the playfield plus a margin, with one spare row for the scroll.
    /// Every look-and-feel number lives here, so the grid is tuned in the Inspector (live, with the
    /// subscene open in play mode).
    /// </summary>
    public class GridAuthoring : MonoBehaviour
    {
        [Header("Mesh")]
        [SerializeField] private Material material;
        [SerializeField] private Vector2 halfExtents = new(5.5f, 9f);
        [SerializeField, Min(0.1f)] private float spacing = 0.5f;
        [SerializeField] private float scrollSpeed = 0.6f;

        [Tooltip("Extra line brightness per unit a point is pushed; Bloom turns it into glow.")]
        [SerializeField, Min(0f)] private float glowPerUnit = 6f;

        [Header("Springs")]
        [Tooltip("Pull toward the neighbours: higher spreads a push further as a wave.")]
        [SerializeField, Min(0f)] private float stiffness = 60f;

        [Tooltip("Pull back toward rest: higher settles faster.")]
        [SerializeField, Min(0f)] private float anchor = 4f;

        [Tooltip("Velocity lost per second: higher kills ripples sooner.")]
        [SerializeField, Min(0f)] private float damping = 2.5f;

        [Header("Explosions (scaled by each explosion's trauma)")]
        [SerializeField, Min(0f)] private float explosionRadius = 1.5f;
        [SerializeField, Min(0f)] private float explosionRadiusPerTrauma = 5f;
        [SerializeField, Min(0f)] private float explosionKickPerTrauma = 40f;

        [Header("Bullets")]
        [Tooltip("Each bullet nudges the four grid points around it, per second. Every bullet counts, so keep it small.")]
        [SerializeField, Min(0f)] private float bulletStrength = 4f;

        [Tooltip("Player bullets push harder by this factor per weapon level (1 = no growth), so each power-up warps the grid more.")]
        [SerializeField, Min(1f)] private float playerBulletGrowthPerLevel = 1.5f;

        [Header("Death scars (enemy outlines drawn into the grid)")]
        [SerializeField] private Material scarSurfaceMaterial;
        [SerializeField] private Material scarPaintMaterial;

        [Tooltip("Scar map resolution: texels per grid square, a side.")]
        [SerializeField, Range(4, 32)] private int scarTexelsPerSquare = 16;

        [SerializeField, Min(0.1f)] private float scarFadeSeconds = 4f;
        [SerializeField, Min(0.5f)] private float scarLineTexels = 1.5f;

        [Header("Ship wake")]
        [SerializeField, Min(0f)] private float wakeRadius = 1.4f;
        [SerializeField, Min(0f)] private float wakeStrength = 12f;

        [Header("Behind the start menu")]
        [Tooltip("Scroll speed while the menu is up: the ship cruising fast over the grid.")]
        [SerializeField, Min(0f)] private float cruiseScrollSpeed = 8f;

        [Tooltip("The ship's wake behind the menu, as a share of the push the top gun's shots give the grid.")]
        [SerializeField, Range(0f, 1f)] private float cruiseWakeStrength = 0.35f;

        [Tooltip("Seconds after the round starts for the scroll to ease to its gameplay speed and the ship's cruise wake to fade.")]
        [SerializeField, Min(0.01f)] private float settleSeconds = 1.5f;

        [Tooltip("Seconds after QUIT TO MENU for the scroll to gather its menu speed again and the wake to grow back.")]
        [SerializeField, Min(0.01f)] private float riseSeconds = 4f;

        private class Baker : Baker<GridAuthoring>
        {
            public override void Bake(GridAuthoring authoring)
            {
                if (authoring.material == null)
                {
                    return;
                }

                var columns = Mathf.CeilToInt(authoring.halfExtents.x * 2f / authoring.spacing) + 1;
                var rows = Mathf.CeilToInt(authoring.halfExtents.y * 2f / authoring.spacing) + 2;
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new Grid
                {
                    Columns = columns,
                    Rows = rows,
                    Spacing = authoring.spacing,
                    Origin = -new float2(authoring.halfExtents.x, authoring.halfExtents.y),
                    ScrollSpeed = authoring.scrollSpeed,
                    Stiffness = authoring.stiffness,
                    Anchor = authoring.anchor,
                    Damping = authoring.damping,
                    ExplosionRadius = authoring.explosionRadius,
                    ExplosionRadiusPerTrauma = authoring.explosionRadiusPerTrauma,
                    ExplosionKickPerTrauma = authoring.explosionKickPerTrauma,
                    WakeRadius = authoring.wakeRadius,
                    WakeStrength = authoring.wakeStrength,
                    GlowPerUnit = authoring.glowPerUnit,
                    BulletStrength = authoring.bulletStrength,
                    PlayerBulletGrowth = authoring.playerBulletGrowthPerLevel,
                });
                AddComponent(entity, new GridCruise
                {
                    ScrollSpeed = authoring.cruiseScrollSpeed,
                    WakeStrength = authoring.cruiseWakeStrength,
                    SettleSeconds = authoring.settleSeconds,
                    RiseSeconds = authoring.riseSeconds,
                    Blend = 1f,
                });
                AddComponent<GridWakeClock>(entity);
                AddBuffer<GridWake>(entity);
                AddComponent(entity, new GridMaterial { Value = authoring.material });
                if (authoring.scarSurfaceMaterial != null && authoring.scarPaintMaterial != null)
                {
                    AddComponent(entity, new GridScarSettings
                    {
                        Surface = authoring.scarSurfaceMaterial,
                        Paint = authoring.scarPaintMaterial,
                        TexelsPerSquare = authoring.scarTexelsPerSquare,
                        FadeSeconds = authoring.scarFadeSeconds,
                        LineTexels = authoring.scarLineTexels,
                    });
                }
                AddBuffer<GridDisplacement>(entity).Resize(columns * rows, Unity.Collections.NativeArrayOptions.ClearMemory);
                AddBuffer<GridVelocity>(entity).Resize(columns * rows, Unity.Collections.NativeArrayOptions.ClearMemory);
            }
        }
    }
}
