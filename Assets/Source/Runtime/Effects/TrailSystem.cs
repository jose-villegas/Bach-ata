using BachAta.Combat;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Effects
{
    /// <summary>
    /// Sheds sparks behind everything with a <see cref="Trail"/>: laid along the step's path and
    /// kicked backward, so a fast move leaves a line, not a clump. A change of velocity adds a puff
    /// (<see cref="Trail.Kick"/>), thrown against the change when the entity stops dead. With a
    /// ramp, <see cref="Trail.Heat"/> builds with sustained effort, so a tap leaves a wisp and hard
    /// flying a full plume. The sparks are ordinary
    /// <see cref="Spark"/>s, so <see cref="SparkSystem"/> fades them. In the gameplay group after
    /// movement: shedding stops with the round, while the sparks already shed play out.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(MovementSystem))]
    [UpdateAfter(typeof(PlayerMovementSystem))]
    [UpdateAfter(typeof(CollisionSystem))]
    public partial struct TrailSystem : ISystem
    {
        // A jump longer than this in one step is a spawn or respawn, not movement: no streak across the screen.
        private const float MaxStep = 1f;

        // Caps a single step's burst after a hitch.
        private const int MaxPerStep = 8;

        private uint steps;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            steps++;
            new ShedJob
            {
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged)
                    .AsParallelWriter(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Folds = SystemAPI.GetComponentLookup<LoomFold>(true),
                Dead = SystemAPI.GetComponentLookup<Dead>(true),
                DeltaTime = SystemAPI.Time.DeltaTime,
                Seed = steps,
            }.ScheduleParallel();
        }

        /// <summary>Adds a step's travel and returns how many sparks are due, carrying the remainder to the next step.</summary>
        internal static int Sheds(ref float travelled, float distance, float spacing)
        {
            travelled += distance;
            var count = (int)(travelled / spacing);
            travelled -= count * spacing;
            return math.min(count, MaxPerStep);
        }

        /// <summary>
        /// Eases heat toward <paramref name="stress"/> (clamped to 0..1): up over
        /// <paramref name="rampSeconds"/>, down twice as fast. No ramp means always full.
        /// </summary>
        internal static float Warm(float heat, float stress, float rampSeconds, float deltaTime)
        {
            if (rampSeconds <= 0f)
            {
                return 1f;
            }

            var target = math.saturate(stress);
            var rate = deltaTime / rampSeconds * (target < heat ? 2f : 1f);
            return heat + math.clamp(target - heat, -rate, rate);
        }

        [BurstCompile]
        private partial struct ShedJob : IJobEntity
        {
            public EntityCommandBuffer.ParallelWriter Commands;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<LoomFold> Folds;
            [ReadOnly] public ComponentLookup<Dead> Dead;
            public float DeltaTime;
            public uint Seed;

            private void Execute([ChunkIndexInQuery] int sortKey, [EntityIndexInQuery] int index, Entity source,
                ref Trail trail, in Explosion explosion, in LocalTransform transform)
            {
                var position = transform.Position.xy;
                var moved = position - trail.LastPosition;
                var started = trail.Started;
                trail.LastPosition = position;
                trail.Started = true;
                if (!started || math.lengthsq(moved) > MaxStep * MaxStep)
                {
                    trail.Travelled = 0f;
                    trail.LastVelocity = float2.zero;
                    trail.Heat = 0f;
                    return;
                }

                var velocity = moved / DeltaTime;
                var change = velocity - trail.LastVelocity;
                trail.LastVelocity = velocity;
                var stress = (math.length(velocity) + math.length(change)) / math.max(trail.FullStressSpeed, 1e-3f);
                trail.Heat = Warm(trail.Heat, stress, trail.RampSeconds, DeltaTime);

                // A kick counts as extra distance: Kick sparks per unit/s of change. Heat scales it all.
                var travel = moved + new float2(0f, trail.Cruise * DeltaTime);
                var distance = (math.length(travel) + trail.Kick * math.length(change) * trail.Spacing) * trail.Heat;
                var loom = Folds.TryGetComponent(source, out var fold);
                if (loom)
                {
                    // The two sides can differ in length. Keep spark density even across the sweep.
                    distance *= fold.Spent || Dead.IsComponentEnabled(source) ? 0f : fold.Width;
                }

                var count = Sheds(ref trail.Travelled, distance, trail.Spacing);
                if (count == 0)
                {
                    return;
                }

                // Standing still after a stop: nothing to trail behind, so throw it against the change.
                var backward = -math.normalizesafe(travel, math.normalizesafe(change));
                var heading = math.atan2(backward.y, backward.x);
                var random = Random.CreateFromIndex(Seed * 7919u + (uint)index);
                var offset = math.rotate(transform.Rotation, new float3(trail.Offset * transform.Scale, 0f)).xy;
                var spark = Transforms[explosion.SparkPrefab];
                var scale = spark.Scale * trail.Scale;
                for (var i = 0; i < count; i++)
                {
                    var angle = heading + random.NextFloat(-trail.SpreadRadians, trail.SpreadRadians);
                    math.sincos(angle, out var sin, out var cos);
                    var life = trail.Life * random.NextFloat(0.6f, 1f);
                    var origin = loom ? fold.TrailOffset((i + random.NextFloat()) / count) : offset;
                    spark.Position.xy = position + origin - moved * ((i + random.NextFloat()) / count);
                    spark.Rotation = quaternion.RotateZ(angle);
                    spark.Scale = scale;

                    var entity = Commands.Instantiate(sortKey, explosion.SparkPrefab);
                    Commands.SetComponent(sortKey, entity, spark);
                    Commands.SetComponent(sortKey, entity, new Spark
                    {
                        Velocity = new float2(cos, sin) * trail.Speed * random.NextFloat(0.5f, 1f),
                        Life = life,
                        MaxLife = life,
                        StartScale = scale,
                    });
                }
            }
        }
    }
}
