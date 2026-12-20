using BachAta.Effects;
using BachAta.Simulation;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Combat
{
    public enum Faction
    {
        Player,
        Enemy,
    }

    /// <summary>A bullet prefab. Velocity is set by whoever fires it (weapon or emitter).</summary>
    public class BulletAuthoring : MonoBehaviour
    {
        [SerializeField] private Faction faction = Faction.Enemy;
        [SerializeField] private int damage = 1;
        [SerializeField] private float hitboxRadius = 0.1f;

        [Tooltip("Enemy bullets: the outline left on the grid when the shockwave clears it.")]
        [SerializeField] private ScarOutline scar;

        internal float HitboxRadius => hitboxRadius;

        private class Baker : Baker<BulletAuthoring>
        {
            public override void Bake(BulletAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                if (authoring.faction == Faction.Player)
                {
                    AddComponent<PlayerBulletTag>(entity);
                }
                else
                {
                    AddComponent<EnemyBulletTag>(entity);
                }

                AddComponent(entity, new ContactDamage { Value = authoring.damage });
                AddComponent(entity, new CircleCollider { Radius = authoring.hitboxRadius });
                authoring.scar.Bake(this, entity);
                AddComponent<Velocity>(entity);
                AddComponent<Dead>(entity);
                SetComponentEnabled<Dead>(entity, false);
            }
        }
    }
}
