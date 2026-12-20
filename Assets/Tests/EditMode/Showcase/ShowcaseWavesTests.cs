using System.Collections.Generic;
using BachAta.Showcase;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Showcase
{
    internal class ShowcaseWavesTests
    {
        private static readonly float2 Half = new(4.5f, 8f);

        [Test]
        public void Formation_EveryOne_EntersFromOffscreen_HeadingInAndDown()
        {
            for (var index = 0; index < ShowcaseWaves.Formations; index++)
            {
                var placements = new List<ShowcasePlacement>();

                ShowcaseWaves.Formation(index, Half, placements);

                Assert.That(placements.Count, Is.GreaterThan(0), $"formation {index}");
                foreach (var placement in placements)
                {
                    var outside = placement.Position.y > Half.y || math.abs(placement.Position.x) > Half.x;
                    Assert.That(outside, Is.True, $"formation {index} pops in on screen at {placement.Position}");
                    Assert.That(math.length(placement.Direction), Is.EqualTo(1f).Within(1e-4f));
                    Assert.That(placement.Direction.y, Is.LessThan(0f));
                    Assert.That(placement.Direction.x * placement.Position.x, Is.LessThanOrEqualTo(0f), "a flank heads inward");
                }
            }
        }

        [Test]
        public void Refill_FlanksFromBothSides_AmongRows_AllEnteringFromOffscreen()
        {
            var flankSides = new HashSet<float>();
            var rows = 0;
            for (var index = 0; index < 4 * ShowcaseWaves.Formations; index++)
            {
                var placements = new List<ShowcasePlacement>();

                ShowcaseWaves.Refill(index, Half, 6, placements);

                Assert.That(placements.Count, Is.GreaterThan(0), $"refill {index}");
                foreach (var placement in placements)
                {
                    var flank = math.abs(placement.Position.x) > Half.x;
                    Assert.That(flank || placement.Position.y > Half.y, Is.True, $"refill {index} pops in on screen at {placement.Position}");
                    Assert.That(placement.Direction.y, Is.LessThan(0f));
                    if (flank)
                    {
                        flankSides.Add(math.sign(placement.Position.x));
                    }
                    else
                    {
                        rows++;
                    }
                }
            }

            Assert.That(flankSides, Is.EquivalentTo(new[] { -1f, 1f }));
            Assert.That(rows, Is.GreaterThan(0));
        }
    }
}
