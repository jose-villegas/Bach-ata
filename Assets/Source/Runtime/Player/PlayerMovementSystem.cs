using BachAta.Bosses;
using BachAta.Input;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Player
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    public partial struct PlayerMovementSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PlayerInput>();
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<WebOutline>(out var boss);
            new MoveJob
            {
                Boss = boss,
                Webs = SystemAPI.GetComponentLookup<WebOutline>(true),
                Input = SystemAPI.GetSingleton<PlayerInput>(),
                HalfExtents = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        /// <summary>Moves up to <paramref name="maxDistance"/> toward <paramref name="to"/>, landing on it rather than overshooting.</summary>
        internal static float2 StepToward(float2 from, float2 to, float maxDistance)
        {
            var offset = to - from;
            var distanceSq = math.lengthsq(offset);
            if (distanceSq <= maxDistance * maxDistance)
            {
                return to;
            }

            return from + offset * (maxDistance * math.rsqrt(distanceSq));
        }

        /// <summary>
        /// The ship's lean for a sideways move of <paramref name="lean"/> (-1 left, 1 right): it banks
        /// (rolls around its own up axis, so it narrows) and turns its nose toward the move.
        /// </summary>
        internal static quaternion LeanRotation(float lean, in PlayerMovement movement)
        {
            return math.mul(quaternion.RotateZ(-lean * movement.LeanTilt), quaternion.RotateY(lean * movement.LeanRoll));
        }

        /// <summary>Moves the ship to <paramref name="position"/>, leaning it by how fast it went sideways (so walls and focus mode soften the lean).</summary>
        internal static void Steer(ref LocalTransform transform, ref PlayerMovement movement, float2 position, float deltaTime)
        {
            var fullSpeed = movement.Speed * deltaTime;
            var sideways = fullSpeed > 0f ? math.clamp((position.x - transform.Position.x) / fullSpeed, -1f, 1f) : 0f;
            movement.Lean = math.lerp(sideways, movement.Lean, math.exp(-movement.LeanSharpness * deltaTime));
            transform.Position.xy = position;
            transform.Rotation = LeanRotation(movement.Lean, movement);
        }

        [BurstCompile]
        [WithAll(typeof(PlayerTag))]
        [WithNone(typeof(Cruising))]
        private partial struct MoveJob : IJobEntity
        {
            public Entity Boss;
            [ReadOnly] public ComponentLookup<WebOutline> Webs;
            public PlayerInput Input;
            public float2 HalfExtents;
            public float DeltaTime;

            private void Execute(ref LocalTransform transform, ref PlayerMovement movement)
            {
                var speed = Input.Focus ? movement.FocusSpeed : movement.Speed;
                if (Boss != Entity.Null)
                {
                    speed *= Webs.GetRefRO(Boss).ValueRO.SpeedAt(transform.Position.xy);
                }

                var step = speed * DeltaTime;
                var limit = HalfExtents - movement.BoundsMargin;
                var position = transform.Position.xy;

                // Keyboard wins over a pointer target. The target is clamped first, so the ship
                // heads straight for the reachable point instead of sliding along the edge.
                var keyboard = math.any(Input.Move != float2.zero);
                position = Input.HasTarget && !keyboard
                    ? StepToward(position, math.clamp(Input.Target, -limit, limit), step)
                    : position + KeyboardDirection(Input.Move) * step;
                Steer(ref transform, ref movement, math.clamp(position, -limit, limit), DeltaTime);
            }

            // Clamp rather than normalize, so diagonals aren't faster but analog input still scales.
            private static float2 KeyboardDirection(float2 move)
            {
                return math.lengthsq(move) > 1f ? math.normalize(move) : move;
            }
        }
    }
}
