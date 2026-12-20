using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Weapons
{
    public class EmitterAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject bulletPrefab;
        [SerializeField] private EmitterPattern pattern = EmitterPattern.Aimed;
        [SerializeField] private int bulletsPerVolley = 1;
        [SerializeField] private float interval = 1f;
        [SerializeField] private float initialDelay = 0.5f;
        [SerializeField] private float bulletSpeed = 4f;

        [Tooltip("Aimed/Fan: total fan width.")]
        [SerializeField] private float spreadDegrees = 30f;

        [Tooltip("Spiral: how far the ring rotates after each volley.")]
        [SerializeField] private float spinDegrees = 10f;

        private class Baker : Baker<EmitterAuthoring>
        {
            public override void Bake(EmitterAuthoring authoring)
            {
                if (authoring.bulletPrefab == null)
                {
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Emitter
                {
                    BulletPrefab = GetEntity(authoring.bulletPrefab, TransformUsageFlags.Dynamic),
                    Pattern = authoring.pattern,
                    Count = math.max(1, authoring.bulletsPerVolley),
                    Interval = authoring.interval,
                    Timer = authoring.initialDelay,
                    BulletSpeed = authoring.bulletSpeed,
                    SpreadRadians = math.radians(authoring.spreadDegrees),
                    SpinRadians = math.radians(authoring.spinDegrees),

                    // Long ago, so nothing pulses on spawn.
                    SinceFired = float.MaxValue,
                });
            }
        }
    }
}
