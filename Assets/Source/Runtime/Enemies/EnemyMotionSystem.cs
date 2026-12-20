using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Enemies
{
    /// <summary>
    /// Gives each enemy shape its own body language (see <see cref="EnemyMotionMode"/>) and a scale
    /// kick when it fires. Rotation and scale only: collision circles and paths are untouched.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(EmitterSystem))]
    [UpdateBefore(typeof(MovementSystem))]
    public partial struct EnemyMotionSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var player = new NativeReference<PlayerTarget>(state.WorldUpdateAllocator);
            var located = new LocatePlayerJob
            {
                Player = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var entity) ? entity : Entity.Null,
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Target = player,
            }.Schedule(state.Dependency);

            state.Dependency = new MotionJob
            {
                Player = player,
                Emitters = SystemAPI.GetComponentLookup<Emitter>(true),
                DeltaTime = SystemAPI.Time.DeltaTime,
                Time = (float)SystemAPI.Time.ElapsedTime,
            }.ScheduleParallel(located);
        }

        /// <summary>Moves <paramref name="angle"/> toward <paramref name="target"/> by at most <paramref name="maxStep"/>, the short way round.</summary>
        internal static float TurnToward(float angle, float target, float maxStep)
        {
            var delta = math.atan2(math.sin(target - angle), math.cos(target - angle));
            return angle + math.clamp(delta, -maxStep, maxStep);
        }

        private struct PlayerTarget
        {
            public bool Valid;
            public float2 Position;
        }

        /// <summary>Reads the player once, in a job, so the parallel pass never looks up transforms it also writes.</summary>
        [BurstCompile]
        private struct LocatePlayerJob : IJob
        {
            public Entity Player;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public NativeReference<PlayerTarget> Target;

            public void Execute()
            {
                Target.Value = Transforms.HasComponent(Player)
                    ? new PlayerTarget { Valid = true, Position = Transforms[Player].Position.xy }
                    : default;
            }
        }

        [BurstCompile]
        private partial struct MotionJob : IJobEntity
        {
            [ReadOnly] public NativeReference<PlayerTarget> Player;
            [ReadOnly] public ComponentLookup<Emitter> Emitters;
            public float DeltaTime;
            public float Time;

            private void Execute(Entity entity, ref LocalTransform transform, ref EnemyMotion motion)
            {
                // The entity index offsets the phase, so a group doesn't pulse or spin in lockstep.
                var phase = Time * motion.Rate + entity.Index;
                var scale = 1f;
                switch (motion.Mode)
                {
                    case EnemyMotionMode.FacePlayer:
                        motion.Angle = TurnToward(motion.Angle, Facing(transform.Position.xy, motion.Angle), motion.Rate * DeltaTime);
                        break;
                    case EnemyMotionMode.Spin:
                        motion.Angle = phase;
                        break;
                    case EnemyMotionMode.Pulse:
                        scale += motion.PulseAmount * math.sin(phase);
                        break;
                }

                transform.Rotation = quaternion.RotateZ(motion.Angle);
                transform.Scale = motion.BaseScale * (scale + FireKick(entity, motion));
            }

            // Sprites point up (+y), so the facing angle is the direction's angle minus a quarter turn.
            private float Facing(float2 position, float current)
            {
                if (!Player.Value.Valid)
                {
                    return current;
                }

                var direction = Player.Value.Position - position;
                return math.atan2(direction.y, direction.x) - math.PI * 0.5f;
            }

            private float FireKick(Entity entity, in EnemyMotion motion)
            {
                if (motion.FireKickTime <= 0f || !Emitters.HasComponent(entity))
                {
                    return 0f;
                }

                var fade = math.saturate(1f - Emitters[entity].SinceFired / motion.FireKickTime);
                return motion.FireKick * fade * fade;
            }
        }
    }
}
