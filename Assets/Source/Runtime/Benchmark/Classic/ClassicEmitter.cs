using BachAta.Weapons;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Benchmark.Classic
{
    /// <summary>
    /// A gun as a MonoBehaviour: fires <see cref="Count"/> × multiplier bullets every interval in
    /// its FixedUpdate, with the same <see cref="EmitterPatterns"/> maths as the ECS emitters.
    /// </summary>
    public class ClassicEmitter : MonoBehaviour
    {
        private ClassicPool pool;
        private EmitterPattern pattern;
        private int count;
        private float interval;
        private float timer;
        private float speed;
        private float spreadRadians;
        private float spinRadians;
        private float volleyAngle;
        private float2 aim;

        internal int Multiplier { get; set; } = 1;

        private void FixedUpdate()
        {
            timer -= Time.fixedDeltaTime;
            if (timer > 0f)
            {
                return;
            }

            timer += interval;
            var origin = (Vector2)transform.position;
            var total = count * Multiplier;
            for (var i = 0; i < total; i++)
            {
                var direction = EmitterPatterns.Direction(pattern, i, total, spreadRadians, volleyAngle, aim);
                pool.Spawn(origin, (Vector2)direction * speed);
            }

            volleyAngle += spinRadians;
        }

        internal void Configure(ClassicPool bulletPool, EmitterPattern volleyPattern, int volleyCount, float volleyInterval,
            float firstDelay, float bulletSpeed, float spread, float spin, Vector2 aimDirection)
        {
            pool = bulletPool;
            pattern = volleyPattern;
            count = volleyCount;
            interval = volleyInterval;
            timer = firstDelay;
            speed = bulletSpeed;
            spreadRadians = spread;
            spinRadians = spin;
            volleyAngle = 0f;
            aim = aimDirection;
        }
    }
}
