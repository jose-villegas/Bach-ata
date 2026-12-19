using LunarDeploy.Combat;
using Unity.Entities;
using Unity.Mathematics;

namespace LunarDeploy.Weapons
{
    internal struct VolleyGuard : IComponentData
    {
        internal float Horizon;
        internal float Reaction;
        internal float Clearance;

        /// <summary>Commit the whole fan or leave all previously available choices intact.</summary>
        internal static bool Accept(ref DodgeOptions options, in Emitter emitter, float2 origin, float2 aim, float radius)
        {
            if (options.Mask == 0)
            {
                // No evidence that this volley closes a route. Never grant immunity for staying trapped.
                return true;
            }

            var candidate = options;
            for (var i = 0; i < emitter.Count; i++)
            {
                var velocity = EmitterPatterns.ShotVelocity(emitter, i, emitter.Count, aim);
                candidate.Exclude(origin, velocity, radius);
                if (candidate.Mask == 0)
                {
                    return false;
                }
            }

            options = candidate;
            return true;
        }
    }
}
