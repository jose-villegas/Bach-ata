using System;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Rendering
{
    /// <summary>
    /// Shared component: entities with the same material live in the same chunks and draw in one
    /// instanced call. Size comes from the entity's scale; the mesh is always a unit quad.
    /// </summary>
    public struct RenderSprite : ISharedComponentData, IEquatable<RenderSprite>
    {
        public UnityObjectRef<Material> Material;

        public bool Equals(RenderSprite other)
        {
            return Material.Equals(other.Material);
        }

        public override int GetHashCode()
        {
            return Material.GetHashCode();
        }
    }
}
