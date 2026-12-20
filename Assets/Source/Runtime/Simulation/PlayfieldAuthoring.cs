using Unity.Entities;
using UnityEngine;

namespace BachAta.Simulation
{
    public class PlayfieldAuthoring : MonoBehaviour
    {
        // 9:16 portrait, the classic vertical-shooter screen.
        [SerializeField] private Vector2 halfExtents = new(4.5f, 8f);

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(halfExtents.x * 2f, halfExtents.y * 2f, 0f));
        }

        private class Baker : Baker<PlayfieldAuthoring>
        {
            public override void Bake(PlayfieldAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new Playfield { HalfExtents = authoring.halfExtents });
            }
        }
    }
}
