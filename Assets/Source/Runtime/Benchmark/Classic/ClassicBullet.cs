using UnityEngine;

namespace BachAta.Benchmark.Classic
{
    /// <summary>
    /// The textbook Unity bullet: its own GameObject, SpriteRenderer, kinematic Rigidbody2D and
    /// trigger collider, moved in its own FixedUpdate and returned to a pool when it leaves the
    /// field or touches its target (Physics2D layers decide which targets it can touch).
    /// </summary>
    public class ClassicBullet : MonoBehaviour
    {
        private ClassicPool pool;
        private Vector2 velocity;
        private Vector2 limit;

        private void FixedUpdate()
        {
            var position = (Vector2)transform.position + velocity * Time.fixedDeltaTime;
            transform.position = position;
            if (Mathf.Abs(position.x) > limit.x || Mathf.Abs(position.y) > limit.y)
            {
                pool.Release(this);
            }
        }

        // Absorbed, like a bullet in stress mode: the hit is found, no damage is dealt.
        private void OnTriggerEnter2D(Collider2D other)
        {
            pool.Release(this);
        }

        internal void Launch(ClassicPool owner, Vector2 position, Vector2 bulletVelocity, Vector2 bounds)
        {
            pool = owner;
            velocity = bulletVelocity;
            limit = bounds;
            transform.position = position;
        }
    }
}
