using LunarDeploy.Combat;
using LunarDeploy.Rendering;
using LunarDeploy.Weapons;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace LunarDeploy.Player
{
    [RequireComponent(typeof(HealthAuthoring))]
    public class PlayerAuthoring : MonoBehaviour
    {
        [SerializeField] private float speed = 9f;
        [SerializeField] private float focusSpeed = 3.5f;
        [SerializeField] private float boundsMargin = 0.5f;

        [Header("Enemy volley guard")]
        [Tooltip("Seconds to protect a straight dodge. Zero disables the guard.")]
        [SerializeField, Min(0f)] private float dodgeHorizon = 0.4f;
        [SerializeField, Min(0f)] private float reactionSeconds = 0.15f;
        [SerializeField, Min(0f)] private float dodgeClearance = 0.05f;

        [Header("Lean")]
        [Tooltip("Bank at full sideways speed: roll around the ship's own axis, degrees.")]
        [SerializeField, Range(0f, 60f)] private float leanRollDegrees = 30f;

        [Tooltip("Nose turn at full sideways speed, degrees: positive turns toward the move, negative away (a skid).")]
        [SerializeField, Range(-30f, 30f)] private float leanTiltDegrees = 8f;

        [Tooltip("How fast the lean follows the movement. Higher is snappier.")]
        [SerializeField, Min(0.1f)] private float leanSharpness = 10f;

        [Tooltip("Seconds of invulnerability after taking a hit.")]
        [SerializeField] private float invulnerableOnHit = 1f;

        [Tooltip("Seconds of invulnerability after losing a life and respawning.")]
        [SerializeField] private float invulnerableOnRespawn = 2.5f;

        [Tooltip("The ship flashes at this period (seconds) while invulnerable.")]
        [SerializeField, Min(0.01f)] private float blinkInterval = 0.08f;

        private class Baker : Baker<PlayerAuthoring>
        {
            public override void Bake(PlayerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<PlayerTag>(entity);
                AddComponent(entity, new PlayerMovement
                {
                    Speed = authoring.speed,
                    FocusSpeed = authoring.focusSpeed,
                    BoundsMargin = authoring.boundsMargin,
                    LeanRoll = math.radians(authoring.leanRollDegrees),
                    LeanTilt = math.radians(authoring.leanTiltDegrees),
                    LeanSharpness = authoring.leanSharpness,
                });
                AddComponent(entity, new VolleyGuard
                {
                    Horizon = authoring.dodgeHorizon,
                    Reaction = authoring.reactionSeconds,
                    Clearance = authoring.dodgeClearance,
                });
                AddComponent(entity, new Invulnerability
                {
                    OnHit = authoring.invulnerableOnHit,
                    OnRespawn = authoring.invulnerableOnRespawn,
                    BlinkInterval = authoring.blinkInterval,
                });
                AddComponent<SpriteHidden>(entity);
                SetComponentEnabled<SpriteHidden>(entity, false);
                AddComponent(entity, new PlayerSpawn { Position = authoring.transform.position });
            }
        }
    }
}
