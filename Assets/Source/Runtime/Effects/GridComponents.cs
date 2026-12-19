using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace LunarDeploy.Effects
{
    /// <summary>
    /// The background spring-mass grid (Geometry Wars style). Points sit at
    /// <see cref="Rest"/> positions; the buffers hold how far each is pushed and how fast it moves.
    /// </summary>
    public struct Grid : IComponentData
    {
        public int Columns;
        public int Rows;
        public float Spacing;
        public float2 Origin;

        /// <summary>Scroll offset in [0, Spacing): the grid drifts down, 1942-style.</summary>
        public float Scroll;

        /// <summary>
        /// Scroll wraps so far, mod <see cref="Rows"/>. On a wrap every point takes the state of the
        /// row above, so its mesh-space row is its index plus this: what's drawn in mesh space
        /// (death scars) stays on the same patch of grid.
        /// </summary>
        public int Wraps;
        public float ScrollSpeed;

        /// <summary>Pull toward the neighbours' displacement: how far a push spreads as a wave.</summary>
        public float Stiffness;

        /// <summary>Pull back toward rest: how fast the grid settles.</summary>
        public float Anchor;

        /// <summary>Velocity lost per second (exponential).</summary>
        public float Damping;

        /// <summary>An explosion pushes within ExplosionRadius + ExplosionRadiusPerTrauma × its trauma.</summary>
        public float ExplosionRadius;
        public float ExplosionRadiusPerTrauma;

        /// <summary>Kick at an explosion's centre, per unit of trauma.</summary>
        public float ExplosionKickPerTrauma;

        public float WakeRadius;

        /// <summary>The ship's wake push, per second.</summary>
        public float WakeStrength;

        /// <summary>Extra line brightness per unit of displacement.</summary>
        public float GlowPerUnit;

        /// <summary>Each bullet pushes the four points around it away, per second.</summary>
        public float BulletStrength;

        /// <summary>Player bullets push BulletStrength × this per weapon level, so each power-up warps the grid visibly more.</summary>
        public float PlayerBulletGrowth;

        public int Count => Columns * Rows;

        public float2 Rest(int index)
        {
            return Origin + new float2(index % Columns, index / Columns) * Spacing;
        }

        /// <summary>A world position in grid units (column, row), accounting for the scroll.</summary>
        public float2 ToGrid(float2 world)
        {
            return (world + new float2(0f, Scroll) - Origin) / Spacing;
        }
    }

    /// <summary>How far one grid point is pushed from rest.</summary>
    [InternalBufferCapacity(0)]
    public struct GridDisplacement : IBufferElementData
    {
        public float2 Value;
    }

    /// <summary>How fast one grid point moves. Separate from displacement so spring forces read one buffer and write the other.</summary>
    [InternalBufferCapacity(0)]
    public struct GridVelocity : IBufferElementData
    {
        public float2 Value;
    }

    /// <summary>
    /// The death scars' map and look: a render texture in the grid's mesh space,
    /// <see cref="TexelsPerSquare"/> texels a square, faded over <see cref="FadeSeconds"/>.
    /// </summary>
    public struct GridScarSettings : IComponentData
    {
        public UnityObjectRef<Material> Surface;
        public UnityObjectRef<Material> Paint;
        public int TexelsPerSquare;
        public float FadeSeconds;
        public float LineTexels;

        /// <summary>Whether any scar is still alive: when not, the map's fade and the grid's scar surface are skipped.</summary>
        public bool Visible;
    }

    /// <summary>The grid lines' material, drawn by <see cref="GridRenderSystem"/>.</summary>
    public struct GridMaterial : IComponentData
    {
        public UnityObjectRef<Material> Value;
    }

    /// <summary>
    /// A place the grid is held out of shape, in world space (the grid scrolls over it). Every hole
    /// adds its <see cref="GridSystem.Hold"/>; whoever creates them keeps them apart, so two never overlap.
    /// </summary>
    public struct GridHole : IComponentData
    {
        public float2 Position;

        /// <summary>How far out it reaches; past it the grid is flat, and it blends in smoothly.</summary>
        public float Radius;

        /// <summary>
        /// Below 0 a hole (near -1 the middle falls almost to a point), above 0 a bulge, 0 nothing;
        /// lines never cross between <see cref="GridSystem.MinHoldStrength"/> and <see cref="GridSystem.MaxHoldStrength"/>.
        /// </summary>
        public float Strength;

        /// <summary>Radians the middle is turned by, fading to none at the radius: lines swirl into it.</summary>
        public float Twist;
    }

    /// <summary>
    /// The grid behind the start menu: it rushes by at <see cref="ScrollSpeed"/> with the ship's
    /// <see cref="GridWake"/> streaming behind it, and once the round starts it eases to the
    /// <see cref="Grid"/>'s own speed over <see cref="SettleSeconds"/> as the wake fades out.
    /// </summary>
    public struct GridCruise : IComponentData
    {
        /// <summary>
        /// A settled grid stops reading the phase; a quit lifts its blend to at least this, so it reads
        /// it again and rises.
        /// </summary>
        public const float Waking = 1e-4f;

        public float ScrollSpeed;

        /// <summary>The wake's push, as a share of what the top gun's shots give the grid.</summary>
        public float WakeStrength;
        public float SettleSeconds;

        /// <summary>Seconds for the grid to gather its menu speed again when the player quits to the menu.</summary>
        public float RiseSeconds;

        /// <summary>1 while the menu is up, falling to 0 as the grid settles and rising back on a quit.</summary>
        public float Blend;

        /// <summary>How far the grid is from its gameplay self, eased so it neither lurches off nor lands with a jolt.</summary>
        public readonly float Weight => math.smoothstep(0f, 1f, Blend);
    }

    /// <summary>
    /// A point of the ship's wake while it cruises: the max-level gun's volley fired backward with no
    /// shots, each point streaming away and pushing the grid as a bullet would.
    /// </summary>
    public struct GridWake : IBufferElementData
    {
        public float2 Position;
        public float2 Velocity;
    }

    /// <summary>Counts down to the cruise wake's next volley.</summary>
    public struct GridWakeClock : IComponentData
    {
        public float Timer;
    }
}
