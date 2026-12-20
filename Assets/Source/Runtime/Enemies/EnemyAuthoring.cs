using BachAta.Combat;
using BachAta.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Enemies
{
    /// <summary>
    /// An enemy prefab: flies at <c>speed</c> (straight down from the top, or inward from a flank
    /// lane; see <see cref="SpawnLanes"/>), moving its body on the spot per <see cref="EnemyMotionMode"/>.
    /// Pair with HealthAuthoring and optionally EmitterAuthoring.
    /// </summary>
    [RequireComponent(typeof(HealthAuthoring))]
    public class EnemyAuthoring : MonoBehaviour
    {
        [SerializeField] private float speed = 2f;
        [SerializeField] private int score = 100;
        [SerializeField] private int contactDamage = 1;
        [SerializeField] private EnemyRole role;

        [Header("Motion")]
        [SerializeField] private EnemyMotionMode motion = EnemyMotionMode.None;

        [Tooltip("FacePlayer: turn speed. Spin: rotation speed. Pulse: breathing speed. Degrees per second.")]
        [SerializeField] private float rateDegrees = 180f;

        [Tooltip("Pulse: how far the scale swings, as a fraction.")]
        [SerializeField, Range(0f, 0.5f)] private float pulseAmount = 0.12f;

        [Tooltip("Scale kick each time it fires, as a fraction.")]
        [SerializeField, Range(0f, 0.5f)] private float fireKick = 0.2f;

        [SerializeField, Min(0f)] private float fireKickTime = 0.15f;

        internal EnemyRole Role => role;

        private class Baker : Baker<EnemyAuthoring>
        {
            public override void Bake(EnemyAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<EnemyTag>(entity);
                if (authoring.Role == EnemyRole.Gunship)
                {
                    AddComponent<GunshipTag>(entity);
                }
                else if (authoring.Role == EnemyRole.Turret)
                {
                    AddComponent<TurretTag>(entity);
                }

                AddComponent(entity, new Velocity { Value = new float2(0f, -authoring.speed) });
                AddComponent(entity, new ScoreValue { Value = authoring.score });
                AddComponent(entity, new ContactDamage { Value = authoring.contactDamage });
                AddComponent(entity, new EnemyMotion
                {
                    Mode = authoring.motion,
                    Rate = math.radians(authoring.rateDegrees),
                    PulseAmount = authoring.pulseAmount,
                    FireKick = authoring.fireKick,
                    FireKickTime = authoring.fireKickTime,
                    BaseScale = authoring.transform.localScale.x,
                });
                AddComponent<Dead>(entity);
                SetComponentEnabled<Dead>(entity, false);
            }
        }
    }
}
