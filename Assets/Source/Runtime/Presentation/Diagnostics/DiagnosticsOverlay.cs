using System;
using System.Globalization;
using System.Text;
using BachAta.Benchmark;
using BachAta.Benchmark.Classic;
using BachAta.Simulation;
using TMPro;
using Unity.Burst;
using Unity.Entities;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace BachAta.Presentation.Diagnostics
{
    /// <summary>
    /// The benchmark of the ECS arena, from the cheat menu. "-benchmark" on a desktop player's
    /// command line (plus "-classic" for the GameObject version) runs it unattended, logs the table
    /// and quits; Tools/benchmark-windows.sh drives that.
    /// </summary>
    public class DiagnosticsOverlay : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private float warmupSeconds = 2f;
        [SerializeField] private float sampleSeconds = 5f;

        [Tooltip("A level averaging slower frames than this ends the run early.")]
        [SerializeField] private float giveUpMilliseconds = 250f;

        private World world;
        private EntityQuery gameState;

        internal bool Benchmarking { get; private set; }

        // The HUD prefab that carries this is instantiated after the world exists and is destroyed with the scene.
        private void Awake()
        {
            world = World.DefaultGameObjectInjectionWorld;
            gameState = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
        }

        private async Awaitable Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            if (Application.isEditor || Array.IndexOf(args, "-benchmark") < 0)
            {
                return;
            }

            try
            {
                // Unattended: the subscene may still be streaming, so wait for a playing round.
                while (!gameState.TryGetSingleton(out GameState state) || !state.IsPlaying)
                {
                    await Awaitable.NextFrameAsync();
                    destroyCancellationToken.ThrowIfCancellationRequested();
                }

                await RunBenchmark(Array.IndexOf(args, "-classic") >= 0, quitWhenDone: true);
            }
            catch (OperationCanceledException)
            {
                // Destroyed before the run started.
            }
        }

        private void OnDestroy()
        {
            if (world.IsCreated)
            {
                gameState.Dispose();
            }
        }

        // Each level runs on a fresh arena, warms up, then samples; the table goes to the log.
        internal async Awaitable RunBenchmark(bool classic, bool quitWhenDone)
        {
            if (Benchmarking)
            {
                return;
            }

            Benchmarking = true;
            IBenchmarkTarget target = null;
            var report = new StringBuilder();

            // Uncapped frames, so frame time is the cost of the work, not the display's refresh.
            var vSyncBefore = QualitySettings.vSyncCount;
            var frameRateBefore = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            try
            {
                target = classic ? new ClassicArenaTarget(world, PlayfieldHalfExtents()) : new EcsArenaTarget(world);
                report.Append("**").Append(target.Name).Append(" · ").Append(Platform()).Append("**\n\n");
                report.Append("| Stress | Objects | Frame |\n|---|---|---|\n");
                panel.SetActive(true);
                for (var level = 0; level <= Stress.MaxLevel; level++)
                {
                    if (!await MeasureLevel(target, level, report))
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                target?.Shutdown();
                QualitySettings.vSyncCount = vSyncBefore;
                Application.targetFrameRate = frameRateBefore;
                Benchmarking = false;
                if (panel != null)
                {
                    panel.SetActive(false);
                }
            }

            Debug.Log("[Benchmark]\n" + report);
            if (quitWhenDone)
            {
                Application.Quit();
            }
        }

        private static string Platform()
        {
            return Application.platform + " · " + JobsUtility.JobWorkerCount + " job workers · Burst " + (BurstCompiler.IsEnabled ? "on" : "off");
        }

        private static string Multiplier(int level)
        {
            return "×" + new Stress { Level = level }.Multiplier.ToString(CultureInfo.InvariantCulture);
        }

        // Fresh arena, warm-up, then sample. Returns false once a level is too slow to be worth going higher.
        private async Awaitable<bool> MeasureLevel(IBenchmarkTarget target, int level, StringBuilder report)
        {
            await target.Reset(level, destroyCancellationToken);
            statsText.SetText("BENCHMARK  " + target.Name + "  " + Multiplier(level) + "\n" + Platform());
            await Awaitable.WaitForSecondsAsync(warmupSeconds, destroyCancellationToken);

            var milliseconds = 0f;
            long objects = 0;
            var count = 0;
            var end = Time.unscaledTime + sampleSeconds;
            while (Time.unscaledTime < end)
            {
                // A token here would allocate a registration every frame, inside the measurement.
                await Awaitable.NextFrameAsync();
                destroyCancellationToken.ThrowIfCancellationRequested();
                milliseconds += Time.unscaledDeltaTime * 1000f;
                objects += target.CountObjects();
                count++;
            }

            count = Math.Max(count, 1);
            var average = milliseconds / count;
            report.Append("| ").Append(Multiplier(level))
                .Append(" | ").Append((objects / count).ToString("N0", CultureInfo.InvariantCulture))
                .Append(" | ").Append(average.ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms |\n");
            return average <= giveUpMilliseconds;
        }

        private Vector2 PlayfieldHalfExtents()
        {
            using var playfield = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Playfield>());
            return playfield.GetSingleton<Playfield>().HalfExtents;
        }
    }
}
