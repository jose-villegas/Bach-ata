using Unity.Entities;
using UnityEngine;

namespace LunarDeploy.Pickups
{
    /// <summary>On an enemy prefab: the chance that a kill leaves a health, a power or a shield pickup.</summary>
    public class DropAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject healthPickup;
        [SerializeField, Range(0f, 1f)] private float healthChance = 0.08f;
        [SerializeField] private GameObject powerPickup;

        [Tooltip("Rolled after health: capped so the two chances never add past 1.")]
        [SerializeField, Range(0f, 1f)] private float powerChance = 0.08f;

        [SerializeField] private GameObject shieldPickup;

        [Tooltip("Rolled after power: capped so the three chances never add past 1.")]
        [SerializeField, Range(0f, 1f)] private float shieldChance = 0.04f;

        private class Baker : Baker<DropAuthoring>
        {
            public override void Bake(DropAuthoring authoring)
            {
                var healthChance = authoring.healthPickup != null ? authoring.healthChance : 0f;
                var powerChance = authoring.powerPickup != null ? Mathf.Min(authoring.powerChance, 1f - healthChance) : 0f;
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new Drop
                {
                    HealthPrefab = authoring.healthPickup != null ? GetEntity(authoring.healthPickup, TransformUsageFlags.Dynamic) : Entity.Null,
                    HealthChance = healthChance,
                    PowerPrefab = authoring.powerPickup != null ? GetEntity(authoring.powerPickup, TransformUsageFlags.Dynamic) : Entity.Null,
                    PowerChance = powerChance,
                    ShieldPrefab = authoring.shieldPickup != null ? GetEntity(authoring.shieldPickup, TransformUsageFlags.Dynamic) : Entity.Null,
                    ShieldChance = authoring.shieldPickup != null ? Mathf.Min(authoring.shieldChance, 1f - healthChance - powerChance) : 0f,
                });
            }
        }
    }
}
