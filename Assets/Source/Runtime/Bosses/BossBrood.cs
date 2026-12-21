using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [Serializable]
    internal struct SwarmSettings
    {
        public float PairChance;
        public float FirstBeat;
        public float Period;
        public float EchoDelay;
        public int Count;
        public int Limit;
        public float Radius;
        public float Lifespan;
        public float PopTrauma;
        public int Score;
        public float HealthChance;
        public float Speed;
        public float Acceleration;
        public float Sight;
        public float Spacing;
        public float Separation;
        public float Alignment;
        public float Cohesion;

        internal readonly bool Enabled => Count > 0 && Limit > 0;
        internal readonly float Cycle => math.max(0.5f, Period);
        internal readonly float Delay => math.clamp(EchoDelay, 0.1f, Cycle * 0.5f);
    }

    internal struct BossBrood : IComponentData
    {
        internal const int MaxActive = 32;
        public uint Seed;
        public float Timer;
        public float SinceHatch;
        public bool Paired;
        public bool Echo;
        public uint Beat;

        internal readonly float Charge => 1f - math.smoothstep(0f, 0.45f, Timer);

        internal static BossBrood Create(uint seed, int index, int count, in SwarmSettings settings)
        {
            return new BossBrood
            {
                Seed = math.hash(new uint2(seed, (uint)index)),
                Timer = settings.FirstBeat + index * settings.Delay,
                SinceHatch = float.MaxValue,
                Paired = count == 2,
            };
        }

        internal int Advance(in SwarmSettings settings, float dt, int alive)
        {
            Timer -= dt;
            SinceHatch += dt;
            if (Timer > 0f)
            {
                return 0;
            }

            // A pair splits the two beats. Losing one leaves its beat silent.
            if (Paired)
            {
                Timer += settings.Cycle;
            }
            else
            {
                Timer += Echo ? settings.Cycle - settings.Delay : settings.Delay;
                Echo = !Echo;
            }

            Beat++;
            var slots = math.clamp(settings.Limit, 0, MaxActive) - alive;
            var count = math.max(0, math.min(settings.Count, slots));
            if (count > 0)
            {
                SinceHatch = 0f;
            }

            return count;
        }
    }

    internal struct Minion : IComponentData
    {
        public Entity Pod;
        public uint Seed;
        public float Remaining;
    }

    internal struct Boid
    {
        internal Entity Entity;
        internal Entity Pod;
        internal float2 Position;
        internal float2 Velocity;

        internal readonly float2 Steer(in SwarmSettings settings, NativeList<Boid> flock, float2 target, float dt)
        {
            var heading = math.normalizesafe(target - Position);
            var centre = float2.zero;
            var alignment = float2.zero;
            var away = float2.zero;
            var nearby = 0;
            var spacing = math.max(0.01f, math.max(2f * settings.Radius, settings.Spacing));
            var sight = math.max(spacing, settings.Sight);
            foreach (var other in flock)
            {
                var delta = other.Position - Position;
                var distanceSq = math.lengthsq(delta);
                if (other.Entity == Entity || distanceSq > sight * sight)
                {
                    continue;
                }

                centre += delta;
                alignment += other.Velocity;
                nearby++;
                if (distanceSq < spacing * spacing)
                {
                    var fallback = new float2(other.Entity.Index < Entity.Index ? 1f : -1f, 0f);
                    away -= math.normalizesafe(delta, fallback) * (1f - math.sqrt(distanceSq) / spacing);
                }
            }

            if (nearby > 0)
            {
                heading += centre * (settings.Cohesion / (nearby * sight));
                heading += alignment * (settings.Alignment / (nearby * math.max(0.01f, settings.Speed)));
                heading += away * settings.Separation;
            }

            var desired = math.normalizesafe(heading) * settings.Speed;
            var change = desired - Velocity;
            var limit = math.max(0f, settings.Acceleration * dt);
            return Velocity + math.normalizesafe(change) * math.min(math.length(change), limit);
        }
    }
}
