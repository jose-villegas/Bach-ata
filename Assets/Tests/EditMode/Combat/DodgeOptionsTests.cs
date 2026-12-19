using LunarDeploy.Combat;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Mathematics;

namespace LunarDeploy.Tests.Combat
{
    internal class DodgeOptionsTests
    {
        private static readonly float2 Limit = new(4f, 7.5f);

        [TestCase(0f, 0f, 17)]
        [TestCase(0f, -7.5f, 11)]
        [TestCase(-4f, -7.5f, 7)]
        [TestCase(-5f, 0f, 0)]
        public void Candidates_FitInsidePlayerBounds(float x, float y, int count)
        {
            var options = Options(new float2(x, y));
            Assert.That(math.countbits(options.Mask), Is.EqualTo(count));
        }

        [Test]
        public void Exclude_RespectsTangencyDuringReactionAndFarThreats()
        {
            // Binary fractions keep the touching point exact, even with constant folding.
            var options = DodgeOptions.Create(float2.zero, Limit, 9f, 3.5f, 0.125f, 0.15f, 0.4f);
            var initial = options.Mask;
            options.Exclude(new float2(20f), new float2(-3f), 0.65f);
            Assert.That(options.Mask, Is.EqualTo(initial));
            options.Exclude(new float2(0.75f, 0f), float2.zero, 0.625f);
            Assert.That(options.Mask, Is.Zero);
        }

        [Test]
        public void Exclude_FastIncomingCircleCanCrossDuringWait()
        {
            var options = Options(float2.zero);
            options.Exclude(new float2(6f, 0f), new float2(-50f, 0f), 0.09f);
            Assert.That(options.Mask, Is.Zero);
        }

        [TestCase(11.25f, false)]
        [TestCase(30f, true)]
        public void ScoutExperiment_ResolvesBothFormations(float firstAngle, bool foundDodge)
        {
            var options = Options(-Limit);
            foreach (var angle in new[] { firstAngle, 33.75f, 56.25f, 78.75f })
            {
                Fire(ref options, -Limit, math.radians(angle), 2.4f, EmitterPattern.Aimed);
            }

            Assert.That(options.Mask != 0, Is.EqualTo(foundDodge));
        }

        [Test]
        public void OverlappingVolleys_MeasureHowOftenTheLastSampledDodgeDisappears()
        {
            const int samples = 512;
            var random = Random.CreateFromIndex(1942);
            var lost = 0;
            var sparse = 0;
            var held = 0;
            for (var sample = 0; sample < samples; sample++)
            {
                var options = Options(-Limit);
                var guarded = options;
                var replay = options;
                for (var i = 0; i < 8; i++)
                {
                    var pattern = random.NextInt(4) switch
                    {
                        0 => EmitterPattern.Radial,
                        1 => EmitterPattern.Spiral,
                        _ => EmitterPattern.Aimed,
                    };
                    var before = options.Mask;
                    var angle = random.NextFloat(0f, math.PI / 2f);
                    var distance = random.NextFloat(1.6f, 3.5f);
                    Fire(ref options, -Limit, angle, distance, pattern);
                    var offset = new float2(math.cos(angle), math.sin(angle));
                    var origin = -Limit + distance * offset;
                    if (VolleyGuard.Accept(ref guarded, Gun(pattern), origin, -offset, 0.09f))
                    {
                        Fire(ref replay, -Limit, angle, distance, pattern);
                    }
                    else
                    {
                        held++;
                    }
                    if (before != 0 && options.Mask == 0)
                    {
                        lost++;
                        if (i < 2)
                        {
                            sparse++;
                        }
                    }
                }

                Assert.That(replay.Mask, Is.Not.Zero, $"Formation {sample}");
                Assert.That(guarded.Mask, Is.EqualTo(replay.Mask));
            }

            UnityEngine.Debug.Log($"Corner study: {sparse}/{samples} lost after two, {lost}/{samples} after eight, {held}/{8 * samples} held.");
            Assert.That(sparse, Is.EqualTo(43));
            Assert.That(lost, Is.EqualTo(371));
            Assert.That(held, Is.EqualTo(666));
        }

        private static DodgeOptions Options(float2 start)
        {
            return DodgeOptions.Create(start, Limit, 9f, 3.5f, 0.12f + 0.05f, 0.15f, 0.4f);
        }

        private static Emitter Gun(EmitterPattern pattern)
        {
            var (count, speed) = pattern switch
            {
                EmitterPattern.Radial => (14, 3f),
                EmitterPattern.Spiral => (5, 3.2f),
                _ => (3, 5.5f),
            };
            return new Emitter { Pattern = pattern, Count = count, BulletSpeed = speed, SpreadRadians = math.radians(20f) };
        }

        private static void Fire(ref DodgeOptions options, float2 player, float angle, float distance, EmitterPattern pattern)
        {
            var offset = new float2(math.cos(angle), math.sin(angle));
            var gun = Gun(pattern);
            for (var i = 0; i < gun.Count; i++)
            {
                var direction = EmitterPatterns.Direction(pattern, i, gun.Count, gun.SpreadRadians, 0f, -offset);
                options.Exclude(player + offset * distance, direction * gun.BulletSpeed, 0.09f);
            }
        }
    }
}
