using Unity.Entities;

namespace BachAta.Weapons
{
    /// <summary>The player's gun: a fan of <see cref="Count"/> bullets straight up while Fire is held.</summary>
    public struct Weapon : IComponentData
    {
        public Entity BulletPrefab;
        public float Interval;
        public float Timer;
        public float BulletSpeed;
        public int Count;
        public float SpreadRadians;
        public float MuzzleOffset;
    }

    /// <summary>
    /// The player's weapon level: power pickups raise <see cref="Level"/>, a lost life lowers it.
    /// <see cref="Applied"/> is the level whose stats are in the <see cref="Weapon"/> now.
    /// </summary>
    public struct WeaponLevel : IComponentData
    {
        public int Level;
        public int Applied;
    }

    /// <summary>One level of the player's gun; index 0 is the starting gun.</summary>
    public struct WeaponLevelStats : IBufferElementData
    {
        public int Count;
        public float SpreadRadians;
        public float Interval;
    }

    /// <summary>An enemy gun: fires a volley in <see cref="Pattern"/> every <see cref="Interval"/> seconds while on screen.</summary>
    public struct Emitter : IComponentData
    {
        public Entity BulletPrefab;
        public EmitterPattern Pattern;
        public int Count;
        public float Interval;
        public float Timer;
        public float BulletSpeed;
        public float SpreadRadians;
        public float SpinRadians;
        public float VolleyAngle;

        /// <summary>Seconds since the last volley; drives the enemy's fire pulse.</summary>
        public float SinceFired;
    }
}
