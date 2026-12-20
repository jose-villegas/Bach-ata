using System.Collections.Generic;
using UnityEngine;

namespace BachAta.Benchmark.Classic
{
    /// <summary>
    /// A standard GameObject pool for one bullet type: reuse deactivated bullets, instantiate only
    /// when none are free. Pooling is the usual fix for spawn cost in the classic approach, so the
    /// baseline gets it too.
    /// </summary>
    public sealed class ClassicPool
    {
        private readonly Stack<ClassicBullet> free = new();
        private readonly List<ClassicBullet> all = new();
        private readonly ClassicBullet template;
        private readonly Transform parent;
        private readonly Vector2 limit;

        public int Active { get; private set; }

        public ClassicPool(ClassicBullet template, Transform parent, Vector2 limit)
        {
            this.template = template;
            this.parent = parent;
            this.limit = limit;
        }

        public void Spawn(Vector2 position, Vector2 velocity)
        {
            if (!free.TryPop(out var bullet))
            {
                bullet = Object.Instantiate(template, parent);
                all.Add(bullet);
            }

            bullet.Launch(this, position, velocity, limit);
            bullet.gameObject.SetActive(true);
            Active++;
        }

        public void Release(ClassicBullet bullet)
        {
            if (!bullet.gameObject.activeSelf)
            {
                return;
            }

            bullet.gameObject.SetActive(false);
            free.Push(bullet);
            Active--;
        }

        public void ReleaseAll()
        {
            foreach (var bullet in all)
            {
                Release(bullet);
            }
        }
    }
}
