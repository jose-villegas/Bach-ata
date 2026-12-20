using Unity.Entities;
using UnityEngine;

namespace BachAta.Effects
{
    /// <summary>A spark prefab; <see cref="ExplosionSystem"/> sets its velocity, life and rotation.</summary>
    public class SparkAuthoring : MonoBehaviour
    {
        private class Baker : Baker<SparkAuthoring>
        {
            public override void Bake(SparkAuthoring authoring)
            {
                AddComponent<Spark>(GetEntity(TransformUsageFlags.Dynamic));
            }
        }
    }
}
