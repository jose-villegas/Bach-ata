using BachAta.Combat;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Looms
{
    [System.Serializable]
    public struct LoomSettings
    {
        public int Passes;
        public float Warning;
        public float WarpSeconds;
        public float GrowSeconds;
        public float WeaveSeconds;
        public float Sweep;
        public float Recovery;
        public float DissolveSeconds;
        public float ReleaseKick;
        public float TurretPauseLead;
        public float GapWidth;
        public float CoreRadius;
        public float HalfThickness;
        public float StartInset;
        public float PullRadius;
        public float PullStrength;
        public int Health;
        public int Score;

        internal readonly float Interval => Warning + Sweep + Recovery;
        internal readonly float Duration => Passes * Interval;
    }

    // Each diamond owns the thread from its outer point to its edge of the field.
    public struct LoomFold : IComponentData
    {
        public LoomSettings Settings;
        public float2 Centre;
        public float Side;
        public float Width;
        public float Speed;
        public float Age;
        public bool Spent;

        public readonly bool Moving => Age >= Settings.Warning;
        internal readonly float Radius => Settings.CoreRadius * Ease(Age - Settings.WarpSeconds, Settings.GrowSeconds);
        // The thread meets the diamond's outer point at x = ±22 on a 64-pixel quad.
        internal readonly float SpriteScale => Radius * (64f / 22f);
        internal readonly float Charge => Ease(Age - Settings.WarpSeconds - Settings.GrowSeconds, Settings.WeaveSeconds);
        internal readonly float ThreadLength => Width - 2f * Settings.CoreRadius;
        internal readonly float VisibleLength => ThreadLength * Charge;
        internal readonly bool CanBreak => !Spent && Age < Settings.Warning + Settings.Sweep && VisibleLength > 0f;

        internal readonly float ThreadX(float distance)
        {
            return Centre.x + Side * (Settings.CoreRadius + distance);
        }

        internal static void SpawnPair(EntityCommandBuffer commands, Entity prefab, in LoomSettings settings,
            float2 bounds, float playerY, float offset)
        {
            var start = math.clamp(playerY + settings.StartInset, bounds.y - settings.StartInset, bounds.y - settings.CoreRadius);
            // GapWidth is the clear space between the inner points, even when the opening is off-centre.
            var halfGap = math.clamp(settings.GapWidth * 0.5f, 0f, math.max(0f, bounds.x - 2f * settings.CoreRadius));
            var reach = halfGap + settings.CoreRadius;
            var gap = offset * (bounds.x - reach - settings.CoreRadius);
            for (var side = -1; side <= 1; side += 2)
            {
                var fold = new LoomFold
                {
                    Settings = settings,
                    Centre = new float2(gap + side * reach, start),
                    Side = side,
                    Width = bounds.x - side * gap - halfGap,
                    Speed = (start + bounds.y + settings.CoreRadius) / settings.Sweep,
                };
                fold.Spawn(commands, prefab);
            }
        }

        internal readonly void Spawn(EntityCommandBuffer commands, Entity prefab)
        {
            var core = prefab == Entity.Null ? commands.CreateEntity() : commands.Instantiate(prefab);
            commands.AddComponent(core, this);
            commands.AddComponent<EnemyTag>(core);
            commands.AddComponent(core, LocalTransform.FromPositionRotationScale(new float3(Centre, 0f), quaternion.identity, SpriteScale));
            commands.AddComponent(core, new CircleCollider { Radius = Radius });
            commands.AddComponent(core, new Health { Value = Settings.Health, Max = Settings.Health });
            commands.AddComponent(core, new ScoreValue { Value = Settings.Score });
            commands.AddComponent<Dead>(core);
            commands.SetComponentEnabled<Dead>(core, false);
        }

        internal readonly bool Touches(float2 position, float radius)
        {
            if (!Moving || Spent)
            {
                return false;
            }

            var reach = Settings.CoreRadius + radius;
            var row = RowDistanceSq(position - Centre, Side, Settings.HalfThickness);
            return math.distancesq(position, Centre) <= reach * reach || row <= radius * radius;
        }

        internal static float RowDistanceSq(float2 offset, float side, float thickness)
        {
            var pastEnd = math.max(0f, -offset.x * side);
            var aboveRow = math.max(0f, math.abs(offset.y) - thickness);
            return pastEnd * pastEnd + aboveRow * aboveRow;
        }

        // Sample the trailing edge from the inner tip, over the diamond and out to the screen edge.
        internal readonly float2 TrailOffset(float fraction)
        {
            var x = fraction * Width - Settings.CoreRadius;
            var y = x < Settings.CoreRadius ? Settings.CoreRadius - math.abs(x) : Settings.HalfThickness;
            return new float2(Side * x, y);
        }

        internal readonly float2 Pull(float2 point)
        {
            if (Spent)
            {
                return float2.zero;
            }

            var offset = point - Centre;
            var along = offset.x * Side;
            var edge = math.smoothstep(-Settings.CoreRadius, 0f, along);
            var row = new float2(0f, -offset.y * edge * Falloff(offset.y * offset.y, Settings.PullRadius));
            if (Moving || Charge >= 1f)
            {
                return row;
            }

            // The pinches meet at most at the gap centre. Each opens into a groove ahead of the stitches.
            var radius = math.min(Settings.PullRadius, Settings.CoreRadius + Settings.GapWidth * 0.5f);
            var pinch = -offset * Falloff(math.lengthsq(offset), radius) * Ease(Age, Settings.WarpSeconds);
            var ahead = along - Settings.CoreRadius - VisibleLength;
            var groove = 1f - math.smoothstep(0f, radius, ahead);
            return math.lerp(pinch, row * groove, Charge);
        }

        internal readonly float Kick(float2 point)
        {
            var along = (point.x - Centre.x) * Side;
            var across = math.smoothstep(-Settings.CoreRadius, Settings.CoreRadius, along)
                * (1f - math.smoothstep(VisibleLength, VisibleLength + Settings.CoreRadius, along));
            var height = (point.y - Centre.y) / Settings.PullRadius;
            return across * Settings.ReleaseKick * math.sin(math.PI * math.clamp(height, -1f, 1f));
        }

        private readonly float Falloff(float distanceSq, float radius)
        {
            var weight = math.saturate(1f - distanceSq / (radius * radius));
            return weight * weight * Settings.PullStrength;
        }

        private static float Ease(float time, float duration)
        {
            return duration > 0f ? math.smoothstep(0f, duration, time) : math.step(0f, time);
        }
    }
}
