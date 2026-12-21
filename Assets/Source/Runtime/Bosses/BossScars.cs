using BachAta.Effects;
using BachAta.Rendering;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal static class BossScars
    {
        internal static void Core(DynamicBuffer<ScarLoop> loops, in BossBody body, in BossJoint core, in BossSettings settings)
        {
            var loop = new ScarLoop { Tint = settings.Core.Tint, Life = settings.Heartbeat.ScarLife };
            var radius = settings.Core.Radius * body.Scale * core.Size * body.Heartbeat.Scale;
            Trace(loops, loop, core.Position, body.CoreAngle, radius, new BossOutline(body.Seed, settings.Core), default, false);
        }

        internal static void Fragment(DynamicBuffer<ScarLoop> loops, in BossFragment piece, in BossDebris debris,
            in BossSettings settings, in BossPlating plating)
        {
            var armor = piece.Role == BossRole.Frame;
            var module = settings.Module(piece.Role);
            var plate = armor ? new BossPlateShape(debris.Seed, piece.Kind, plating.Profile(piece.Kind)) : default;
            var lobe = armor ? default : new BossOutline(debris.Seed, module);
            var loop = new ScarLoop { Tint = armor ? plating.Tint : module.Tint, Life = debris.ScarLife };
            Trace(loops, loop, piece.Position, piece.Angle, piece.Size * (.5f * piece.Shrink), lobe, plate, armor);
        }

        internal static void Minion(DynamicBuffer<ScarLoop> loops, uint seed, in BossModule pod, float2 position,
            float2 velocity, float radius)
        {
            var loop = new ScarLoop { Tint = pod.Tint, Life = 1f };
            var lobe = new BossOutline(seed, pod).Offspring();
            Trace(loops, loop, position, math.atan2(velocity.y, velocity.x), radius, lobe, default, false);
        }

        private static void Trace(DynamicBuffer<ScarLoop> loops, ScarLoop loop, float2 centre, float angle,
            float2 radii, in BossOutline lobe, in BossPlateShape plate, bool armor)
        {
            if (loops.Length >= ScarMark.Capacity || loop.Life <= 0f)
            {
                return;
            }

            var rotation = float2x2.Rotate(angle);
            const int samples = 48;
            for (var i = 0; i < samples; i++)
            {
                var theta = i * (2f * math.PI / samples);
                var point = armor ? plate.Point(theta) : lobe.Point(theta);
                loop.Points.Add(centre + math.mul(rotation, radii * point));
            }

            loops.Add(loop);
        }
    }
}
