using BachAta.Bosses;
using BachAta.Looms;
using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Combat
{
    /// <summary>
    /// A shortlist of real inputs: wait in place, then stay or hold one of eight directions
    /// at normal or focus speed. An empty set says nothing about turns or earlier reactions.
    /// </summary>
    internal struct DodgeOptions
    {
        private FixedList512Bytes<DodgePath> paths;
        private float2 start;
        private float horizon;
        private float travel;
        private float radius;

        internal uint Mask { get; private set; }

        internal static DodgeOptions Create(float2 start, float2 limit, float speed, float focusSpeed,
            float radius, float delay, float horizon)
        {
            var options = new DodgeOptions
            {
                start = start,
                horizon = horizon,
                radius = radius,
                travel = math.max(speed, focusSpeed) * horizon,
            };
            options.Add(float2.zero, limit, delay);
            for (var y = -1; y <= 1; y++)
            {
                for (var x = -1; x <= 1; x++)
                {
                    if (x != 0 || y != 0)
                    {
                        var direction = math.normalize(new float2(x, y));
                        options.Add(direction * speed, limit, delay);
                        options.Add(direction * focusSpeed, limit, delay);
                    }
                }
            }

            return options;
        }

        /// <summary>Remove inputs that touch this moving circle. All positions share the same time origin.</summary>
        internal void Exclude(float2 position, float2 velocity, float obstacleRadius)
        {
            var reach = radius + obstacleRadius;
            var distance = travel + math.length(velocity) * horizon + reach;
            if (Mask == 0 || math.distancesq(position, start) > distance * distance)
            {
                return;
            }

            for (var bits = Mask; bits != 0; bits &= bits - 1)
            {
                var index = math.tzcnt(bits);
                if (paths[index].SeparationSq(position, velocity) <= reach * reach)
                {
                    Mask &= ~(1u << index);
                }
            }
        }

        internal void Exclude(in LoomFold fold)
        {
            if (fold.Spent || fold.Age + horizon < fold.Settings.Warning)
            {
                return;
            }

            for (var bits = Mask; bits != 0; bits &= bits - 1)
            {
                var index = math.tzcnt(bits);
                if (paths[index].Crosses(fold, radius))
                {
                    Mask &= ~(1u << index);
                }
            }
        }

        internal void Exclude(in BossArm arm)
        {
            if (arm.Intent < ArmIntent.Pin || arm.Spent || arm.UntilContact > horizon || arm.UntilRelease <= 0f)
            {
                return;
            }

            for (var bits = Mask; bits != 0; bits &= bits - 1)
            {
                var index = math.tzcnt(bits);
                if (paths[index].Crosses(arm, radius))
                {
                    Mask &= ~(1u << index);
                }
            }
        }

        internal void Exclude(in BossSpecial special)
        {
            if (special.Kind is not (SpecialKind.Laser or SpecialKind.Tentacles) || special.Spent || special.Clock < -horizon)
            {
                return;
            }

            for (var bits = Mask; bits != 0; bits &= bits - 1)
            {
                var index = math.tzcnt(bits);
                if (paths[index].Crosses(special, radius))
                {
                    Mask &= ~(1u << index);
                }
            }
        }

        private void Add(float2 velocity, float2 limit, float delay)
        {
            var path = new DodgePath(start, velocity, delay, horizon);
            // Both endpoints must fit. Sliding along a wall would need a second segment.
            if (math.all(math.abs(start) <= limit) && math.all(math.abs(path.End) <= limit))
            {
                Mask |= 1u << paths.Length;
                paths.Add(path);
            }
        }
    }
}
