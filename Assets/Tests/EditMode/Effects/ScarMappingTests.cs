using BachAta.Effects;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Tests.Effects
{
    internal class ScarMappingTests
    {
        // 11 x 11 points, 1 unit apart, centred on the origin.
        private static readonly Grid Flat = new() { Columns = 11, Rows = 11, Spacing = 1f, Origin = new float2(-5f, -5f) };

        [Test]
        public void TryToMeshUv_FlatGrid_IsTheColumnAndRow()
        {
            using var displacement = new NativeArray<float2>(121, Allocator.Temp);

            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, 0f), 1, out var uv), Is.True);

            Assert.That(uv.x, Is.EqualTo(5f / 11f).Within(1e-5f));
            Assert.That(uv.y, Is.EqualTo(5f / 11f).Within(1e-5f));
        }

        [Test]
        public void TryToMeshUv_WrapsShiftTheRow_SoAMarkStaysOnItsPatch()
        {
            using var displacement = new NativeArray<float2>(121, Allocator.Temp);
            var wrapped = Flat;
            wrapped.Wraps = 3;

            Assert.That(ScarMapping.TryToMeshUv(wrapped, displacement, float2.zero, 1, out var uv), Is.True);

            Assert.That(uv.y, Is.EqualTo((5f + 3f) / 11f).Within(1e-5f));
        }

        [Test]
        public void TryToMeshUv_PastAnyEdge_IsOff_SoItNeverWrapsOntoTheScreen()
        {
            using var displacement = new NativeArray<float2>(121, Allocator.Temp);

            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, 0f), 1, out _), Is.True);
            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(5f, 5f), 1, out _), Is.True, "the last point is on the mesh");
            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, 7f), 1, out _), Is.False, "above the top row, e.g. an enemy waiting to enter");
            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, -5.5f), 1, out _), Is.False);
            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(6f, 0f), 1, out _), Is.False);
        }

        [Test]
        public void TryToMeshUv_ADisplacedEdge_JudgesTheRestPoint_NotWhereItIsDrawn()
        {
            // Every point pushed up by 0.8: the top row is drawn at y = 5.8.
            var displacement = new NativeArray<float2>(121, Allocator.Temp);
            for (var i = 0; i < displacement.Length; i++)
            {
                displacement[i] = new float2(0f, 0.8f);
            }

            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, 5.5f), ScarMapping.SearchReach(Flat, displacement), out _), Is.True, "past the rest edge, but on the pushed-up mesh");
            Assert.That(ScarMapping.TryToMeshUv(Flat, displacement, new float2(0f, -4.5f), ScarMapping.SearchReach(Flat, displacement), out _), Is.False, "inside the rest edge, but the mesh has moved off it");
            displacement.Dispose();
        }

        [Test]
        public void TryMeshCell_AStronglyPushedPoint_IsFoundExactlyWhereItIsDrawn()
        {
            // One point shoved nearly half a square up and right, as a bullet wake or explosion does.
            var displacement = new NativeArray<float2>(121, Allocator.Temp);
            var pushed = 5 * 11 + 5;
            displacement[pushed] = new float2(0.45f, 0.4f);

            Assert.That(ScarMapping.TryMeshCell(Flat, displacement, new float2(0.45f, 0.4f), ScarMapping.SearchReach(Flat, displacement), out var cell), Is.True);
            Assert.That(cell.x, Is.EqualTo(5f).Within(1e-4f), "the drawn point maps back to its own column");
            Assert.That(cell.y, Is.EqualTo(5f).Within(1e-4f));
            displacement.Dispose();
        }

        [Test]
        public void TryMeshCell_InsideADisplacedTriangle_IsItsBarycentricBlend()
        {
            using var displacement = new NativeArray<float2>(121, Allocator.Temp);

            // Flat grid: world (0.25, 0.25) sits in square (5, 5), a quarter of the way along each side.
            Assert.That(ScarMapping.TryMeshCell(Flat, displacement, new float2(0.25f, 0.25f), 1, out var cell), Is.True);
            Assert.That(cell.x, Is.EqualTo(5.25f).Within(1e-4f));
            Assert.That(cell.y, Is.EqualTo(5.25f).Within(1e-4f));
        }

        [Test]
        public void TryMeshCell_ThePointPushedFarAway_IsStillFound_WithTheFramesReach()
        {
            // The whole grid shoved 3.3 squares right and 2.2 up: far outside any fixed ring.
            var displacement = new NativeArray<float2>(121, Allocator.Temp);
            for (var i = 0; i < displacement.Length; i++)
            {
                displacement[i] = new float2(3.3f, 2.2f);
            }

            var reach = ScarMapping.SearchReach(Flat, displacement);

            Assert.That(reach, Is.EqualTo(5), "ceil(|(3.3, 2.2)| = 3.97) + 1");
            Assert.That(ScarMapping.TryMeshCell(Flat, displacement, new float2(3.3f, 2.2f), reach, out var cell), Is.True);
            Assert.That(cell.x, Is.EqualTo(5f).Within(1e-4f), "the drawn (5, 5) maps back to itself");
            Assert.That(cell.y, Is.EqualTo(5f).Within(1e-4f));
            displacement.Dispose();
        }

        [Test]
        public void SearchReach_ARestingGrid_IsOneSquare_AndItIsCapped()
        {
            var displacement = new NativeArray<float2>(121, Allocator.Temp);
            Assert.That(ScarMapping.SearchReach(Flat, displacement), Is.EqualTo(1));

            displacement[0] = new float2(500f, 0f);
            Assert.That(ScarMapping.SearchReach(Flat, displacement), Is.EqualTo(16), "a runaway push never searches the whole grid");
            displacement.Dispose();
        }
    }
}
