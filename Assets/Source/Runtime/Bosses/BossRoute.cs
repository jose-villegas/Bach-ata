using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [Serializable]
    internal struct RouteSettings
    {
        public float FirstMove;
        public float Warning;
        public float Rest;
        public float Retreat;
        public float Dive;
        public float DashSeconds;
        public float HuntSeconds;
        public float TrackingSpeed;
        public float SafeStrip;
    }

    internal enum RouteKind : byte
    {
        Rest,
        Swoop,
        Hunt,
        Lunge,
        Weave,
        Strafe,
    }

    internal struct BossRoute
    {
        public RouteKind Kind;
        public float2 Offset;
        public float2 Destination;
        public float Clock;
        private float duration;
        private float side;
        private float2 returningFrom;
        private int source;
        private int previous;
        private bool retreating;

        internal readonly bool Warning => Kind != RouteKind.Rest && Clock < 0f;
        internal readonly bool Diving => !retreating && Kind is RouteKind.Swoop or RouteKind.Lunge;
        internal readonly int Source => source;

        internal void Step(float dt, DynamicBuffer<BossJoint> joints, in BossSettings settings, float2 player,
            float2 bounds, float power)
        {
            var tuning = settings.Routes;
            Clock += dt;
            if (Kind == RouteKind.Rest && Clock >= 0f)
            {
                Begin(joints, player, tuning);
            }

            if (Kind == RouteKind.Rest)
            {
                return;
            }

            if (!retreating && (joints[source].Part == Entity.Null || Clock >= duration))
            {
                returningFrom = Offset;
                retreating = true;
                Clock = 0f;
            }

            var limit = Limits(joints, settings, bounds);
            if (retreating)
            {
                Retreat(tuning);
            }
            else
            {
                Advance(dt, player, joints[0].Position, tuning, power, limit);
            }

            Offset = math.clamp(Offset, limit.xy, limit.zw);
            for (var i = 0; i < joints.Length; i++)
            {
                joints.ElementAt(i).Position += Offset;
            }
        }

        internal readonly float2 DiveOffset(float ahead)
        {
            return Destination * math.smoothstep(0f, 1f, math.saturate((Clock + ahead) / duration));
        }

        private void Begin(DynamicBuffer<BossJoint> joints, float2 player, in RouteSettings tuning)
        {
            // Visit the surviving types in turn so a large cluster of legs cannot crowd out a wing.
            var best = int.MaxValue;
            for (var i = 1; i < joints.Length; i++)
            {
                if (joints[i].Part == Entity.Null)
                {
                    continue;
                }

                var kind = RouteFor(joints[i].Trait);
                var rank = ((int)kind - previous + (int)RouteKind.Strafe - 1) % (int)RouteKind.Strafe;
                if (rank < best)
                {
                    best = rank;
                    source = i;
                    Kind = kind;
                }
            }

            if (Kind == RouteKind.Rest)
            {
                return;
            }

            previous = (int)Kind;
            retreating = false;
            Clock = -math.max(0.35f, tuning.Warning);
            side = player.x < joints[0].Position.x ? -1f : 1f;
            duration = math.max(0.3f, Kind switch
            {
                RouteKind.Swoop => tuning.DashSeconds,
                RouteKind.Lunge => tuning.DashSeconds * 1.8f,
                _ => tuning.HuntSeconds,
            });
        }

        private static RouteKind RouteFor(BossTrait trait)
        {
            return trait switch
            {
                BossTrait.Wing or BossTrait.Comet => RouteKind.Swoop,
                BossTrait.Spider => RouteKind.Hunt,
                BossTrait.Pincer => RouteKind.Lunge,
                BossTrait.Octopus or BossTrait.Spine => RouteKind.Weave,
                _ => RouteKind.Strafe,
            };
        }

        private void Advance(float dt, float2 player, float2 origin, in RouteSettings tuning, float power, float4 limit)
        {
            var t = math.saturate(Clock / duration);
            var reach = math.max(0f, tuning.Dive) * power;
            if (Kind == RouteKind.Hunt)
            {
                var aim = player - origin + new float2(0f, 2.5f);
                Destination = math.clamp(aim, math.max(limit.xy, -reach), limit.zw);
                var gap = Destination - Offset;
                var stride = math.saturate(math.sin(t * math.PI * 8f) + 0.5f);
                var speed = math.max(0f, tuning.TrackingSpeed) * stride * power;
                Offset += math.normalizesafe(gap) * math.min(math.length(gap), speed * math.min(dt, math.max(0f, Clock)));
                return;
            }

            if (Kind == RouteKind.Swoop || Kind == RouteKind.Lunge)
            {
                if (Warning)
                {
                    Destination = math.clamp(new float2(side, Kind == RouteKind.Lunge ? -0.75f : -1f) * reach, limit.xy, limit.zw);
                }

                Offset = DiveOffset(0f);
                return;
            }

            var weave = Kind == RouteKind.Weave;
            var x = side * math.sin(t * math.PI * (weave ? 4f : 2f));
            var y = -math.sin(t * math.PI) * (weave ? 0.64f : 0.24f);
            Destination = new float2(x * (x < 0f ? -limit.x : limit.z) * power, y * reach);
            Offset = Destination;
        }

        private void Retreat(in RouteSettings tuning)
        {
            var t = math.saturate(Clock / math.max(0.5f, tuning.Retreat));
            Offset = math.lerp(returningFrom, float2.zero, math.smoothstep(0f, 1f, t));
            if (t >= 1f)
            {
                Clock = -math.max(0f, tuning.Rest);
                Kind = RouteKind.Rest;
            }
        }

        private static float4 Limits(DynamicBuffer<BossJoint> joints, in BossSettings settings, float2 bounds)
        {
            var scale = math.min(bounds.x / 320f, bounds.y / 600f);
            var left = float.MaxValue;
            var right = float.MinValue;
            var low = float.MaxValue;
            foreach (var joint in joints)
            {
                // Frame plates overlap a joint by up to nine design units.
                var radius = math.max(10f, settings.Module(joint.Role).Radius) * scale;
                left = math.min(left, joint.Position.x - radius);
                right = math.max(right, joint.Position.x + radius);
                low = math.min(low, joint.Position.y - radius);
            }

            // Leave a path under the lowest socket, even for the widest diving creature.
            return new float4(math.min(0f, -bounds.x - left), math.min(0f, -bounds.y + settings.Routes.SafeStrip - low),
                math.max(0f, bounds.x - right), 0f);
        }
    }
}
