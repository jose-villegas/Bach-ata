using System.Threading;
using UnityEngine;

namespace BachAta.Benchmark
{
    /// <summary>One implementation of <see cref="BenchmarkArena"/> that the benchmark can measure.</summary>
    public interface IBenchmarkTarget
    {
        string Name { get; }

        /// <summary>Clears everything and starts a fresh arena at <paramref name="level"/>'s multiplier.</summary>
        Awaitable Reset(int level, CancellationToken cancellation);

        /// <summary>Live objects: bullets, enemies and the player.</summary>
        int CountObjects();

        /// <summary>Removes the arena and restores anything changed for the run.</summary>
        void Shutdown();
    }
}
