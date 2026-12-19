using LunarDeploy.Combat;
using Unity.Entities;
using UnityEngine;

namespace LunarDeploy.Worms
{
    /// <summary>
    /// A worm link prefab: an enemy the player's bullets hit and that hurts on contact, but with no
    /// health of its own (its hits go to the worm) and no motion (<see cref="WormSystem"/> places it).
    /// Pair with SpriteAuthoring and ExplosionAuthoring for its look and its burst.
    /// </summary>
    public class WormLinkAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0)] private int contactDamage = 1;

        private class Baker : Baker<WormLinkAuthoring>
        {
            public override void Bake(WormLinkAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<EnemyTag>(entity);
                AddComponent(entity, new ContactDamage { Value = authoring.contactDamage });
                AddComponent<CircleCollider>(entity);
                AddComponent<WormLink>(entity);
                AddComponent<HealthOwner>(entity);
                AddComponent<Dead>(entity);
                SetComponentEnabled<Dead>(entity, false);
            }
        }
    }
}
