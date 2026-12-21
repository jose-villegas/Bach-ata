using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal enum MineMode : byte
    {
        Sequential,
        Simultaneous,
    }

    [Serializable]
    internal struct PatternSettings
    {
        public SpecialKind Opening;
        public bool Chain;
        public float PivotDistance;
        public float RingReach;
        public float GapDegrees;
        public float JawHeight;
        public MineMode MineMode;
        public float MineRadius;
        public float MineDelay;
        public float MineHold;
        public float MineKick;
        public float GlitchSeconds;
        public float WarpStrength;
        public float WarpSpread;
        public float RotorRadius;
        public float RotorHub;
        public float RotorDegrees;

        internal void Limit(float2 bounds, float beam)
        {
            PivotDistance = math.clamp(PivotDistance, 0f, bounds.y);
            RingReach = math.clamp(RingReach, 1f, 2f * bounds.y);
            GapDegrees = math.clamp(GapDegrees, 30f, 160f);
            JawHeight = math.clamp(JawHeight, 0.5f, bounds.y);
            MineRadius = math.clamp(MineRadius, 0.2f, bounds.x / 3f);
            MineDelay = math.max(0.2f, MineDelay);
            MineHold = math.max(0.1f, MineHold);
            GlitchSeconds = math.max(0f, GlitchSeconds);
            if (MineMode == MineMode.Sequential)
            {
                MineHold = math.min(MineHold, MineDelay);
                GlitchSeconds = math.min(GlitchSeconds, MineDelay);
            }

            WarpStrength = math.clamp(WarpStrength, 0f, 1.5f);
            WarpSpread = math.clamp(WarpSpread, 0.5f, bounds.x);
            RotorRadius = math.clamp(RotorRadius, beam * 4f, bounds.x);
            RotorHub = math.clamp(RotorHub, beam * 2f, RotorRadius - beam);
            RotorDegrees = math.clamp(RotorDegrees, -360f, 360f);
        }
    }

    // The renderer, spring loads, collision and predicted dodges sample the same capsules.
    // A mine is a capsule with coincident ends. A missing or expired piece has zero radius.
    internal readonly struct BossHazard
    {
        internal readonly float2 A;
        internal readonly float2 B;
        internal readonly float Radius;
        internal readonly float Elapsed;

        internal BossHazard(float2 a, float2 b, float radius, float elapsed)
        {
            A = a;
            B = b;
            Radius = radius;
            Elapsed = elapsed;
        }

        internal bool Touches(float2 point, float radius)
        {
            if (Radius <= 0f || Elapsed < 0f)
            {
                return false;
            }

            var axis = B - A;
            var t = math.saturate(math.dot(point - A, axis) / math.max(1e-6f, math.lengthsq(axis)));
            return math.distancesq(A + axis * t, point) <= (Radius + radius) * (Radius + radius);
        }
    }

    internal partial struct BossSpecial
    {
        private const int RingSegments = 32;
        private const int JawSegments = 3;
        private const int PatternCount = SpecialKind.Rotor - SpecialKind.ShockRing + 1;
        internal const int MineCount = 3;
        internal const int ClusterCount = 5;

        internal readonly int Pieces => Kind switch
        {
            SpecialKind.ShockRing => RingSegments,
            SpecialKind.Pincers => 2 * JawSegments,
            SpecialKind.Mines => Simultaneous ? ClusterCount : MineCount,
            SpecialKind.Rotor => 4,
            _ => 0,
        };

        internal readonly bool Damaging => Kind is SpecialKind.Laser or SpecialKind.Tentacles || Pieces > 0;
        internal readonly bool Simultaneous => Tuning.Patterns.MineMode == MineMode.Simultaneous;
        internal readonly float2 Pivot => Target + new float2(0f, PivotSide * Tuning.Patterns.PivotDistance);
        internal readonly float RotorTurn => side * math.radians(Tuning.Patterns.RotorDegrees);
        private readonly float PivotSide => Target.y <= 0f ? 1f : -1f;

        internal readonly float MineDelay(int index)
        {
            return Simultaneous ? 0f : index * Tuning.Patterns.MineDelay;
        }

        internal readonly float2 MineCentre(int index)
        {
            var radius = Tuning.Patterns.MineRadius;
            var stride = radius * 2f;
            var limit = math.max(0f, Bounds - new float2(stride + radius, radius));
            var centre = math.clamp(Target, -limit, limit);
            var sign = index % 2 == 1 ? side : -side;
            if (index >= MineCount)
            {
                // Offset the second row towards mid-field, leaving the far side open.
                return centre + new float2(sign * radius * 1.5f, PivotSide * stride);
            }

            centre.x += index == 0 ? 0f : sign * stride;
            return centre;
        }

        internal readonly BossHazard Hazard(int index, float ahead = 0f)
        {
            var clock = Clock + ahead;
            var owner = Kind == SpecialKind.Pincers ? index / JawSegments : 0;
            if (Spent || clock >= duration || Mounts[owner].Part == Entity.Null)
            {
                return default;
            }

            var t = math.saturate(clock / Tuning.SweepTime);
            return Kind switch
            {
                SpecialKind.ShockRing => Ring(index, clock, t),
                SpecialKind.Pincers => Jaw(index, clock, t),
                SpecialKind.Mines => Mine(index, clock),
                SpecialKind.Rotor => Blade(index, clock, t),
                _ => default,
            };
        }

        private readonly bool PatternTouches(float2 point, float radius, float ahead)
        {
            var clock = Clock + ahead;
            if (clock < 0f || clock >= duration)
            {
                return false;
            }

            if (Kind == SpecialKind.ShockRing && OutsideRing(point, radius, clock))
            {
                return false;
            }

            for (var i = 0; i < Pieces; i++)
            {
                if (Hazard(i, ahead).Touches(point, radius))
                {
                    return true;
                }
            }

            return false;
        }

        private readonly bool OutsideRing(float2 point, float radius, float clock)
        {
            // Most dodge samples miss the whole band. Include the inward bow of each chord.
            var distance = math.distance(Pivot, point);
            var ring = RingRadius(clock / Tuning.SweepTime);
            var reach = radius + Tuning.BeamRadius;
            return distance > ring + reach || distance < ring * math.cos(math.PI / RingSegments) - reach;
        }

        private readonly float RingRadius(float t)
        {
            return math.lerp(Tuning.GateWidth * 0.5f, Tuning.Patterns.RingReach, t);
        }

        private readonly BossHazard Ring(int index, float clock, float t)
        {
            var gap = math.radians(Tuning.Patterns.GapDegrees);
            // Put the opening on the side with room to move, even when aimed at a corner.
            var angle = math.atan2(-PivotSide, Target.x < 0f ? 1f : -1f);
            var step = (2f * math.PI - gap) / RingSegments;
            var start = angle + gap * 0.5f + step * index;
            var radius = RingRadius(t);
            return new BossHazard(Pivot + Unit(start) * radius, Pivot + Unit(start + step) * radius, Tuning.BeamRadius, clock);
        }

        private readonly BossHazard Jaw(int index, float clock, float t)
        {
            var sign = index < JawSegments ? -1f : 1f;
            var half = Tuning.Patterns.JawHeight * 0.5f;
            var close = math.smoothstep(0f, 1f, math.sin(math.PI * t));
            var edge = sign * (Bounds.x - Tuning.BeamRadius * 2f);
            var middle = math.clamp(Target.x, -Bounds.x + half, Bounds.x - half);
            var centre = new float2(math.lerp(edge, middle + sign * Tuning.BeamRadius, close), Target.y);
            var tip = new float2(-sign * half * 0.5f, 0f);
            var bottom = centre - new float2(0f, half);
            var top = centre + new float2(0f, half);
            return (index % JawSegments) switch
            {
                0 => new BossHazard(bottom + tip, bottom, Tuning.BeamRadius, clock),
                1 => new BossHazard(bottom, top, Tuning.BeamRadius, clock),
                _ => new BossHazard(top, top + tip, Tuning.BeamRadius, clock),
            };
        }

        private readonly BossHazard Mine(int index, float clock)
        {
            var pattern = Tuning.Patterns;
            var elapsed = clock - MineDelay(index);
            if (elapsed < -Tuning.Warning || elapsed >= pattern.MineHold)
            {
                return default;
            }

            var centre = MineCentre(index);
            return new BossHazard(centre, centre, pattern.MineRadius, elapsed);
        }

        private readonly BossHazard Blade(int index, float clock, float t)
        {
            var pattern = Tuning.Patterns;
            var axis = Unit((index + 0.5f) * math.PI * 0.5f + RotorTurn * t);
            return new BossHazard(Pivot + axis * pattern.RotorHub, Pivot + axis * pattern.RotorRadius, Tuning.BeamRadius, clock);
        }

        private static float2 Unit(float angle)
        {
            math.sincos(angle, out var s, out var c);
            return new float2(c, s);
        }
    }
}
