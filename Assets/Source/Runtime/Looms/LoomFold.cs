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
        public float Sweep;
        public float Recovery;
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

    // The core is the only bullet target. Both ends of the moving row share its lifetime.
    public struct LoomFold : IComponentData
    {
        public LoomSettings Settings;
        public float2 Centre;
        public float Gap;
        public float Speed;
        public float Age;
        public bool Spent;

        public readonly bool Moving => Age >= Settings.Warning;
        public readonly float Charge => math.saturate(Age / Settings.Warning);

        internal static LoomFold Create(in LoomSettings settings, float2 bounds, float playerY, float side, float offset)
        {
            var start = math.clamp(playerY + settings.StartInset, bounds.y - settings.StartInset, bounds.y - settings.CoreRadius);
            var halfGap = settings.GapWidth * 0.5f;
            var gap = math.lerp(halfGap, bounds.x - halfGap, offset);
            return new LoomFold
            {
                Settings = settings,
                Centre = new float2(side * (bounds.x - gap), start),
                Gap = -side * gap,
                Speed = (start + bounds.y + settings.CoreRadius) / settings.Sweep,
            };
        }

        internal readonly void Spawn(EntityCommandBuffer commands, Entity prefab)
        {
            var core = prefab == Entity.Null ? commands.CreateEntity() : commands.Instantiate(prefab);
            commands.AddComponent(core, this);
            commands.AddComponent<EnemyTag>(core);
            // The thread meets the sprite's outer stitches at x = ±22 on a 64-pixel quad.
            var scale = Settings.CoreRadius * (64f / 22f);
            commands.AddComponent(core, LocalTransform.FromPositionRotationScale(new float3(Centre, 0f), quaternion.identity, scale));
            commands.AddComponent(core, new CircleCollider { Radius = Settings.CoreRadius });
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
            var row = RowDistanceSq(position.x - Gap, position.y - Centre.y, Settings.GapWidth * 0.5f, Settings.HalfThickness);
            return math.distancesq(position, Centre) <= reach * reach || row <= radius * radius;
        }

        internal static float RowDistanceSq(float x, float y, float halfGap, float thickness)
        {
            var insideGap = math.max(0f, halfGap - math.abs(x));
            var aboveRow = math.max(0f, math.abs(y) - thickness);
            return insideGap * insideGap + aboveRow * aboveRow;
        }

        internal readonly float Pull(float2 point)
        {
            if (Spent)
            {
                return 0f;
            }

            var distance = point.y - Centre.y;
            var weight = math.saturate(1f - distance * distance / (Settings.PullRadius * Settings.PullRadius));
            var edge = math.smoothstep(0f, Settings.GapWidth * 0.5f, math.abs(point.x - Gap));
            return -distance * weight * weight * edge * Settings.PullStrength * Charge;
        }
    }
}
