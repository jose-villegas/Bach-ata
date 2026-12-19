using Unity.Collections;
using Unity.Mathematics;

namespace LunarDeploy.Worms
{
    /// <summary>
    /// The worm's shapes and motions as plain functions. Its path starts as an Archimedean spiral
    /// (distance out = b × angle) from the hole's centre to its rim: equal angle steps put links
    /// closer together toward the centre in step with how far out they are, and a link's size goes
    /// with its distance too, so the chain keeps its proportions as it winds down into the hole.
    /// Past the rim the path is the head's trail, links a rim's step apart at full size.
    /// </summary>
    internal static class WormMath
    {
        // Below these the released hole is flat and still to the eye.
        private const float SettledStrength = 0.002f;
        private const float SettledVelocity = 0.02f;

        /// <summary>The spiral's angle at its rim, after its <paramref name="turns"/> from the centre.</summary>
        internal static float SpiralEnd(float turns)
        {
            return 2f * math.PI * turns;
        }

        /// <summary>
        /// A point <paramref name="theta"/> radians along the spiral from the centre, turned by
        /// <paramref name="spin"/>, relative to the hole's centre; and the way the spiral runs there.
        /// </summary>
        internal static float2 SpiralPoint(float theta, float rim, float turns, float spin, out float heading)
        {
            var distance = rim * theta / SpiralEnd(turns);
            math.sincos(theta + spin, out var sin, out var cos);

            // d/dθ of θ(cos, sin)(θ + spin), up to the spiral's scale.
            heading = math.atan2(sin + theta * cos, cos - theta * sin);
            return distance * new float2(cos, sin);
        }

        /// <summary>
        /// How far the spiral turns while the head winds <paramref name="emerged"/> radians along it:
        /// it turns with the head's progress, not with time, so it has always turned the same by the rim.
        /// </summary>
        internal static float SpinFor(float emerged, float spinRate, float emergeRate)
        {
            return spinRate * emerged / emergeRate;
        }

        /// <summary>
        /// The spin a hole starts with for its head to leave the rim heading <paramref name="exit"/>:
        /// at the rim the spiral runs <c>end + spin + atan(end)</c>, and winding out turns it by
        /// <see cref="SpinFor"/> the whole spiral.
        /// </summary>
        internal static float StartSpin(float exit, float turns, float spinRate, float emergeRate)
        {
            var end = SpiralEnd(turns);
            return exit - end - math.atan(end) - SpinFor(end, spinRate, emergeRate);
        }

        /// <summary>
        /// Where along the path a link sits: the head as far as it has come, each link one step
        /// behind the one before. At 0 or below it is still down in the hole; past
        /// <see cref="SpiralEnd"/> it is out, on the trail.
        /// </summary>
        internal static float LinkTheta(float emerged, int index, float step)
        {
            return emerged - index * step;
        }

        /// <summary>
        /// A point <paramref name="distance"/> along a trail, between the two points either side of
        /// it, and the way the trail runs there. Before the trail's first point, the first point.
        /// </summary>
        internal static float2 TrailPoint(NativeArray<WormTrail> trail, float distance, out float heading)
        {
            heading = 0f;
            if (trail.Length == 0)
            {
                return float2.zero;
            }

            if (trail.Length == 1)
            {
                return trail[0].Position;
            }

            // The last point at or before the distance, by bisection: trails run to hundreds of points.
            var low = 0;
            var high = trail.Length - 2;
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (trail[middle].Distance <= distance)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            var from = trail[low];
            var to = trail[low + 1];
            var span = to.Position - from.Position;
            heading = math.atan2(span.y, span.x);
            var along = math.saturate((distance - from.Distance) / math.max(to.Distance - from.Distance, 1e-6f));
            return from.Position + span * along;
        }

        /// <summary>How long a wave takes to make up a missing worm, <paramref name="progress"/> of the way through it (0 to 1): the first interval shortening to the last.</summary>
        internal static float WaveInterval(float progress, float first, float last)
        {
            return math.lerp(first, last, math.saturate(progress));
        }

        /// <summary>The worms a wave keeps alive, <paramref name="progress"/> of the way through it: the first count rising to the last.</summary>
        internal static int WaveWorms(float progress, int first, int last)
        {
            return (int)math.round(math.lerp(first, last, math.saturate(progress)));
        }

        /// <summary>The spacing of the places a hole may open at, in units.</summary>
        internal const float PlaceStep = 0.5f;

        /// <summary>How much nearer its neighbours than the best a new hole may open, for variety, in units.</summary>
        internal const float PlaceSlack = 0.5f;

        /// <summary>The longest a worm's links take to burst, head to tail, in seconds.</summary>
        internal const float LongestBurst = 3f;

        /// <summary>Seconds between one link's burst and the next: <paramref name="interval"/>, closer for a worm too long to burst in <see cref="LongestBurst"/>.</summary>
        internal static float BurstInterval(int links, float interval)
        {
            return math.min(interval, LongestBurst / math.max(links, 1));
        }

        /// <summary>
        /// Whether a worm needs another link: its last one has come out of the centre (or it has
        /// none yet), and it is still short of <paramref name="maxLinks"/>.
        /// </summary>
        internal static bool Grows(float emerged, int links, float step, int maxLinks)
        {
            return links < maxLinks && (links == 0 || LinkTheta(emerged, links - 1, step) > 0f);
        }

