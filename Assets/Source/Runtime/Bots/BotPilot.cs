using System.Collections.Generic;
using Unity.Mathematics;

namespace BachAta.Bots
{
    /// <summary>
    /// A bot's hand. Always firing, it heads for a pickup worth having, else the bottom of the field
    /// under the lowest enemy ahead. Each frame it plans: it tries moves (a dash in one of sixteen
    /// directions, short, longer or all the way, or holding still), plays each threat it sees
    /// forward along its path for its horizon, and takes the move that keeps the widest berth,
    /// ending nearest its goal. The skill's hand then follows that move at its sharpness, with its
    /// wobble and lapses. The result is a drag target, which the ship flies to at full speed.
    /// </summary>
    internal sealed class BotPilot
    {
        private const int Directions = 16;
        private const float PlanStep = 0.05f;
        private const float HitCost = 40f;
        private const float GoalCost = 0.12f;
        private const float MoveCost = 0.05f;
        private const float EdgeRoom = 1.2f;
        private const float EdgeCost = 0.6f;
        private const float HomeHeight = -0.72f;
        private const float ChaseCeiling = 0.6f;
        private const float PowerBias = 3f;
        private const float WobbleRate = 0.7f;

        // Dashes as a fraction of the horizon: a sidestep, a step, and all the way.
        private static readonly float[] Dashes = { 0.15f, 0.4f, 1f };

        private readonly BotSkill skill;
        private readonly List<BotThreat> near = new();
        private readonly BotForecast forecast = new();
        private Random random;
        private float2 heading;
        private float clock;
        private float lapseUntil;
        private float nextLapseAt;

        internal BotPilot(BotSkill skill, uint seed)
        {
            this.skill = skill;
            random = Random.CreateFromIndex(seed);
            nextLapseAt = NextLapse();
        }

        /// <summary>Where the bot drags the ship to this frame, given what it has seen.</summary>
        internal float2 Steer(in BotShip ship, float2 halfExtents, IReadOnlyList<BotThreat> threats, IReadOnlyList<BotPickup> pickups,
            float deltaTime, BotGlimpse view = null)
        {
            clock += deltaTime;
            if (Lapsing())
            {
                return ship.Position + heading;
            }

            var goal = TryBestPickup(ship.Position, halfExtents, pickups, out var pickup) ? pickup : Hunt(ship.Position, halfExtents, threats);
            if (view != null)
            {
                goal = BotForecast.SafeGoal(view, ship, goal, skill);
            }

            forecast.Read(view, skill.WarningHorizon, PlanStep);
            Gather(ship.Position, threats, view != null && view.Route.Diving);
            var wanted = Plan(ship, goal) - ship.Position + Wobble() * skill.Wobble;
            heading = math.lerp(wanted, heading, math.exp(-skill.Sharpness * deltaTime));
            return ship.Position + heading;
        }

        /// <summary>
        /// How bad a move is: the threats' paths against the ship's (dashing along <paramref name="direction"/>
        /// for <paramref name="dash"/> seconds, then holding), over <paramref name="horizon"/> seconds;
        /// a hit costs most, closer than the berth costs more the closer and the sooner. Then how far
        /// it ends from the goal, how hemmed in by the edges, and how far it went.
        /// </summary>
        internal static float Cost(in BotShip ship, float2 direction, float dash, float2 goal, IReadOnlyList<BotThreat> threats, float horizon, float berth)
        {
            var cost = 0f;
            var position = ship.Position;
            var steps = math.max(1, (int)math.ceil(horizon / PlanStep));
            for (var step = 1; step <= steps; step++)
            {
                var time = step * PlanStep;
                position = ship.At(direction, dash, time);
                var sooner = 1f - 0.5f * time / (steps * PlanStep);
                foreach (var threat in threats)
                {
                    var contact = threat.ThreadSide != 0f ? ship.Radius : ship.Radius + threat.Radius;
                    var reach = contact + berth;
                    var distanceSq = threat.DistanceSq(position, time);
                    if (distanceSq >= reach * reach)
                    {
                        continue;
                    }

                    var gap = math.sqrt(distanceSq) - contact;
                    var close = berth > 0f ? 1f - math.max(gap, 0f) / berth : 1f;
                    cost += sooner * (close * close + (gap < 0f ? HitCost : 0f));
                }
            }

            var room = math.cmin(ship.Limit - math.abs(position));
            cost += EdgeCost * math.max(0f, 1f - room / EdgeRoom);
            return cost + GoalCost * math.distance(position, goal) + MoveCost * dash;
        }

