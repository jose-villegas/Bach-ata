using Unity.Entities;
using UnityEngine;

namespace BachAta.Rendering
{
    public class SpriteAuthoring : MonoBehaviour
    {
        [SerializeField] private Material material;

        private class Baker : Baker<SpriteAuthoring>
        {
            public override void Bake(SpriteAuthoring authoring)
            {
                if (authoring.material == null)
                {
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddSharedComponent(entity, new RenderSprite { Material = authoring.material });
            }
        }
    }
}
