using BachAta.Effects;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Combat
{
    public struct CircleCollider : IComponentData
    {
        public float Radius;
    }

    public struct Health : IComponentData
    {
        public int Value;
        public int Max;
    }

    /// <summary>Damage dealt to whatever this entity touches: bullets, and enemy bodies ramming the player.</summary>
    public struct ContactDamage : IComponentData
    {
        public int Value;
    }

    /// <summary>
    /// A part of a bigger body (a worm's link): hits on it damage the owner's <see cref="Health"/>,
    /// and the owner's death is its own system's to play out, not the collision's.
    /// </summary>
    public struct HealthOwner : IComponentData
    {
        public Entity Value;
    }

    public struct ScoreValue : IComponentData
    {
        public int Value;
        internal PopupKind Popup;
    }

    /// <summary>
    /// Enabled = destroy at the end of this step. Systems mark instead of destroying, so an entity
    /// that is both hit and culled in one step is destroyed exactly once, in one batch.
    /// </summary>
    public struct Dead : IComponentData, IEnableableComponent
    {
    }

    public struct EnemyTag : IComponentData
    {
    }

    public struct PlayerBulletTag : IComponentData
    {
    }

    public struct EnemyBulletTag : IComponentData
    {
    }

    public enum HitKind : byte
    {
        Normal,

        /// <summary>An enemy bullet that reached the player's shield (the target is the player).</summary>
        ShieldBullet,

        /// <summary>An enemy body that touched the player's shield (the target is the enemy).</summary>
        ShieldRam,
    }

    /// <summary>A pending damage event, applied single-threaded after the parallel collision passes.</summary>
    public struct Hit
    {
        public Entity Target;
        public int Damage;
        public HitKind Kind;

        /// <summary>Where it landed: the bullet, or the rammed body.</summary>
        public float2 Position;
    }
}
