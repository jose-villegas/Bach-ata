using Unity.Entities;
using UnityEngine;

namespace BachAta.Combat
{
    public class HealthAuthoring : MonoBehaviour
    {
        [SerializeField] private int health = 1;

        // Hitboxes are usually smaller than the sprite, as in most bullet hells.
        [SerializeField] private float hitboxRadius = 0.3f;

        private class Baker : Baker<HealthAuthoring>
        {
            public override void Bake(HealthAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Health { Value = authoring.health, Max = authoring.health });
                AddComponent(entity, new CircleCollider { Radius = authoring.hitboxRadius });
            }
        }
    }
}
