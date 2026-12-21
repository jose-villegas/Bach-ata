using BachAta.Pickups;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    [System.Serializable]
    internal struct RewardSettings
    {
        public float MinorTwoChance;
        public float MinorThreeChance;
        public float FlightSeconds;
        public float Spread;
        public float Lift;
        public float Descent;
        public float ExtraLife;
        public float TrailSpacing;
        public float TrailLife;
        public float TrailScale;
        public float TrailSpeed;
        public float TrailDegrees;

        internal readonly int Count(bool major, float roll)
        {
            if (major || roll < MinorThreeChance)
            {
                return 3;
            }

            return roll < MinorThreeChance + MinorTwoChance ? 2 : 1;
        }
    }

    internal struct BossLoot : IComponentData
    {
        internal FixedList64Bytes<Entity> Choices;
        internal Entity Heart;
        internal Entity Spark;

        internal readonly FixedList64Bytes<Entity> Roll(uint seed, bool major, in RewardSettings settings)
        {
            var prizes = new FixedList64Bytes<Entity>();
            if (Choices.Length > 0)
            {
                var random = new Random(seed | 1u);
                var count = settings.Count(major, random.NextFloat());
                for (var i = 0; i < count; i++)
                {
                    prizes.Add(Choices[random.NextInt(Choices.Length)]);
                }
            }

            return prizes;
        }
    }

    internal struct BossReward : IComponentData
    {
        internal float2 Travel;
        internal float Lift;
        internal float Duration;
        internal float Age;

        internal static BossReward Launch(in RewardSettings settings, float2 origin, float2 field, int index, int count)
        {
            // Shift the whole fan inwards near an edge so even identical prizes land apart.
            var spread = math.clamp(settings.Spread, 0f, field.x * .5f);
            var half = .5f * (count - 1) * spread;
            var limit = field.x - half - .5f * spread;
            var x = math.clamp(origin.x, -limit, limit) + index * spread - half;
            var y = math.max(-field.y * .5f, origin.y - settings.Descent);
            return new BossReward
            {
                Travel = new float2(x, y) - origin,
                Lift = math.clamp(settings.Lift, 0f, math.max(0f, field.y * .75f - origin.y)),
                Duration = math.max(.01f, settings.FlightSeconds),
            };
        }

        // The extra arc eases out to zero velocity, leaving just the prefab's normal downward drift.
        internal readonly float2 Offset(float age)
        {
            var t = math.saturate(age / Duration);
            var rest = 1f - t;
            return Travel * (1f - rest * rest) + new float2(0f, Lift * 6.75f * t * rest * rest);
        }
    }

    [BurstCompile]
    [RequireMatchingQueriesForUpdate]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(MovementSystem))]
    [UpdateBefore(typeof(PickupSystem))]
    internal partial struct BossRewardSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new FlyJob { DeltaTime = SystemAPI.Time.DeltaTime }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct FlyJob : IJobEntity
        {
            public float DeltaTime;

            private void Execute(ref BossReward reward, ref LocalTransform pose)
            {
                if (reward.Age < reward.Duration)
                {
                    var previous = reward.Offset(reward.Age);
                    reward.Age += DeltaTime;
                    pose.Position.xy += reward.Offset(reward.Age) - previous;
                }
            }
        }
    }
}
