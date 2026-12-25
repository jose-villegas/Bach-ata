using System.Collections.Generic;
using System.IO;
using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Input;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using BachAta.Worms;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace BachAta.Bots
{
    /// <summary>
    /// Plays the game unattended when launched with a bot (<see cref="BotLaunch"/>): each run from
    /// level 1, continuing after every victory, until the game is over or the run's game-time cap
    /// is up, then a new run, and the app quits after the launch's number of runs. It drives the
    /// ship through <see cref="PlayerInput"/> as a drag would, and writes each run to
    /// <see cref="BotReport"/>.
    /// </summary>
    internal sealed class BotDirector : MonoBehaviour
    {
        private const float RoundOverPause = 0.5f;
        private const float CauseRadius = 1.5f;
        private const float CrowdRadius = 2.5f;
        private const float UnknownRadius = 0.5f;

        private readonly List<BotThreat> recalled = new();
        private readonly List<BotPickup> pickups = new();
        private readonly BotSight sight = new();
        private BotLaunch launch;
        private BotPilot pilot;
        private BotReport report;
        private World world;
        private EntityManager entityManager;
        private EntityQuery gameStateQuery;
        private EntityQuery playerQuery;
        private EntityQuery inputQuery;
        private EntityQuery enemyQuery;
        private EntityQuery bossQuery;
        private EntityQuery bulletQuery;
        private EntityQuery pickupQuery;
        private EntityQuery restartQuery;
        private float2 halfExtents;
        private float clock;
        private float roundOverAt = -1f;
        private int runsPlayed;
        private bool requested;
        private bool ranInBackground;

        /// <summary>Whether a bot is playing this game: the HUD then leaves the high-score board alone.</summary>
        internal static bool IsPlaying { get; private set; }

        /// <summary>The bot that plays while <see cref="IsPlaying"/>.</summary>
        internal static BotSkill Playing { get; private set; }

        private void Update()
        {
            if (!TryBind())
            {
                return;
            }

            clock += Time.deltaTime;
            var state = gameStateQuery.GetSingleton<GameState>();
            if (state.Phase.IsRoundOver() && report.Run != null && !requested)
            {
                Watch(state, playerQuery.GetSingletonEntity());
            }

            switch (state.Phase)
            {
                case GamePhase.Playing:
                    Play(state);
                    break;
                case GamePhase.Victory when Paused():
                    Continue(state);
                    break;
                case GamePhase.GameOver when Paused():
                    GameOver(state);
                    break;
            }
        }

        private void OnApplicationQuit()
        {
            if (report?.Run != null && world != null && world.IsCreated)
            {
                var state = gameStateQuery.GetSingleton<GameState>();
                report.EndRun("stopped", state.ElapsedSeconds, state.Score, state.Kills, state.RoundsCleared);
            }
        }

        private void OnDestroy()
        {
            IsPlaying = false;
            Application.runInBackground = ranInBackground;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            gameStateQuery.Dispose();
            playerQuery.Dispose();
            inputQuery.Dispose();
            enemyQuery.Dispose();
            bossQuery.Dispose();
            bulletQuery.Dispose();
            pickupQuery.Dispose();
            restartQuery.Dispose();
        }

        /// <summary>Starts a bot playing: at launch for a build, or by hand in the Editor.</summary>
        internal static BotDirector Install(BotLaunch launch)
        {
            // A player pauses without focus (the shipped setting); copies side by side must not.
            var ranInBackground = Application.runInBackground;
            Application.runInBackground = true;
            IsPlaying = true;
            Playing = launch.Skill;
            var director = new GameObject(nameof(BotDirector)).AddComponent<BotDirector>();
            DontDestroyOnLoad(director.gameObject);
            director.launch = launch;
            director.ranInBackground = ranInBackground;
            director.pilot = new BotPilot(launch.Skill, (uint)System.Environment.TickCount);
            director.report = new BotReport(Path.Combine(Application.persistentDataPath, "bots"), launch);
            Debug.Log($"[Bot] {launch.Skill.Name} playing {(launch.Runs > 0 ? launch.Runs.ToString() : "endless")} runs, reports in {Application.persistentDataPath}/bots");
            return director;
        }

        internal static bool TrySeeEnemy(EntityManager manager, Entity enemy, out BotThreat threat)
        {
            var radius = manager.HasComponent<CircleCollider>(enemy) ? manager.GetComponentData<CircleCollider>(enemy).Radius : UnknownRadius;
            if (radius <= 0f || (manager.HasComponent<BossForming>(enemy) && manager.IsComponentEnabled<BossForming>(enemy)))
            {
                threat = default;
                return false;
            }

            var velocity = manager.HasComponent<Velocity>(enemy) ? manager.GetComponentData<Velocity>(enemy).Value : float2.zero;
            if (manager.HasComponent<LoomFold>(enemy))
            {
                var fold = manager.GetComponentData<LoomFold>(enemy);
                velocity.y = fold.Moving ? -fold.Speed : 0f;
            }

            threat = new BotThreat(manager.GetComponentData<LocalTransform>(enemy).Position.xy, velocity, radius, false,
                isBossPart: manager.HasComponent<BossPart>(enemy));
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallAtLaunch()
        {
            if (BotLaunch.TryRead(out var launch))
            {
                Install(launch);
            }
        }

        private bool TryBind()
        {
            if (world != null && world.IsCreated)
            {
                return !gameStateQuery.IsEmptyIgnoreFilter && !playerQuery.IsEmptyIgnoreFilter;
            }

            world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            entityManager = world.EntityManager;
            gameStateQuery = entityManager.CreateEntityQuery(typeof(GameState));
            playerQuery = entityManager.CreateEntityQuery(typeof(PlayerTag), typeof(LocalTransform), typeof(Health));
            inputQuery = entityManager.CreateEntityQuery(typeof(PlayerInput));
            enemyQuery = entityManager.CreateEntityQuery(typeof(EnemyTag), typeof(LocalTransform));
            bossQuery = entityManager.CreateEntityQuery(typeof(BossBody), typeof(BossArm), typeof(BossSpecial));
            bulletQuery = entityManager.CreateEntityQuery(typeof(EnemyBulletTag), typeof(LocalTransform), typeof(Velocity), typeof(CircleCollider));
            pickupQuery = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            restartQuery = entityManager.CreateEntityQuery(typeof(RestartRequest));
            return false;
        }

        private void Play(in GameState state)
        {
            // A timed-out run's restart is consumed later this frame.
            if (!restartQuery.IsEmptyIgnoreFilter)
            {
                return;
            }

            roundOverAt = -1f;
            requested = false;
            var player = playerQuery.GetSingletonEntity();
            if (report.Run == null)
            {
                BeginRun(state);
            }

            Watch(state, player);
            if (launch.Minutes > 0f && state.ElapsedSeconds >= launch.Minutes * 60f)
            {
                report.EndRun("timeout", state.ElapsedSeconds, state.Score, state.Kills, state.RoundsCleared);
                NextRun();
                return;
            }

            Steer();
        }

        private void BeginRun(in GameState state)
        {
            using (var playfield = entityManager.CreateEntityQuery(typeof(Playfield)))
            {
                halfExtents = playfield.GetSingleton<Playfield>().HalfExtents;
            }

            sight.Clear();
            report.BeginRun(state.ElapsedSeconds);
        }

        // Hits, lives and power, as the game counts them.
        private void Watch(in GameState state, Entity player)
        {
            report.ObserveHits(state.PlayerHits);
            if (state.LifeLosses > report.Run.livesLost)
            {
                LifeLost(state);
            }

            report.Power(entityManager.GetComponentData<WeaponLevel>(player).Level);
        }

        // What was nearest the ship when it went down, and how crowded it was.
        private void LifeLost(in GameState state)
        {
            var ship = state.LastLossPosition;
            var nearest = CauseRadius;
            var cause = "unknown";
            var bulletsNear = 0;
            var enemiesNear = 0;
            using (var bullets = bulletQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp))
            {
                foreach (var bullet in bullets)
                {
                    var distance = math.distance(ship, bullet.Position.xy);
                    bulletsNear += distance < CrowdRadius ? 1 : 0;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        cause = "bullet";
                    }
                }
            }

            using (var enemies = enemyQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (var enemy in enemies)
                {
                    if (!TrySeeEnemy(entityManager, enemy, out var threat))
                    {
                        continue;
                    }

                    var distance = math.distance(ship, threat.Position);
                    enemiesNear += distance < CrowdRadius ? 1 : 0;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        cause = entityManager.HasComponent<WormLink>(enemy) ? "worm" : "ram";
                    }
                }
            }

            report.LifeLost(state.LastLossSeconds, cause, bulletsNear, enemiesNear);
        }

        private void Steer()
        {
            var player = playerQuery.GetSingletonEntity();
            var movement = entityManager.GetComponentData<PlayerMovement>(player);
            var ship = new BotShip(
                entityManager.GetComponentData<LocalTransform>(player).Position.xy,
                movement.Speed,
                halfExtents - movement.BoundsMargin,
                entityManager.GetComponentData<CircleCollider>(player).Radius);
            Look();
            var view = sight.Recall(clock, launch.Skill.ReactionTime, recalled);
            pickups.Clear();
            using var found = pickupQuery.ToComponentDataArray<Pickup>(Allocator.Temp);
            using var transforms = pickupQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            for (var i = 0; i < found.Length; i++)
            {
                pickups.Add(new BotPickup(transforms[i].Position.xy, found[i].Kind != PickupKind.Health));
            }

            var target = pilot.Steer(ship, halfExtents, recalled, pickups, Time.deltaTime, view);
            inputQuery.SetSingleton(new PlayerInput { Fire = true, HasTarget = true, Target = target });
        }

        private void Look()
        {
            var view = sight.Look(clock);
            if (!bossQuery.IsEmptyIgnoreFilter)
            {
                view.Arm = bossQuery.GetSingleton<BossArm>();
                view.Special = bossQuery.GetSingleton<BossSpecial>();
                view.Route = bossQuery.GetSingleton<BossBody>().Route;
            }

            using var bullets = bulletQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var velocities = bulletQuery.ToComponentDataArray<Velocity>(Allocator.Temp);
            using var hitboxes = bulletQuery.ToComponentDataArray<CircleCollider>(Allocator.Temp);
            for (var i = 0; i < bullets.Length; i++)
            {
                view.Threats.Add(new BotThreat(bullets[i].Position.xy, velocities[i].Value, hitboxes[i].Radius, true));
            }

            using var enemies = enemyQuery.ToEntityArray(Allocator.Temp);
            foreach (var enemy in enemies)
            {
                if (entityManager.HasComponent<LoomFold>(enemy))
                {
                    view.SeeFold(entityManager.GetComponentData<LoomFold>(enemy));
                }
                else if (TrySeeEnemy(entityManager, enemy, out var threat))
                {
                    view.Threats.Add(threat);
                }
            }
        }

        // A round's result shows a moment before the bot moves on, once.
        private bool Paused()
        {
            if (requested)
            {
                return false;
            }

            if (roundOverAt < 0f)
            {
                roundOverAt = clock;
            }

            requested = clock - roundOverAt >= RoundOverPause;
            return requested;
        }

        private void Continue(in GameState state)
        {
            report.EndLevel("cleared", state.ElapsedSeconds, state.Score, state.Kills, state.RoundsCleared);
            report.BeginLevel(state.ElapsedSeconds, state.Score, state.Kills, state.RoundsCleared);
            entityManager.CreateEntity(typeof(ContinueRequest));
        }

        private void GameOver(in GameState state)
        {
            report.EndRun("gameover", state.ElapsedSeconds, state.Score, state.Kills, state.RoundsCleared);
            NextRun();
        }

        // Every run starts from level 1 (no saved wins), as a new player's would.
        private void NextRun()
        {
            runsPlayed++;
            if (launch.Runs > 0 && runsPlayed >= launch.Runs)
            {
                // The Editor ignores Quit, so the bot also stops itself there.
                Debug.Log($"[Bot] {runsPlayed} runs played");
                Destroy(gameObject);
                Application.Quit();
                return;
            }

            requested = true;
            entityManager.AddComponentData(entityManager.CreateEntity(), new RestartRequest { Wins = 0, Assisted = true });
        }
    }
}
