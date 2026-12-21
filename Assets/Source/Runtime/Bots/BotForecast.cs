using System.Collections.Generic;
using BachAta.Bosses;
using Unity.Mathematics;

namespace BachAta.Bots
{
    // Sample the announced attack once per decision. All candidate dashes see the same shapes.
    internal sealed class BotForecast
    {
        private readonly List<Sample> samples = new();

        internal void Read(BotGlimpse view, float horizon, float step)
        {
            samples.Clear();
            if (view == null || (view.Arm.Intent < ArmIntent.Pin && !view.Special.Damaging && !view.Route.Diving))
            {
                return;
            }

            var steps = (int)math.ceil(horizon / step);
            for (var i = 1; i <= steps; i++)
            {
                var time = i * step;
                var ahead = view.Age + time;
                Arm(view.Arm, ahead, time);
                Special(view.Special, ahead, time);
                Dive(view, ahead, time);
            }
        }

        internal float Cost(in BotShip ship, float2 direction, float dash, float horizon, float berth, float hitCost)
        {
            var time = 0f;
            var point = ship.Position;
            var cost = 0f;
            foreach (var sample in samples)
            {
                if (time != sample.Time)
                {
                    time = sample.Time;
                    point = ship.At(direction, dash, time);
                }

                if (sample.Shape.Touches(point, ship.Radius + berth))
                {
                    // A later collision can still be corrected. Prefer an immediate bullet dodge.
                    var weight = horizon / (horizon + time);
                    if (sample.Shape.Touches(point, ship.Radius))
                    {
                        return hitCost * weight;
                    }

                    cost = math.max(cost, weight);
                }
            }

            return cost;
        }

        // A pickup inside a marked spot can make successive dashes alternate sides without ever escaping.
        internal static float2 SafeGoal(BotGlimpse view, in BotShip ship, float2 goal, in BotSkill skill)
        {
            goal = view.ThroughGap(ship, goal, skill.Berth);
            var room = ship.Radius + skill.Berth;
            goal = PastArm(view.Arm, view.Age, ship, goal, room, skill.WarningHorizon);
            ref var attack = ref view.Special;
            if (attack.Spent)
            {
                return goal;
            }

            return attack.Kind switch
            {
                SpecialKind.Tentacles => ThroughGate(attack, view.Age, ship.Position, goal, room),
                SpecialKind.ShockRing => ThroughRing(attack, view.Age, ship.Position, goal, room),
                SpecialKind.Mines => PastMines(attack, view.Age, ship, goal, room),
                _ => goal,
            };
        }

        private static float2 PastArm(in BossArm arm, float age, in BotShip ship, float2 goal, float room, float horizon)
        {
            var reach = arm.Action.Radius + room;
            if (arm.Intent < ArmIntent.Pin || arm.Spent || arm.UntilRelease <= age || arm.UntilContact > age + horizon
                || math.lengthsq(arm.Offset(goal)) >= reach * reach)
            {
                return goal;
            }

            var centre = ship.Position - arm.Offset(ship.Position);
            var side = new float2(centre.x > 0f ? -1f : 1f, 0f);
            var target = centre + math.normalizesafe(ship.Position - centre, side) * reach;
            return math.all(math.abs(target) <= ship.Limit) ? target : centre + side * reach;
        }

        private static float2 PastMines(in BossSpecial attack, float age, in BotShip ship, float2 goal, float room)
        {
            for (var i = 0; i < attack.Pieces; i++)
            {
                var mine = attack.Hazard(i);
                var reach = mine.Radius + room;
                if (mine.Radius <= 0f || mine.Elapsed + age >= attack.Tuning.Patterns.MineHold || math.distancesq(goal, mine.A) >= reach * reach)
                {
                    continue;
                }

                // Neighbouring blasts meet along the row. Leave it on the side with room.
                var side = ship.Position.y < mine.A.y ? -1f : 1f;
                var y = mine.A.y + side * reach;
                goal.y = math.abs(y) <= ship.Limit.y ? y : mine.A.y - side * reach;
            }

            return goal;
        }

