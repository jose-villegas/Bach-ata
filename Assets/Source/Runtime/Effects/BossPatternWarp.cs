using BachAta.Bosses;
using Unity.Mathematics;

namespace BachAta.Effects
{
    internal partial struct BossWeightJob
    {
        private void PressPattern(in BossSpecial special, float settle)
        {
            var pattern = special.Tuning.Patterns;
            var strength = pattern.WarpStrength * settle;
            var spread = pattern.WarpSpread;
            if (strength <= 0f || spread <= 0f)
            {
                return;
            }

            if (special.Kind == SpecialKind.Mines)
            {
                PressMines(special, spread, strength);
                return;
            }

            strength *= BossPulse.WindUp(-special.Clock, special.Tuning.Warning);
            if (special.Kind == SpecialKind.Pincers)
            {
                Squeeze(special.Hazard(1), 1f, special.Bounds.x, spread, strength);
                Squeeze(special.Hazard(special.Pieces / 2 + 1), -1f, special.Bounds.x, spread, strength);
                return;
            }

            var first = special.Hazard(0);
            if (first.Radius <= 0f)
            {
                return;
            }

            if (special.Kind == SpecialKind.ShockRing)
            {
                var last = special.Hazard(special.Pieces - 1);
                var gap = math.normalizesafe(first.A + last.B - 2f * special.Pivot);
                var radius = math.distance(first.A, special.Pivot);
                var release = math.smoothstep(0f, math.max(0.01f, special.Tuning.Release), special.Clock);
                Warp(new PatternWarp(special.Kind, special.Pivot, gap, radius, spread, strength * math.lerp(-0.65f, 0.85f, release)),
                    radius + spread);
            }
            else
            {
                var blade = first.B - special.Pivot;
                var reach = math.length(blade) + spread * 0.5f;
                Warp(new PatternWarp(special.Kind, special.Pivot, math.normalizesafe(blade), reach, spread,
                    strength * math.sign(special.RotorTurn)), reach);
            }
        }

        private void Squeeze(in BossHazard jaw, float inward, float wall, float spread, float strength)
        {
            if (jaw.Radius <= 0f)
            {
                return;
            }

            // Pull in the outer columns behind each jaw so the two loads do not cancel at closure.
            var centre = (jaw.A + jaw.B) * 0.5f;
            var half = (jaw.B.y - jaw.A.y) * 0.5f;
            centre.x += inward * (spread * 0.25f - math.min(spread * 0.7f, wall + inward * centre.x));
            Warp(new PatternWarp(SpecialKind.Pincers, centre, new float2(inward, 0f), half, spread, strength),
                new float2(spread, spread + half));
        }

        private void PressMines(in BossSpecial special, float spread, float strength)
        {
            for (var i = 0; i < special.Pieces; i++)
            {
                var mine = special.Hazard(i);
                if (mine.Radius <= 0f)
                {
                    continue;
                }

                var pull = mine.Elapsed < 0f ? -BossPulse.WindUp(-mine.Elapsed, special.Tuning.Warning) : 0.5f;
                Warp(new PatternWarp(special.Kind, mine.A, default, 0f, spread, strength * pull), spread);
            }
        }

        private void Detonate(in MineBurst burst, in PatternSettings settings, float settle)
        {
            if (burst.Age != 0f || settings.MineKick <= 0f)
            {
                return;
            }

            var spread = settings.WarpSpread + burst.Radius;
            for (var i = 0; i < burst.Centres.Length; i++)
            {
                Ripple(burst.Centres[i], spread, settings.MineKick * settle);
            }
        }

        private void Ripple(float2 centre, float spread, float kick)
        {
            if (kick > 0f && spread > 0f)
            {
                Warp(new PatternWarp(SpecialKind.None, centre, default, 0f, spread, 0f), spread, kick);
            }
        }

        private void Warp(in PatternWarp warp, float2 reach, float kick = 0f)
        {
            var min = math.max(0, (int2)math.ceil(Grid.ToGrid(warp.Centre - reach)));
            var max = math.min(new int2(Grid.Columns, Grid.Rows) - 1, (int2)math.floor(Grid.ToGrid(warp.Centre + reach)));
            for (var y = min.y; y <= max.y; y++)
            {
                for (var x = min.x; x <= max.x; x++)
                {
                    var index = y * Grid.Columns + x;
                    var delta = Grid.Rest(index) - new float2(0f, Grid.Scroll) - warp.Centre;
                    if (kick > 0f)
                    {
                        Velocity[index] += delta * (kick / warp.Spread * warp.Falloff(delta));
                        continue;
                    }

                    // This is a target displacement. Do not dilute it by the mass of overlapping plates.
                    var load = Loads[index];
                    load.xy += warp.Offset(delta) * (1f + load.z);
                    Loads[index] = load;
                }
            }
        }

        private readonly struct PatternWarp
        {
            internal readonly float2 Centre;
            internal readonly float Spread;
            private readonly SpecialKind kind;
            private readonly float2 axis;
            private readonly float radius;
            private readonly float strength;

            internal PatternWarp(SpecialKind kind, float2 centre, float2 axis, float radius, float spread, float strength)
            {
                this.kind = kind;
                Centre = centre;
                this.axis = axis;
                this.radius = radius;
                Spread = spread;
                this.strength = strength;
            }

            internal float2 Offset(float2 delta)
            {
                switch (kind)
                {
                    case SpecialKind.ShockRing:
                        var distance = math.length(delta);
                        var direction = delta / math.max(distance, Spread * 0.5f);
                        var arc = 1f - math.smoothstep(0.65f, 1f, math.dot(direction, axis));
                        return direction * (strength * arc * Falloff(new float2(distance - radius, 0f)));
                    case SpecialKind.Pincers:
                        var edge = new float2(delta.x, math.max(0f, math.abs(delta.y) - radius * 0.5f));
                        return (axis + new float2(0f, delta.y / Spread * 0.5f)) * (strength * Falloff(edge));
                    case SpecialKind.Mines:
                        return delta * (math.max(strength, GridSystem.MinHoldStrength) * Falloff(delta));
                    default:
                        // Four crests turn with the blades; the diagonal lanes lag behind them.
                        var alignment = math.dot(math.normalizesafe(delta), axis);
                        var wave = 2f * alignment * alignment - 1f;
                        var turn = strength * math.lerp(0.62f, 1f, wave * wave);
                        return GridSystem.Hold(delta, float2.zero, radius, 0f, turn);
                }
            }

            internal float Falloff(float2 delta)
            {
                var f = math.saturate(1f - math.lengthsq(delta) / (Spread * Spread));
                return f * f;
            }
        }
    }
}
