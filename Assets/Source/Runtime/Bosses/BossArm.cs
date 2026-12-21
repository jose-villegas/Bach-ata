using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal enum ArmIntent : byte
    {
        None,
        Guard,
        Pin,
        Strike,
    }

    [Serializable]
    internal struct ArmAction
    {
        public float Weight;
        public float Warning;
        public float Hold;
        public float Radius;
        public float PullRadius;
        public float PullStrength;
        public float Impact;
    }

    [Serializable]
    internal struct ArmSettings
    {
        public float FirstMove;
        public float Recovery;
        public float Retract;
        public float RepeatWeight;
        public float LaneOffset;
        public float PinLength;
        public ArmAction Guard;
        public ArmAction Pin;
        public ArmAction Strike;
    }

    // One arm can commit at a time. The root owns the clock, the mounted part pays for the move.
    internal struct BossArm : IComponentData
    {
        private const int MaxLinks = 18;
        internal const int MaxPlates = MaxLinks + 4;
        public ArmIntent Intent;
        public ArmAction Action;
        public Entity Owner;
        public float2 Shoulder;
        public float2 Target;
        public float HalfLength;
        public float Age;
        public float Retract;
        public float Bend;
        public float Width;
        public int Links;
        public bool Landed;
        public bool Spent;
        private int mount;
        private uint sequence;
        private ArmIntent previous;

        internal readonly float UntilContact => Action.Warning - Age;
        internal readonly float UntilRelease => UntilContact + Action.Hold;
        internal readonly bool Active => Intent != ArmIntent.None && !Spent && UntilContact <= 0f && UntilRelease > 0f;
        internal readonly float Charge => math.saturate(Age / math.max(Action.Warning, 0.01f));
        internal readonly float Return => math.smoothstep(0f, math.max(0.01f, Retract), -UntilRelease);
        internal readonly float Extension => math.lerp(0.32f * Charge, 1f, math.smoothstep(0.62f, 1f, Charge)) * (1f - Return);

        internal void Step(float dt, in BossBody body, DynamicBuffer<BossJoint> joints, in BossSettings settings, float2 player, float2 bounds)
        {
            var windingUp = UntilContact > 0f;
            Age += dt;
            Landed = false;
            if (Intent == ArmIntent.None && Age >= 0f)
            {
                Choose(body, joints, settings.Arms, player, bounds);
            }

            if (Intent == ArmIntent.None)
            {
                return;
            }

            if (joints[mount].Part != Owner || UntilRelease <= -Retract)
            {
                Cancel(settings.Arms.Recovery);
                return;
            }

            Shoulder = joints[mount].Position;
            if (Intent == ArmIntent.Guard)
            {
                var drop = settings.Core.Radius * body.Scale * 1.5f + Action.Radius;
                Target = joints[0].Position - new float2(0f, drop);
            }

            if (Age == 0f)
            {
                var span = math.distance(Shoulder, Target) / (body.Scale * 54f);
                Links = math.clamp((int)math.ceil(span), 4, MaxLinks);
            }

            Landed = Active && windingUp;
        }

        internal void Cancel(float delay)
        {
            previous = Intent;
            Intent = ArmIntent.None;
            Owner = Entity.Null;
            Age = -math.max(0f, delay);
            Landed = false;
        }

        internal readonly float2 Offset(float2 point)
        {
            var delta = point - Target;
            delta.y -= math.clamp(delta.y, -HalfLength, HalfLength);
            return delta;
        }

        internal readonly bool Touches(float2 point, float radius)
        {
            var reach = Action.Radius + radius;
            return Active && Intent != ArmIntent.Guard && math.lengthsq(Offset(point)) <= reach * reach;
        }

        // A travelling bend runs out along the links. The planted tip stays fixed while the shoulder moves.
        internal readonly float2 Link(float t)
        {
            var axis = Target - Shoulder;
            var normal = math.normalizesafe(new float2(-axis.y, axis.x));
            var reach = Extension;
            var curl = math.sin(math.PI * t) * (1f - 0.7f * reach + 0.18f * math.sin(6f * (Age - t)));
            if (Intent == ArmIntent.Strike && UntilContact <= 0f)
            {
                // The wrist stops on the grid; recoil travels back up the chain.
                var wave = 1f - t + UntilContact * 3.5f;
                curl += math.sin(math.PI * t) * 0.35f * math.exp(-wave * wave * 20f);
            }

            return Shoulder + reach * (axis * t + normal * (Bend * curl));
        }

        // The spring field and the renderer follow the same wrist and fingers during recoil.
        internal readonly int Pose(Span<BossSpan> spans)
        {
            if (Intent == ArmIntent.None)
            {
                return 0;
            }

            var previous = Shoulder;
            var width = Width * math.saturate(Charge * 3f) * (1f - Return);
            var count = math.max(1, (int)math.ceil(Links * Extension));
            for (var i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var next = Link(t);
                spans[i - 1] = LinkPlate(previous, next, width * (1.3f - 0.6f * t));
                previous = next;
            }

            return Hand(spans, count, previous, width);
        }

        private readonly int Hand(Span<BossSpan> spans, int count, float2 wrist, float width)
        {
            var grip = math.smoothstep(0.55f, 1f, Charge) * (1f - Return);
            if (Intent == ArmIntent.Guard)
            {
                for (var i = -1; i <= 1; i++)
                {
                    var extent = Action.Radius * grip;
                    var centre = wrist + new float2(0f, i * extent * 0.47f);
                    var edge = new float2(extent * (0.72f - 0.15f * math.abs(i)), 0f);
                    spans[count++] = LinkPlate(centre - edge, centre + edge, extent * 0.48f);
                }

                return count;
            }

            var turn = math.atan2(wrist.y - Shoulder.y, wrist.x - Shoulder.x);
            for (var side = -1; side <= 1; side += 2)
            {
                if (Intent == ArmIntent.Pin)
                {
                    var reach = HalfLength * grip;
                    var barb = wrist + new float2(0f, side * reach);
                    spans[count++] = LinkPlate(wrist, barb, width * 0.63f);
                    spans[count++] = LinkPlate(barb, barb + new float2(-side, -side) * width * 0.38f, width * 0.5f);
                }
                else
                {
                    math.sincos(turn + side * math.lerp(1.15f, 0.34f, grip), out var s, out var c);
                    spans[count++] = LinkPlate(wrist, wrist + new float2(c, s) * width, width * 0.83f);
                }
            }

            return count;
        }

        private static BossSpan LinkPlate(float2 start, float2 end, float width)
        {
            return new BossSpan(start, end, width, width * 0.42f);
        }

        private void Choose(in BossBody body, DynamicBuffer<BossJoint> joints, in ArmSettings settings, float2 player, float2 bounds)
        {
            var random = new Unity.Mathematics.Random(math.hash(new uint3(body.Seed, ++sequence, 73u)) | 1u);
            var total = 0f;
            for (var i = 1; i < joints.Length; i++)
            {
                var joint = joints[i];
                if (joint.Part == Entity.Null || joint.Role == BossRole.Brood)
                {
                    continue;
                }

                var action = ActionFor(joint.Role, settings, out var intent);
                var alignment = 1f - math.saturate(math.abs(player.x - joint.Position.x) / bounds.x);
                var weight = action.Weight * (1f + alignment);
                weight *= previous == intent ? math.saturate(settings.RepeatWeight) : 1f;
                weight *= intent == ArmIntent.Guard && !body.Shielded ? 2f : 1f;
                if (weight <= 0f)
                {
                    continue;
                }

                // Weighted reservoir: every surviving mount gets a vote, without a candidate buffer.
                total += weight;
                if (random.NextFloat() * total < weight)
                {
                    mount = i;
                    Intent = intent;
                    Action = action;
                }
            }

            if (Intent == ArmIntent.None)
            {
                previous = ArmIntent.None;
                Age = -math.max(0.1f, settings.Recovery);
                return;
            }

            Owner = joints[mount].Part;
            Shoulder = joints[mount].Position;
            Bend = (Shoulder.x < player.x ? -1f : 1f) * random.NextFloat(1.6f, 3.2f);
            Retract = math.max(0.01f, settings.Retract);
            Age = 0f;
            Spent = false;
            Action.Warning = math.max(0.1f, Action.Warning);
            Action.Hold = math.max(0.05f, Action.Hold);
            Action.Radius = math.clamp(Action.Radius, 0.05f, 1f);
            Aim(player, bounds, settings);
        }

        private void Aim(float2 player, float2 bounds, in ArmSettings settings)
        {
            HalfLength = 0f;
            if (Intent == ArmIntent.Pin)
            {
                HalfLength = math.clamp(settings.PinLength * 0.5f, 0f, bounds.y - Action.Radius);
                var side = Shoulder.x < player.x ? -1f : 1f;
                var gap = math.max(2f * Action.Radius, settings.LaneOffset);
                if (math.abs(player.x + side * gap) > bounds.x - Action.Radius)
                {
                    side = -side;
                }

                player.x += side * gap;
            }

            var limit = bounds - new float2(Action.Radius, HalfLength + Action.Radius);
            Target = math.clamp(player, -limit, limit);
        }

        private static ArmAction ActionFor(BossRole role, in ArmSettings settings, out ArmIntent intent)
        {
            switch (role)
            {
                case BossRole.Projector:
                    intent = ArmIntent.Guard;
                    return settings.Guard;
                case BossRole.Drive:
                    intent = ArmIntent.Pin;
                    return settings.Pin;
                default:
                    intent = ArmIntent.Strike;
                    return settings.Strike;
            }
        }
    }
}