        // The cheapest move's end: where the ship is dragged to.
        private float2 Plan(in BotShip ship, float2 goal)
        {
            var best = ship.Position;
            var bestCost = Score(ship, float2.zero, 0f, goal);
            for (var i = 0; i < Directions; i++)
            {
                math.sincos(2f * math.PI * i / Directions, out var sin, out var cos);
                var direction = new float2(cos, sin);
                foreach (var fraction in Dashes)
                {
                    var dash = fraction * skill.Horizon;
                    var cost = Score(ship, direction, dash, goal);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = ship.At(direction, dash, dash);
                    }
                }
            }

            return best;
        }

        private float Score(in BotShip ship, float2 direction, float dash, float2 goal)
        {
            return Cost(ship, direction, dash, goal, near, skill.Horizon, skill.Berth)
                + forecast.Cost(ship, direction, dash, skill.Horizon, skill.Berth, HitCost);
        }

        private void Gather(float2 ship, IReadOnlyList<BotThreat> threats, bool diving)
        {
            near.Clear();
            var sightSq = skill.SightRadius * skill.SightRadius;
            foreach (var threat in threats)
            {
                // The forecast already moves the diving modules along their marked paths.
                if (!(diving && threat.IsBossPart) && threat.DistanceSq(ship, 0f) <= sightSq)
                {
                    near.Add(threat);
                }
            }
        }

        // A lapse carries the hand on as it was: no new look, no correction.
        private bool Lapsing()
        {
            if (skill.LapseInterval <= 0f)
            {
                return false;
            }

            if (clock >= nextLapseAt)
            {
                lapseUntil = clock + skill.LapseSeconds;
                nextLapseAt = lapseUntil + NextLapse();
            }

            return clock < lapseUntil;
        }

        // Lapses come at random, on average one per interval.
        private float NextLapse()
        {
            return skill.LapseInterval > 0f ? -math.log(1f - random.NextFloat()) * skill.LapseInterval : float.MaxValue;
        }

        private float2 Wobble()
        {
            var t = clock * WobbleRate;
            return new float2(noise.snoise(new float2(t, 17.3f)), noise.snoise(new float2(41.9f, t)));
        }

        // The nearest pickup in reach and low enough to fetch, power counting as a few units closer.
        private bool TryBestPickup(float2 ship, float2 halfExtents, IReadOnlyList<BotPickup> pickups, out float2 best)
        {
            var bestScore = float.MaxValue;
            best = default;
            foreach (var pickup in pickups)
            {
                var distance = math.distance(ship, pickup.Position);
                var inReach = distance <= skill.PickupReach && pickup.Position.y < ChaseCeiling * halfExtents.y && pickup.Position.y > -halfExtents.y;
                var score = distance - (pickup.IsPower ? PowerBias : 0f);
                if (inReach && score < bestScore)
                {
                    bestScore = score;
                    best = pickup.Position;
                }
            }

            return bestScore < float.MaxValue;
        }

        // Home, along the bottom, drifting under the lowest enemy ahead.
        private float2 Hunt(float2 ship, float2 halfExtents, IReadOnlyList<BotThreat> threats)
        {
            var goal = new float2(math.sin(clock * 0.9f) * halfExtents.x * 0.7f, HomeHeight * halfExtents.y);
            var lowest = float.MaxValue;
            var under = goal.x;
            foreach (var threat in threats)
            {
                var position = threat.Position;
                if (!threat.IsBullet && threat.ThreadSide == 0f && position.y > ship.y + 1f && position.y < lowest && math.abs(position.x) < halfExtents.x)
                {
                    lowest = position.y;
                    under = position.x;
                }
            }

            goal.x = math.lerp(goal.x, under, 0.7f);
            return goal;
        }
    }

    /// <summary>The ship as the bot flies it: where it is, its full speed, how far it can go each way from the middle, and its hitbox.</summary>
    internal readonly struct BotShip
    {
        public readonly float2 Position;
        public readonly float Speed;
        public readonly float2 Limit;
        public readonly float Radius;

        public BotShip(float2 position, float speed, float2 limit, float radius)
        {
            Position = position;
            Speed = speed;
            Limit = limit;
            Radius = radius;
        }

        internal float2 At(float2 direction, float dash, float time)
        {
            return math.clamp(Position + direction * (Speed * math.min(time, dash)), -Limit, Limit);
        }
    }

    internal readonly struct BotPickup
    {
        public readonly float2 Position;
        public readonly bool IsPower;

        public BotPickup(float2 position, bool isPower)
        {
            Position = position;
            IsPower = isPower;
        }
    }
}
