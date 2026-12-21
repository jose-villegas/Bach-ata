using System;
using BachAta.Weapons;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [Serializable]
    internal struct SpecialSettings
    {
        public float FirstMove;
        public float Recovery;
        public float Warning;
        public float SweepTime;
        public float BeamRadius;
        public float TentacleRadius;
        public float GateWidth;
        public float WaveDelay;
        public float WebRadius;
        public float WebDepth;
        public float WebTwistDegrees;
        public float WebFadeCells;
        public float3 WebTint;
        public float WebSpeed;
        public float WebSeconds;
        public float BurstInterval;
        public int BurstCount;
        public int Shots;
        public float SpinDegrees;
        public float ShotWarning;
        public float Release;
        public PatternSettings Patterns;
    }

    internal enum SpecialKind : byte
    {
        None,
        Tentacles,
        Web,
        Laser,
        Barrage,
        ShockRing,
        Pincers,
        Mines,
        Rotor,
    }

    internal struct SpecialMount
    {
        public Entity Part;
        public int Joint;
        public float2 Shoulder;
    }

    // Each tendril owns one side of a moving gate. Removing its socket opens that side immediately.
    internal partial struct BossSpecial : IComponentData
    {
        internal const int Links = 20;
        internal const int MaxMounts = 6;
        public SpecialKind Kind;
        public FixedList128Bytes<SpecialMount> Mounts;
        public float Clock;
        public float2 Bounds;
        public float2 Target;
        public SpecialSettings Tuning;
        public BossWeb Web;
        public bool Spent;
        public int TriggeredMines;
        private int nextAnatomy;
        private int nextPattern;
        private bool preferPattern;
        private float side;
        private float duration;
        private bool firing;

        internal readonly bool Active => Kind != SpecialKind.None && Clock >= 0f && Clock < duration;
        internal readonly float Radius => Kind == SpecialKind.Laser ? Tuning.BeamRadius : Tuning.TentacleRadius;
        internal readonly float Charge => math.saturate(1f + Clock / math.max(0.01f, Tuning.Warning));
        internal readonly bool WebBound => Kind == SpecialKind.Web && Web.Rings > 0 && Mounts[0].Part != Entity.Null;

        internal static BossSpecial Create(uint seed, in SpecialSettings settings)
        {
            var first = (int)settings.Patterns.Opening;
            var pattern = first >= (int)SpecialKind.ShockRing;
            return new BossSpecial
            {
                Clock = -settings.FirstMove,
                nextAnatomy = pattern ? 0 : math.max(0, first - 1),
                nextPattern = pattern ? first - (int)SpecialKind.ShockRing : (int)(seed % PatternCount),
                preferPattern = pattern,
            };
        }

        internal void Step(float dt, DynamicBuffer<BossJoint> joints, float2 player, float2 bounds, bool busy,
            ref ComponentLookup<Emitter> emitters, in BossSettings settings)
        {
            var before = Clock;
            Clock += dt;
            if (Kind == SpecialKind.None && Clock >= 0f && !busy)
            {
                Begin(joints, player, bounds, settings.Specials);
                if (Kind == SpecialKind.Barrage)
                {
                    HoldGuns(ref emitters);
                }
            }

            if (Kind == SpecialKind.None)
            {
                return;
            }

            var live = UpdateMounts(joints);
            TriggerMines(before, live);
            if (Kind == SpecialKind.Barrage && firing != Active)
            {
                Burst(ref emitters, joints, settings, Active);
                firing = Active;
            }

            if (!live || Clock >= duration)
            {
                if (live && !Spent && Tuning.Patterns.Chain && FollowUp(joints, player))
                {
                    return;
                }

                Kind = SpecialKind.None;
                Clock = -Tuning.Recovery;
                firing = false;
                Mounts.Clear();
            }
        }

        internal readonly bool Touches(float2 point, float radius, float ahead = 0f)
        {
            if (Spent || !Damaging)
            {
                return false;
            }

            if (Pieces > 0)
            {
                return PatternTouches(point, radius, ahead);
            }

            for (var i = 0; i < Mounts.Length; i++)
            {
                if (Contact(i, ahead) && Segment(i, ahead, out var a, out var b))
                {
                    if (new BossHazard(a, b, Radius, Elapsed(i) + ahead).Touches(point, radius))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal readonly float Elapsed(int index)
        {
            return Clock - index / 2 * Tuning.WaveDelay;
        }

        internal readonly bool Contact(int index, float ahead = 0f)
        {
            var elapsed = Elapsed(index) + ahead;
            return !Spent && elapsed >= 0f && elapsed < Tuning.SweepTime;
        }

        internal readonly bool Segment(int index, float ahead, out float2 a, out float2 b)
        {
            var pair = index / 2;
            var elapsed = Elapsed(index) + ahead;
            var t = math.saturate(elapsed / Tuning.SweepTime);
            var mount = Mounts[index];
            if (Kind == SpecialKind.Laser)
            {
                a = mount.Shoulder;
                b = new float2(side * Bounds.x * math.lerp(-0.88f, 0.65f, t), -Bounds.y);
            }
            else
            {
                var edge = index % 2 == 0 ? -1f : 1f;
                var gap = Gap(pair);
                var y = Bounds.y * math.lerp(0.05f, -1.05f, t);
                a = new float2(edge * Bounds.x, y);
                b = new float2(gap + edge * Tuning.GateWidth * 0.5f, y);
            }

            return mount.Part != Entity.Null && elapsed >= -Tuning.Warning && elapsed < Tuning.SweepTime;
        }

        internal readonly float Gap(int pair)
        {
            var step = pair % 2 == 0 ? -1f : 1f;
            var limit = math.max(0f, Bounds.x - Tuning.GateWidth);
            // Clamp the centre of the pair so aiming at a wall still gives two distinct openings.
            var shift = math.min(limit, Tuning.GateWidth * 0.6f);
            return math.clamp(Target.x, shift - limit, limit - shift) + side * step * shift;
        }

        internal readonly BossSpan Link(int index, int link, float2 a, float2 b)
        {
            var t = (float)link / Links;
            var next = (link + 1f) / Links;
            var width = Tuning.TentacleRadius * (2f - t);
            return new BossSpan(Point(index, t, a, b), Point(index, next, a, b), width, width * 0.64f);
        }

        private readonly float2 Point(int index, float t, float2 a, float2 b)
        {
            var elapsed = Elapsed(index);
            var reach = math.smoothstep(-Tuning.Warning, 0f, elapsed);
            t *= reach;
            if (t >= 0.6f)
            {
                return math.lerp(a, b, (t - 0.6f) / 0.4f);
            }

            var along = t / 0.6f;
            var point = math.lerp(Mounts[index].Shoulder, a, along);
            point.x += Tuning.TentacleRadius * 2f * math.sin(along * math.PI) * math.sin(along * 10f - elapsed * 6f);
            return point;
        }

        private void Begin(DynamicBuffer<BossJoint> joints, float2 player, float2 bounds, in SpecialSettings tuning)
        {
            Tuning = tuning;
            Tuning.SweepTime = math.max(0.8f, tuning.SweepTime);
            Tuning.Warning = math.max(0.4f, tuning.Warning);
            Tuning.WaveDelay = math.max(0.55f, tuning.WaveDelay);
            Tuning.BeamRadius = math.clamp(tuning.BeamRadius, 0.05f, 0.5f);
            Tuning.TentacleRadius = math.clamp(tuning.TentacleRadius, 0.05f, 0.5f);
            Tuning.GateWidth = math.clamp(tuning.GateWidth, 2f * Tuning.TentacleRadius + 0.9f, bounds.x);
            Tuning.WebRadius = math.clamp(tuning.WebRadius, 0.1f, bounds.x);
            Tuning.Patterns.Limit(bounds, Tuning.BeamRadius);
            Web = default;
            Bounds = bounds;
            if (!Choose(joints, player, preferPattern) && !Choose(joints, player, !preferPattern))
            {
                Clock = -Tuning.Recovery;
            }
        }

        private bool Choose(DynamicBuffer<BossJoint> joints, float2 player, bool pattern)
        {
            var first = pattern ? SpecialKind.ShockRing : SpecialKind.Tentacles;
            var count = pattern ? PatternCount : (int)SpecialKind.Barrage;
            var start = pattern ? nextPattern : nextAnatomy;
            for (var i = 0; i < count; i++)
            {
                var index = (start + i) % count;
                var candidate = (SpecialKind)((int)first + index);
                Collect(candidate, joints);
                if (Mounts.Length == 0)
                {
                    continue;
                }

                // Keep both rotations moving even when a hybrid can chain two casts.
                nextAnatomy = pattern ? nextAnatomy : index + 1;
                nextPattern = pattern ? index + 1 : nextPattern;
                preferPattern = !pattern;
                Cast(candidate, player);
                return true;
            }

            return false;
        }

        private bool FollowUp(DynamicBuffer<BossJoint> joints, float2 player)
        {
            var next = Kind switch
            {
                SpecialKind.ShockRing => SpecialKind.Rotor,
                SpecialKind.Pincers => SpecialKind.Mines,
                _ => SpecialKind.None,
            };
            if (next == SpecialKind.None)
            {
                return false;
            }

            Collect(next, joints);
            if (Mounts.Length == 0)
            {
                return false;
            }

            Cast(next, player);
            return true;
        }

        private void Cast(SpecialKind kind, float2 player)
        {
            Kind = kind;
            Target = player;
            Spent = false;
            Clock = -Tuning.Warning;
            side = Mounts[0].Shoulder.x >= 0f ? 1f : -1f;
            duration = Duration();
        }

        private void TriggerMines(float before, bool live)
        {
            if (!live || Spent || Kind != SpecialKind.Mines)
            {
                return;
            }

            // Record the crossing before collision spends the attack. Check the owner again after hits.
            for (var i = 0; i < Pieces; i++)
            {
                var delay = MineDelay(i);
                if (before < delay && Clock >= delay)
                {
                    TriggeredMines |= 1 << i;
                }
            }
        }

        private readonly float Duration()
        {
            return Kind switch
            {
                SpecialKind.Tentacles => Tuning.SweepTime + (Mounts.Length / 2 - 1) * Tuning.WaveDelay,
                SpecialKind.Web => math.max(0.1f, Tuning.WebSeconds),
                SpecialKind.Mines => Tuning.Patterns.MineHold + MineDelay(Pieces - 1),
                SpecialKind.Barrage => math.max(0.08f, Tuning.BurstInterval) * math.clamp(Tuning.BurstCount, 1, 24),
                _ => Tuning.SweepTime,
            };
        }

        private void Collect(SpecialKind candidate, DynamicBuffer<BossJoint> joints)
        {
            Mounts.Clear();
            var max = candidate switch
            {
                SpecialKind.Tentacles => MaxMounts,
                SpecialKind.Pincers or SpecialKind.Barrage => 2,
                _ => 1,
            };
            for (var i = 1; i < joints.Length; i++)
            {
                var joint = joints[i];
                if (joint.Part == Entity.Null || !Supports(candidate, joint))
                {
                    continue;
                }

                if (candidate is SpecialKind.Tentacles or SpecialKind.Pincers)
                {
                    AddPair(joints, i);
                }
                else
                {
                    Add(i, joint);
                }

                if (Mounts.Length >= max)
                {
                    return;
                }
            }
        }

        private static bool Supports(SpecialKind kind, in BossJoint joint)
        {
            return kind switch
            {
                SpecialKind.Tentacles => joint.Trait == BossTrait.Octopus,
                SpecialKind.Web => joint.Trait == BossTrait.Spider,
                SpecialKind.Laser => joint.Trait is BossTrait.Wing or BossTrait.Carrier or BossTrait.Pincer or BossTrait.Halo,
                SpecialKind.ShockRing => joint.Role is BossRole.Projector or BossRole.Aimed,
                SpecialKind.Pincers => joint.Role == BossRole.Drive,
                SpecialKind.Mines => joint.Role == BossRole.Brood,
                SpecialKind.Barrage or SpecialKind.Rotor => joint.Role is BossRole.Fan or BossRole.Spiral,
                _ => false,
            };
        }

        private void AddPair(DynamicBuffer<BossJoint> joints, int right)
        {
            var joint = joints[right];
            if (joint.Position.x <= joints[0].Position.x)
            {
                return;
            }

            for (var i = right + 1; i < joints.Length; i++)
            {
                var other = joints[i];
                if (other.Part != Entity.Null && other.Trait == joint.Trait && other.Role == joint.Role &&
                    math.all(other.Offset == new float2(-joint.Offset.x, joint.Offset.y)))
                {
                    Add(i, other);
                    Add(right, joint);
                    return;
                }
            }
        }

        private void Add(int index, in BossJoint joint)
        {
            Mounts.Add(new SpecialMount { Part = joint.Part, Joint = index, Shoulder = joint.Position });
        }

        private bool UpdateMounts(DynamicBuffer<BossJoint> joints)
        {
            var live = false;
            for (var i = 0; i < Mounts.Length; i++)
            {
                var mount = Mounts[i];
                var joint = joints[mount.Joint];
                mount.Part = joint.Part;
                mount.Shoulder = joint.Position;
                Mounts[i] = mount;
                live |= mount.Part != Entity.Null;
            }

            return live;
        }

        private readonly void HoldGuns(ref ComponentLookup<Emitter> emitters)
        {
            // A normal shot here would break the barrage's wind-up.
            for (var i = 0; i < Mounts.Length; i++)
            {
                var part = Mounts[i].Part;
                if (emitters.HasComponent(part))
                {
                    emitters.GetRefRW(part).ValueRW.Timer = Tuning.Warning + math.max(0.08f, Tuning.BurstInterval);
                }
            }
        }

        private void Burst(ref ComponentLookup<Emitter> emitters, DynamicBuffer<BossJoint> joints, in BossSettings settings, bool start)
        {
            for (var i = 0; i < Mounts.Length; i++)
            {
                var part = Mounts[i].Part;
                if (!emitters.HasComponent(part))
                {
                    continue;
                }

                ref var gun = ref emitters.GetRefRW(part).ValueRW;
                var fan = joints[Mounts[i].Joint].Role == BossRole.Fan;
                gun.Pattern = !start && fan ? EmitterPattern.Fan : EmitterPattern.Spiral;
                gun.Interval = start ? math.max(0.08f, Tuning.BurstInterval) : math.max(0.1f, settings.VolleyInterval);
                gun.Timer = start ? (0.25f + i * 0.5f) * gun.Interval : gun.Interval + i * settings.Stagger;
                gun.Count = start ? math.clamp(Tuning.Shots, 3, 32) : math.max(1, gun.Pattern == EmitterPattern.Fan ? settings.FanCount : settings.SpiralCount);
                gun.SpinRadians = math.radians(start ? (i == 0 ? 1f : -1f) * Tuning.SpinDegrees : settings.SpinDegrees);
            }
        }
    }
}
