using BachAta.Combat;
using BachAta.Effects;
using BachAta.Rendering;
using BachAta.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Pickups
{
    /// <summary>A pickup prefab: drifts down with the scroll and expires if nobody grabs it.</summary>
    public class PickupAuthoring : MonoBehaviour
    {
        [SerializeField] private PickupKind kind = PickupKind.Health;

        [Tooltip("Health: points healed. Power: ignored (always one level).")]
        [SerializeField, Min(1)] private int amount = 1;

        [SerializeField, Min(0.1f)] private float lifetime = 3f;

        [Tooltip("Flashes for this many seconds before it disappears.")]
        [SerializeField, Min(0f)] private float blinkFrom = 1f;

        [SerializeField, Min(0.01f)] private float blinkInterval = 0.08f;
        [SerializeField] private float fallSpeed = 1.5f;
        [SerializeField, Min(0.05f)] private float pickupRadius = 0.45f;

        [Tooltip("The outline stamped on the grid when it's collected or the shockwave passes over it.")]
        [SerializeField] private ScarOutline scar;

        private class Baker : Baker<PickupAuthoring>
        {
            public override void Bake(PickupAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Pickup
                {
                    Kind = authoring.kind,
                    Amount = authoring.amount,
                    Life = authoring.lifetime,
                    BlinkFrom = authoring.blinkFrom,
                    BlinkInterval = authoring.blinkInterval,
                });
                AddComponent(entity, new Velocity { Value = new float2(0f, -authoring.fallSpeed) });
                AddComponent(entity, new CircleCollider { Radius = authoring.pickupRadius });
                AddComponent<Dead>(entity);
                SetComponentEnabled<Dead>(entity, false);
                authoring.scar.Bake(this, entity);
                AddComponent<SpriteHidden>(entity);
                SetComponentEnabled<SpriteHidden>(entity, false);
            }
        }
    }
}
