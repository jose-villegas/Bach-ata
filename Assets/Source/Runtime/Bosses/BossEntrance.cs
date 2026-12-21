using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal enum EntranceKind : byte
    {
        None,
        Hover,
        Walk,
        Dissolve,
        Glitch,
        Grow,
    }

    [Serializable]
    internal struct EntranceSettings
    {
        public float BeatSeconds;
        public float MajorBeatSeconds;
        public int RevealBeats;
        public int WalkBeats;
        public float WalkCeiling;
        public float HoverHeight;
        public float MinorShake;
        public float PairShake;
        public float SlamShake;
        public float Rise;
        public float CurlDegrees;
        public float RippleRadius;
        public float RippleKick;
    }

    internal struct BossForming : IComponentData, IEnableableComponent
    {
    }

    internal struct BossEntrance
    {
        internal EntranceKind Kind;
        internal float Beat;
        internal float Ceiling;
        private float previous;
        private int beats;
        private float height;

        internal readonly bool Active => Beat < beats;
        internal readonly bool Growing => Kind == EntranceKind.Grow;
        internal readonly float Progress => Active ? Beat / beats : 1f;

        internal static BossEntrance Begin(in BossBody body, in BossStage stage, in EntranceSettings settings,
            DynamicBuffer<BossJoint> joints, float top)
        {
            if (!stage.Active)
            {
                return default;
            }

            var legs = false;
            var pairs = 0;
            var lowest = top;
            foreach (var joint in joints)
            {
                legs |= joint.StepGroup != 0;
                pairs = math.max(pairs, joint.Pair);
                lowest = math.min(lowest, joint.Position.y);
            }

            var kind = Select(body.Seed, stage.Major, legs);
            var duration = kind == EntranceKind.Walk ? settings.WalkBeats : settings.RevealBeats;
            var ceiling = top * math.saturate(settings.WalkCeiling);
            return new BossEntrance
            {
                Kind = kind,
                beats = stage.Major ? pairs + 2 : math.max(1, duration),
                Ceiling = ceiling,
                height = math.max(0f, ceiling - lowest),
            };
        }

        internal static EntranceKind Select(uint seed, bool major, bool legs)
        {
            if (major)
            {
                return EntranceKind.Grow;
            }

            // Keep the generator's random stream independent of the entrance.
            return (seed % 4) switch
            {
                0 => EntranceKind.Dissolve,
                2 => EntranceKind.Glitch,
                3 when legs => EntranceKind.Walk,
                _ => EntranceKind.Hover,
            };
        }

        internal void Advance(float dt, in EntranceSettings settings)
        {
            previous = Beat;
            var seconds = Growing ? settings.MajorBeatSeconds : settings.BeatSeconds;
            Beat = math.min(beats, Beat + dt / math.max(0.01f, seconds));
        }

        internal readonly bool Landed(int pair)
        {
            return Growing && previous < pair + 1 && Beat >= pair + 1;
        }

        internal readonly float Trauma(in EntranceSettings settings)
        {
            if (!Active)
            {
                return Growing ? settings.SlamShake : settings.MinorShake;
            }

            return Growing && math.floor(Beat) > math.floor(previous) ? settings.PairShake : 0f;
        }

        internal readonly float WalkHeight(float t)
        {
            return height * (1f - math.smoothstep(0f, 1f, t));
        }

        internal readonly void Animate(ref BossBody body, DynamicBuffer<BossJoint> joints, in EntranceSettings settings)
        {
            // End on the exact starting pose, including the alternating IK foot targets.
            var t = Progress;
            body.Phase = Kind == EntranceKind.Walk ? t - 1f : 0f;
            body.Load = Growing ? math.saturate(Beat) : t;
            body.Pose(joints);
            if (Growing)
            {
                Unfold(joints, settings);
                return;
            }

            var lift = Kind switch
            {
                EntranceKind.Walk => WalkHeight(t),
                EntranceKind.Hover => settings.HoverHeight * math.sin(t * math.PI * 2f) * (1f - t),
                _ => 0f,
            };
            for (var i = 0; i < joints.Length; i++)
            {
                joints.ElementAt(i).Position.y += lift;
            }
        }

        private readonly void Unfold(DynamicBuffer<BossJoint> joints, in EntranceSettings settings)
        {
            // Save the solved link vectors before moving their parents. This also preserves IK knees.
            for (var i = joints.Length - 1; i > 0; i--)
            {
                ref var joint = ref joints.ElementAt(i);
                joint.Position -= joints[joint.Parent].Position;
            }

            ref var root = ref joints.ElementAt(0);
            root.Fold = 1f - math.smoothstep(0f, 0.75f, Beat);
            var slam = math.smoothstep(beats - 0.5f, beats, Beat);
            root.Position.y += settings.Rise * (math.smoothstep(beats - 1f, beats - 0.5f, Beat) - slam - root.Fold);
            for (var i = 1; i < joints.Length; i++)
            {
                ref var joint = ref joints.ElementAt(i);
                var parent = joints[joint.Parent];
                var start = joint.Pair + Delay(joints, joint);
                joint.Fold = 1f - math.smoothstep(start, joint.Pair + 1f, Beat);
                var curl = math.sign(joint.Fin) * math.radians(settings.CurlDegrees) * joint.Fold;
                joint.Turn += curl;
                joint.Position = parent.Position + math.mul(float2x2.Rotate(curl), joint.Position) * joint.Size;
            }
        }

        private static float Delay(DynamicBuffer<BossJoint> joints, in BossJoint joint)
        {
            // A long tentacle and a short leg both reach full extension on their assigned beat.
            var lag = 0f;
            var parent = joint.Parent;
            while (parent > 0 && joints[parent].Pair == joint.Pair)
            {
                lag = math.lerp(lag, 0.65f, 0.28f);
                parent = joints[parent].Parent;
            }

            return lag;
        }
    }
}
