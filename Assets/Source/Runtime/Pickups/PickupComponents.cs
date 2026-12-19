using Unity.Entities;

namespace LunarDeploy.Pickups
{
    public enum PickupKind : byte
    {
        /// <summary>Heals the player by <see cref="Pickup.Amount"/>, up to full health.</summary>
        Health,

        /// <summary>Raises the player's weapon level by one.</summary>
        Power,

        /// <summary>Adds a level to the player's shield, up to its most.</summary>
        Shield,
    }

    /// <summary>
    /// A falling pickup: collected on touching the player, gone after <see cref="Life"/> seconds,
    /// flashing for the last <see cref="BlinkFrom"/> seconds.
    /// </summary>
    public struct Pickup : IComponentData
    {
        public PickupKind Kind;
        public int Amount;
        public float Life;
        public float BlinkFrom;
        public float BlinkInterval;
    }

    /// <summary>What an enemy may leave behind when killed (not when it flies off): at most one pickup.</summary>
    public struct Drop : IComponentData
    {
        public Entity HealthPrefab;
        public float HealthChance;
        public Entity PowerPrefab;
        public float PowerChance;
        public Entity ShieldPrefab;
        public float ShieldChance;
    }
}
