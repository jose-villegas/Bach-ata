using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using BachAta.Benchmark;
using BachAta.Benchmark.Classic;
using BachAta.Combat;
using BachAta.Simulation;
using TMPro;
using Unity.Burst;
using Unity.Entities;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace BachAta.Presentation.Diagnostics
{
    /// <summary>
    /// Stats overlay and stress controls: [I] shows frame time and entity counts, [B] cycles the
    /// <see cref="Stress"/> level, [P] benchmarks the ECS arena, in the Editor and builds with checks only: under
    /// stress nothing hurts the ship. "-benchmark" on a desktop player's
    /// command line (plus "-classic" for the GameObject version) runs it unattended, logs the table
    /// and quits; Tools/benchmark-windows.sh drives that. Its one write into the simulation is the
    /// Stress singleton.
    /// </summary>
    public class DiagnosticsOverlay : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private float refreshSeconds = 0.5f;
        [SerializeField] private float warmupSeconds = 2f;
        [SerializeField] private float sampleSeconds = 5f;

        [Tooltip("A level averaging slower frames than this ends the run early.")]
        [SerializeField] private float giveUpMilliseconds = 250f;

        private readonly StringBuilder text = new();

        private InputAction toggle;
        private InputAction cycle;
        private InputAction benchmark;
        private World world;
        private EntityQuery gameState;
        private EntityQuery stressQuery;
        private EntityQuery bullets;
        private EntityQuery enemies;
        private bool visible;
        private bool benchmarking;
        private float frameMilliseconds;
        private int frames;
        private float nextRefresh;

        // The HUD prefab that carries this is instantiated after the world exists and is destroyed with the scene.
        private void Awake()
        {
            world = World.DefaultGameObjectInjectionWorld;
            var entityManager = world.EntityManager;
            gameState = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            stressQuery = entityManager.CreateEntityQuery(ComponentType.ReadWrite<Stress>());
            bullets = entityManager.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new[] { ComponentType.ReadOnly<EnemyBulletTag>(), ComponentType.ReadOnly<PlayerBulletTag>() },
            });
            enemies = entityManager.CreateEntityQuery(ComponentType.ReadOnly<EnemyTag>());
        }

        private void OnEnable()
        {
            ListenToKeys();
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

        private void Update()
        {
            frameMilliseconds += Time.unscaledDeltaTime * 1000f;
            frames++;
            if (benchmarking || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + refreshSeconds;
            var shown = visible || StressLevel() > 0;
            panel.SetActive(shown);
            if (shown)
            {
                Describe();
                statsText.SetText(text);
            }

            frameMilliseconds = 0f;
            frames = 0;
        }

        private void OnDisable()
        {
            toggle?.Dispose();
            cycle?.Dispose();
            benchmark?.Dispose();
        }

        private void OnDestroy()
        {
            if (world.IsCreated)
            {
                gameState.Dispose();
                stressQuery.Dispose();
                bullets.Dispose();
                enemies.Dispose();
            }
        }

        private static InputAction Key(string binding, Action onPress)
        {
            var action = new InputAction(binding: binding);
            action.performed += _ => onPress();
            action.Enable();
            return action;
        }

        private static string Platform()
        {
            return Application.platform + " · " + JobsUtility.JobWorkerCount + " job workers · Burst " + (BurstCompiler.IsEnabled ? "on" : "off");
        }

        private static string Multiplier(int level)
        {
            return "×" + new Stress { Level = level }.Multiplier.ToString(CultureInfo.InvariantCulture);
        }

        // The call is compiled out of a Release build, so players have no such keys.
        [Conditional("UNITY_ENABLE_CHECKS")]
        private void ListenToKeys()
        {
            toggle = Key("<Keyboard>/i", () => visible = !visible);
            cycle = Key("<Keyboard>/b", CycleStress);
            benchmark = Key("<Keyboard>/p", () => _ = RunBenchmark(classic: false, quitWhenDone: false));
        }

        // Each level runs on a fresh arena, warms up, then samples; the table goes to the log.
        private async Awaitable RunBenchmark(bool classic, bool quitWhenDone)
        {
            if (benchmarking)
            {
                return;
            }

            benchmarking = true;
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
                benchmarking = false;
            }

            Debug.Log("[Benchmark]\n" + report);
            if (quitWhenDone)
            {
                Application.Quit();
            }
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

        private void Describe()
        {
            var average = frames > 0 ? frameMilliseconds / frames : 0f;
            text.Clear();
            text.Append("FPS ").Append(average > 0f ? (1000f / average).ToString("0", CultureInfo.InvariantCulture) : "-")
                .Append("   ").Append(average.ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms");
            text.Append("\nbullets ").Append(bullets.CalculateEntityCountWithoutFiltering().ToString("N0", CultureInfo.InvariantCulture))
                .Append("   enemies ").Append(enemies.CalculateEntityCountWithoutFiltering().ToString(CultureInfo.InvariantCulture));
            text.Append("\nstress ").Append(Multiplier(StressLevel())).Append("   [B] more  [P] benchmark  [I] hide");
            text.Append('\n').Append(Platform());
        }

        // The benchmark owns the level while it runs.
        private void CycleStress()
        {
            if (!benchmarking)
            {
                SetStress((StressLevel() + 1) % (Stress.MaxLevel + 1));
            }
        }

        private int StressLevel()
        {
            return stressQuery.TryGetSingleton(out Stress stress) ? stress.Level : 0;
        }

        private void SetStress(int level)
        {
            if (stressQuery.IsEmptyIgnoreFilter)
            {
                world.EntityManager.CreateEntity(typeof(Stress));
            }

            stressQuery.SetSingleton(new Stress { Level = level });
        }
    }
}
