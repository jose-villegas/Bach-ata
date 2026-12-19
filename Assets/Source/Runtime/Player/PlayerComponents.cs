using Unity.Entities;

namespace LunarDeploy.Player
{
    public struct PlayerTag : IComponentData
    {
    }

    public struct PlayerMovement : IComponentData
    {
        public float Speed;
        public float FocusSpeed;

        /// <summary>Half the plane's size, kept inside the playfield edge.</summary>
        public float BoundsMargin;

        /// <summary>Bank at full sideways speed: roll around the ship's own axis, radians.</summary>
        public float LeanRoll;

        /// <summary>Nose turn toward the move at full sideways speed, radians.</summary>
        public float LeanTilt;

        /// <summary>How fast the lean follows the input (exponential, per second).</summary>
        public float LeanSharpness;

        /// <summary>Current lean, -1 (full left) to 1 (full right).</summary>
        public float Lean;
    }

    /// <summary>While <see cref="Remaining"/> is above zero, nothing hurts the player.</summary>
    public struct Invulnerability : IComponentData
    {
        public float Remaining;
        public float OnHit;
        public float OnRespawn;

        /// <summary>The ship flashes on and off at this period (seconds) while invulnerable.</summary>
        public float BlinkInterval;
    }

    public struct PlayerSpawn : IComponentData
    {
        public Unity.Mathematics.float3 Position;
    }

    /// <summary>
    /// How the ship flies itself behind the start menu (<see cref="Cruising"/>): before the round it
    /// chases a point sweeping <see cref="Reach"/> around <see cref="Centre"/>, and once the round
    /// starts it flies back to its spawn at <see cref="ReturnSpeed"/>. After a quit to the menu its
    /// speed warms up from nothing over <see cref="WarmupSeconds"/>.
    /// </summary>
    public struct ShipCruise : IComponentData
    {
        public float Speed;
        public float ReturnSpeed;
        public Unity.Mathematics.float2 Centre;
        public Unity.Mathematics.float2 Reach;

        /// <summary>Seconds for one sweep side to side, and one up and down; unequal, so the path never repeats exactly.</summary>
        public Unity.Mathematics.float2 Periods;

        public float Clock;
        public float WarmupSeconds;

        /// <summary>1 at full cruising speed; a quit drops it to 0 and it climbs back over <see cref="WarmupSeconds"/>.</summary>
        public float Warmup;
    }

    /// <summary>
    /// On while the ship flies itself (<see cref="ShipCruise"/>): the player's input neither moves it
    /// nor fires. Baked on; turned off once the ship is back at its spawn, and on again by a quit to the menu.
    /// </summary>
    public struct Cruising : IComponentData, IEnableableComponent
    {
    }
}