        private static float2 ThroughRing(in BossSpecial attack, float age, float2 ship, float2 goal, float room)
        {
            var first = attack.Hazard(0, age);
            var centre = attack.Pivot;
            if (first.Radius <= 0f || math.distance(centre, ship) + room + first.Radius < math.distance(centre, first.A))
            {
                return goal;
            }

            // The two visible ends of the arc straddle the only exit.
            var last = attack.Hazard(attack.Pieces - 1, age);
            var exit = math.normalizesafe(first.A + last.B - 2f * centre);
            return centre + exit * math.distance(centre, attack.Target);
        }

        private static float2 ThroughGate(in BossSpecial attack, float age, float2 ship, float2 goal, float room)
        {
            var clearance = attack.Radius + room;
            for (var i = 0; i < attack.Mounts.Length; i += 2)
            {
                if (attack.Elapsed(i) < -attack.Tuning.Warning)
                {
                    break;
                }

                var left = attack.Segment(i, age, out _, out var a);
                var right = attack.Segment(i + 1, age, out _, out var b);
                if ((!left && !right) || a.y < ship.y - clearance)
                {
                    continue;
                }

                var low = left ? a.x + clearance : -attack.Bounds.x;
                var high = right ? b.x - clearance : attack.Bounds.x;
                goal.x = left && right ? (low + high) * .5f : math.clamp(goal.x, low, high);
                break;
            }

            return goal;
        }

        private void Arm(in BossArm arm, float ahead, float time)
        {
            if (arm.Intent >= ArmIntent.Pin && !arm.Spent && ahead >= arm.UntilContact && ahead < arm.UntilRelease)
            {
                var tip = new float2(0f, arm.HalfLength);
                samples.Add(new Sample(time, new BossHazard(arm.Target - tip, arm.Target + tip, arm.Action.Radius, 0f)));
            }
        }

        private void Special(in BossSpecial attack, float ahead, float time)
        {
            if (!attack.Damaging || attack.Spent || attack.Clock + ahead < 0f)
            {
                return;
            }

            if (attack.Pieces == 0)
            {
                Sweep(attack, ahead, time);
                return;
            }

            for (var i = 0; i < attack.Pieces; i++)
            {
                // Later mines have their own warnings. A player cannot see the whole sequence yet.
                if (attack.Kind == SpecialKind.Mines && attack.Hazard(i).Radius <= 0f)
                {
                    continue;
                }

                var piece = attack.Hazard(i, ahead);
                if (piece.Radius > 0f && piece.Elapsed >= 0f)
                {
                    samples.Add(new Sample(time, piece));
                }
            }
        }

        private void Sweep(in BossSpecial attack, float ahead, float time)
        {
            for (var i = 0; i < attack.Mounts.Length; i++)
            {
                if (attack.Elapsed(i) >= -attack.Tuning.Warning && attack.Contact(i, ahead)
                    && attack.Segment(i, ahead, out var a, out var b))
                {
                    samples.Add(new Sample(time, new BossHazard(a, b, attack.Radius, 0f)));
                }
            }
        }

        private void Dive(BotGlimpse view, float ahead, float time)
        {
            var route = view.Route;
            if (!route.Diving)
            {
                return;
            }

            var offset = route.DiveOffset(ahead) - route.Offset;
            foreach (var part in view.Threats)
            {
                if (part.IsBossPart)
                {
                    var centre = part.Position + offset;
                    samples.Add(new Sample(time, new BossHazard(centre, centre, part.Radius, 0f)));
                }
            }
        }

        private readonly struct Sample
        {
            internal readonly float Time;
            internal readonly BossHazard Shape;

            internal Sample(float time, BossHazard shape)
            {
                Time = time;
                Shape = shape;
            }
        }
    }
}
