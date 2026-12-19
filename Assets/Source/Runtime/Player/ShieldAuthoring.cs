using LunarDeploy.Effects;
using Unity.Entities;
using UnityEngine;

namespace LunarDeploy.Player
{
    /// <summary>On the player: the shield that shield pickups fill (<see cref="Shield"/>), its look and its scar.</summary>
    public class ShieldAuthoring : MonoBehaviour
    {
        [Tooltip("Points one shield pickup adds to the pool, and how many more each level lets it hold.")]
        [SerializeField, Min(1)] private int pointsPerLevel = 10;

        [Tooltip("The most levels it holds: as many as the gun's upgrades.")]
        [SerializeField, Min(1)] private int levels = 4;

        [Tooltip("What comes within this many units of the ship hits the shield instead.")]
        [SerializeField, Min(0f)] private float radius = 0.65f;

        [Tooltip("The width of the quad its outline and the outline's scar are drawn on, in units.")]
        [SerializeField, Min(0.1f)] private float size = 2f;

        [SerializeField] private Material material;

        [Tooltip("The fewest seconds between two scars its hits leave on the grid.")]
        [SerializeField, Min(0f)] private float scarInterval = 0.12f;

        [Tooltip("Its outline, in the quad's space: the ship's outline 0.26 of the ship out from it.")]
        [SerializeField] private ScarOutline scar;

        [Tooltip("How many outlines it leaves on the grid when it runs dry, each bigger than the last.")]
        [SerializeField, Min(0)] private int breakScars = 4;

        [Tooltip("Seconds between those outlines.")]
        [SerializeField, Min(0f)] private float breakInterval = 0.07f;

        [Tooltip("How much bigger each of those outlines is than the one before; the first is this much bigger than the shield.")]
        [SerializeField, Min(1f)] private float breakGrowth = 1.35f;

        private class Baker : Baker<ShieldAuthoring>
        {
            public override void Bake(ShieldAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Shield
                {
                    PerLevel = authoring.pointsPerLevel,
                    Levels = authoring.levels,
                    Radius = authoring.radius,
                    Size = authoring.size,
                    ScarInterval = authoring.scarInterval,
                    LastHitAt = Shield.Never,
                    BreakScars = authoring.breakScars,
                    BreakInterval = authoring.breakInterval,
                    BreakGrowth = authoring.breakGrowth,
                    BrokeAt = Shield.Never,
                });

                if (authoring.material != null)
                {
                    AddComponent(entity, new ShieldLook { Material = authoring.material });
                }

                var shape = authoring.scar.BakeShape(this);
                if (shape.IsCreated)
                {
                    AddComponent(entity, new ShieldScar { Shape = shape, Color = authoring.scar.Tint });
                }
            }
        }
    }
}