        /// <summary>
        /// The nearest a worm comes to <paramref name="point"/>: its hole's <paramref name="rim"/>, and
        /// its trail back from the head to <paramref name="tail"/>, the trail distance of its last link
        /// out on the field (the rest of the trail is path the body has left).
        /// </summary>
        internal static float Nearest(float2 point, float2 hole, float rim, NativeArray<WormTrail> trail, float tail)
        {
            var nearest = math.max(math.distance(point, hole) - rim, 0f);
            for (var i = trail.Length - 1; i >= 0; i--)
            {
                nearest = math.min(nearest, math.distance(point, trail[i].Position));
                if (trail[i].Distance <= tail)
                {
                    break;
                }
            }

            return nearest;
        }

        /// <summary>A link's scale at a place on the spiral: full at the rim, none at the centre.</summary>
        internal static float LinkScale(float theta, float turns, float fullScale)
        {
            return fullScale * math.saturate(theta / SpiralEnd(turns));
        }

        /// <summary>The hole's strength while it opens: eased from flat to its depth, never jumping.</summary>
        internal static float OpenStrength(float age, float openTime, float depth)
        {
            return depth * math.smoothstep(0f, openTime, age);
        }

        /// <summary>
        /// One step of the release: a damped spring pulling the strength to 0. Damped under critical,
        /// it overshoots, so the hole springs up into a bulge before it settles flat.
        /// </summary>
        internal static void ReleaseStep(ref float strength, ref float velocity, float deltaTime, float stiffness, float dampingRatio)
        {
            var damping = 2f * dampingRatio * math.sqrt(stiffness);
            velocity += (-stiffness * strength - damping * velocity) * deltaTime;
            strength += velocity * deltaTime;
        }

        internal static bool Settled(float strength, float velocity)
        {
            return math.abs(strength) < SettledStrength && math.abs(velocity) < SettledVelocity;
        }

        /// <summary>The grid's swirl at a strength: in step with the depth, and wound the same way as the worm.</summary>
        internal static float Twist(float strength, float depth, float twist)
        {
            // The worm's spiral runs anticlockwise going out; a negative grid twist winds lines the same way.
            return depth == 0f ? 0f : -twist * strength / depth;
        }

        /// <summary>
        /// Which way a worm's head should turn: away from the edges of <paramref name="bounds"/> (half
        /// extents it stays within) once it is within <paramref name="lookAhead"/> of one, and away
        /// from any other head closer than half again the separation. Zero when nothing is near.
        /// </summary>
        internal static float2 Avoid(float2 position, float2 bounds, float lookAhead, NativeArray<float2> heads, int self, float separation)
        {
            var steer = float2.zero;
            var room = bounds - math.abs(position);
            steer -= math.sign(position) * math.saturate(1f - room / math.max(lookAhead, 1e-3f));

            var reach = separation * 1.5f;
            for (var i = 0; i < heads.Length; i++)
            {
                var away = position - heads[i];
                var distance = math.length(away);
                if (i == self || distance >= reach || distance < 1e-4f)
                {
                    continue;
                }

                steer += away / distance * (2f * (1f - distance / reach));
            }

            return steer;
        }

        /// <summary>A heading turned toward another by at most <paramref name="maxStep"/>, the short way round.</summary>
        internal static float TurnToward(float heading, float target, float maxStep)
        {
            var difference = math.atan2(math.sin(target - heading), math.cos(target - heading));
            return heading + math.clamp(difference, -maxStep, maxStep);
        }

        /// <summary>
        /// Where a new hole can open: a place on a grid about <see cref="PlaceStep"/> apart between
        /// <paramref name="min"/> and <paramref name="max"/>, at least the separation from every hole
        /// and the clearance from the player, as far out toward the edges and corners as there is
        /// room for give or take <see cref="PlaceSlack"/>, at random among those. Out at the edges
        /// they leave the middle for more: a wave's five fit only around the edges and in the middle.
        /// False when the field has no such room.
        /// </summary>
        internal static bool TryPlace(ref Random random, float2 min, float2 max, NativeArray<float2> holes, float separation, float2 player, float clearance, out float2 position)
        {
            max = math.max(min, max);
            var middle = (min + max) * 0.5f;
            var cells = (int2)math.floor((max - min) / PlaceStep) + 1;
            var best = -1f;
            for (var y = 0; y < cells.y; y++)
            {
                for (var x = 0; x < cells.x; x++)
                {
                    best = math.max(best, PlaceScore(Cell(min, max, cells, x, y), middle, holes, separation, player, clearance));
                }
            }

            position = float2.zero;
            if (best < 0f)
            {
                return false;
            }

            // One of the near-best, each as likely: one pass, keeping each with a chance of one in those seen.
            var seen = 0;
            for (var y = 0; y < cells.y; y++)
            {
                for (var x = 0; x < cells.x; x++)
                {
                    var cell = Cell(min, max, cells, x, y);
                    if (PlaceScore(cell, middle, holes, separation, player, clearance) >= best - PlaceSlack && random.NextInt(++seen) == 0)
                    {
                        position = cell;
                    }
                }
            }

            return true;
        }

        // Spread over the whole box, both edges included.
        private static float2 Cell(float2 min, float2 max, int2 cells, int x, int y)
        {
            var along = new float2(cells.x > 1 ? x / (cells.x - 1f) : 0.5f, cells.y > 1 ? y / (cells.y - 1f) : 0.5f);
            return math.lerp(min, max, along);
        }

        // How far out from the middle of the box; below zero where a hole can't open.
        private static float PlaceScore(float2 candidate, float2 middle, NativeArray<float2> holes, float separation, float2 player, float clearance)
        {
            if (math.distance(candidate, player) < clearance)
            {
                return -1f;
            }

            foreach (var hole in holes)
            {
                if (math.distance(candidate, hole) < separation)
                {
                    return -1f;
                }
            }

            return math.distance(candidate, middle);
        }
    }
}
