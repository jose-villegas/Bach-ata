using BachAta.Combat;
using BachAta.Looms;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Combat
{
    internal class DodgePathTests
    {
        [TestCase(-3f, 0f, 1f, false)]
        [TestCase(0f, 0f, 1f, false)]
        [TestCase(3f, 0f, 1f, true)]
        [TestCase(2f, -5f, 1f, false)]
        [TestCase(2f, 0f, 0.1f, false)]
        [TestCase(2f, 0f, 0.9f, true)]
        public void Fold_CrossingRespectsLaunchTimeAndGap(float x, float speed, float age, bool collision)
        {
            var fold = new LoomFold
            {
                Centre = new float2(2f, 2f), Age = age, Side = 1f, Speed = 4f,
                Settings = new LoomSettings { Warning = 1f, Sweep = 3.9f, CoreRadius = 0.58f, GapWidth = 2f, HalfThickness = 0.1f }
            };
            var path = new DodgePath(new float2(x, 0f), new float2(speed, 0f), 0.1f, 0.7f);
            Assert.That(path.Crosses(fold, 0.12f), Is.EqualTo(collision));
        }

        [TestCase(30f, 9, 0.063076f)]
        [TestCase(30f, 11, -0.014464f)]
        [TestCase(11.25f, 0, -0.075288f)]
        public void ScoutExperiment_MatchesContinuousClearance(float firstAngle, int waitTicks, float expected)
        {
            var start = new float2(-4f, -7.5f);
            var path = new DodgePath(start, new float2(9f, 0f), waitTicks / 60f, 0.4f);
            var closest = float.MaxValue;
            foreach (var angle in new[] { firstAngle, 33.75f, 56.25f, 78.75f })
            {
                var radial = math.float2(math.cos(math.radians(angle)), math.sin(math.radians(angle)));
                for (var i = 0; i < 3; i++)
                {
                    var direction = EmitterPatterns.Direction(EmitterPattern.Aimed, i, 3, math.radians(20f), 0f, -radial);
                    closest = math.min(closest, path.SeparationSq(start + 2.4f * radial, 5.5f * direction));
                }
            }

            Assert.That(math.sqrt(closest) - 0.12f - 0.09f, Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void Separation_CatchesCrossingDuringWait()
        {
            var path = new DodgePath(float2.zero, new float2(0f, 9f), 0.15f, 0.4f);
            Assert.That(path.SeparationSq(new float2(0.5f, 0f), new float2(-5f, 0f)), Is.Zero.Within(1e-6f));
        }

        [Test]
        public void Separation_ParallelMotionKeepsInitialDistance()
        {
            var velocity = new float2(4f, -2f);
            var path = new DodgePath(float2.zero, velocity, 0f, 1f);
            Assert.That(path.SeparationSq(new float2(3f, 4f), velocity), Is.EqualTo(25f));
        }

        [Test]
        public void DelayBeyondWindow_StopsPredictionAtHorizon()
        {
            var path = new DodgePath(float2.zero, new float2(1f, 0f), 2f, 1f);
            Assert.That(path.End, Is.EqualTo(float2.zero));
            Assert.That(path.SeparationSq(new float2(2f, 0f), new float2(-1f, 0f)), Is.EqualTo(1f));
        }
    }
}
