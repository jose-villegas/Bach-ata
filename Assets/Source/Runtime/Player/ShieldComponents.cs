using BachAta.Effects;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Player
{
    /// <summary>
    /// The player's shield: one pool of <see cref="Points"/>. Each shield pickup adds
    /// <see cref="PerLevel"/> to it and raises its <see cref="Level"/>, up to <see cref="Levels"/>;
    /// the level only sets the most the pool can hold, <c>Level × PerLevel</c>, what it would hold
    /// had it lost none. While it holds any, it takes what reaches inside <see cref="Radius"/> before
    /// the ship does: an enemy bullet costs a point, an enemy body as many as the two hold in common
    /// (<see cref="ShieldMath.Exchange"/>). Run dry, it is gone, level and all, and leaves its outline
    /// on the grid again and again, each bigger than the last (ShieldBreakSystem).
    /// </summary>
    public struct Shield : IComponentData
    {
        /// <summary>A <see cref="LastHitAt"/> long before any round's start: never hit.</summary>
        public const float Never = -1e6f;

        public int Points;

        /// <summary>Pickups taken since it was last empty, up to <see cref="Levels"/>: its thickness, and with <see cref="PerLevel"/> the most it holds.</summary>
        public int Level;

        public int PerLevel;
        public int Levels;
        public float Radius;

        /// <summary>The width of the quad its outline (and the outline's scar) is drawn on, in units.</summary>
        public float Size;

        /// <summary>The fewest seconds between two of its scars on the grid.</summary>
        public float ScarInterval;

        /// <summary>Round time (<c>GameState.ElapsedSeconds</c>) of its last hit.</summary>
        public float LastHitAt;

        /// <summary>Round time before which a hit leaves no scar.</summary>
        public float NextScarAt;

        /// <summary>How many outlines it leaves when it runs dry.</summary>
        public int BreakScars;

        /// <summary>Seconds between those outlines.</summary>
        public float BreakInterval;

        /// <summary>How much bigger each of those outlines is than the one before.</summary>
        public float BreakGrowth;

        /// <summary>Round time it last ran dry.</summary>
        public float BrokeAt;

        /// <summary>Where the ship was when it ran dry, and how it was turned: where its outlines go.</summary>
        public float2 BrokeWhere;

        public quaternion BrokeRotation;

        /// <summary>Its outlines from running dry still to leave.</summary>
        public int BreakScarsLeft;

        /// <summary>Hits cost it nothing (the cheat menu's no damage).</summary>
        internal bool Kept;
    }

    /// <summary>The outline a hit on the shield leaves on the grid, in the shield quad's space.</summary>
    public struct ShieldScar : IComponentData
    {
        public BlobAssetReference<ScarShape> Shape;
        public float4 Color;
    }

    /// <summary>The material the shield's outline is drawn with (ShieldRenderSystem).</summary>
    public struct ShieldLook : IComponentData
    {
        public UnityObjectRef<Material> Material;
    }
}
