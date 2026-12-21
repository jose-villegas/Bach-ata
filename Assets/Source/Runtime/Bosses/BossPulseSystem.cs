using BachAta.Effects;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal struct BossPulse
    {
        public float Charge;
        public float Release;

        internal static float WindUp(float remaining, float duration)
        {
            return 1f - math.smoothstep(0f, math.max(0.01f, duration), remaining);
        }

        internal void Cast(float elapsed, float warning, float release)
        {
            if (elapsed < 0f)
            {
                Charge = math.max(Charge, WindUp(-elapsed, warning));
            }
            else if (release > 0f)
            {
                Release = math.max(Release, WindUp(elapsed, release));
            }
        }
    }

    // Sample after firing and hatching: vetoed volleys and full pods must not kick the grid.
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(BossSwarmSystem))]
    [UpdateBefore(typeof(GridSystem))]
    internal partial struct BossPulseSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossBody>();
            state.RequireForUpdate<BossSettings>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<BossSettings>();
            new PulseJob
            {
                Guns = SystemAPI.GetComponentLookup<Emitter>(true),
                Pods = SystemAPI.GetComponentLookup<BossBrood>(true),
                Tuning = settings.Specials,
                Warning = settings.Routes.Warning,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        [BurstCompile]
        private partial struct PulseJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Emitter> Guns;
            [ReadOnly] public ComponentLookup<BossBrood> Pods;
            public SpecialSettings Tuning;
            public float Warning;
            public float DeltaTime;

            private void Execute(in BossBody body, in BossSpecial special, ref MineBurst burst, ref DynamicBuffer<BossJoint> joints)
            {
                if (body.Entrance.Active)
                {
                    return;
                }

                burst.Step(special, DeltaTime);
                for (var i = 1; i < joints.Length; i++)
                {
                    ref var joint = ref joints.ElementAt(i);
                    joint.Pulse = Read(joint.Part);
                }

                var route = body.Route;
                if (route.Diving)
                {
                    joints.ElementAt(route.Source).Pulse.Cast(route.Clock, Warning, Tuning.Release);
                }

                for (var i = 0; i < special.Mounts.Length; i++)
                {
                    var mount = special.Mounts[i];
                    if (mount.Part != Entity.Null && !special.Spent)
                    {
                        ref var pulse = ref joints.ElementAt(mount.Joint).Pulse;
                        var release = special.Kind == SpecialKind.Barrage ? 0f : Tuning.Release;
                        pulse.Cast(special.Elapsed(i), special.Tuning.Warning, release);
                        if (special.Kind == SpecialKind.Mines && !special.Simultaneous)
                        {
                            for (var mine = 1; mine < BossSpecial.MineCount; mine++)
                            {
                                pulse.Cast(special.Clock - special.MineDelay(mine), special.Tuning.Warning, release);
                            }
                        }
                    }
                }
            }

            private BossPulse Read(Entity part)
            {
                if (part != Entity.Null && Guns.HasComponent(part))
                {
                    var gun = Guns[part];
                    return new BossPulse
                    {
                        Charge = BossPulse.WindUp(gun.Timer, math.min(Tuning.ShotWarning, gun.Interval * 0.6f)),
                        Release = BossPulse.WindUp(gun.SinceFired, math.min(Tuning.Release, gun.Interval * 0.5f)),
                    };
                }

                if (part != Entity.Null && Pods.HasComponent(part))
                {
                    var pod = Pods[part];
                    return new BossPulse { Charge = pod.Charge, Release = BossPulse.WindUp(pod.SinceHatch, Tuning.Release) };
                }

                return default;
            }
        }
    }
}
