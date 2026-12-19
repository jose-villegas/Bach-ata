using System.Collections.Generic;
using System.IO;
using LunarDeploy.Combat;
using LunarDeploy.Enemies;
using LunarDeploy.Input;
using LunarDeploy.Pickups;
using LunarDeploy.Player;
using LunarDeploy.Rules;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace LunarDeploy.Showcase
{
    /// <summary>
    /// Films the trailer's "money shots" in one take. A player launched with
    /// <c>-showcase &lt;folder&gt;</c> skips the start menu and stages a veteran's run: about 500,000
    /// points, round 46, two power levels short of max. The spawner is frozen; the board is packed
    /// by <see cref="ShowcaseWaves"/> formations instead (kills dropping pickups often), and the ship
    /// flies on autopilot: always firing, weaving through bullets and enemies to grab whatever drops
    /// (power first), else hunting under the lowest enemy. Pickups only ever come from kills. An invisible shield keeps the take from
    /// ending early, except at three beats where it drops until an enemy really hits the ship; the
    /// third costs a life, and the game's own shockwave clears the board. Each
    /// frame and the game's own audio are written to the folder at a fixed frame rate, however slow
    /// the capture. <c>Tools/record-showcase.sh</c> launches it and encodes the video.
    /// </summary>
    // Before CameraShake's LateUpdate, so the clamped trauma is what it reads.
    [DefaultExecutionOrder(-100)]
    public class ShowcaseDirector : MonoBehaviour
    {
        private const string FolderArgument = "-showcase";

        // Formations stream in and the fight is under way before the camera rolls.
        private const float WarmUpSeconds = 6f;
        private const float TakeSeconds = 20f;

        // A veteran's run (the warm-up's kills bring it near 500,000 as the camera rolls); the
        // level's progress starts well short of its targets, so no victory interrupts.
        private const int VeteranScore = 402850;
        private const int VeteranRounds = 46;
        private const int VeteranKills = 3120;
        private const int VeteranWins = 60;
        private const int LevelScoreSoFar = 40000;
        private const int LevelRoundsSoFar = 31;
        private const int LevelKillsSoFar = 250;

        // The board is topped up with a formation whenever fewer enemies are alive, at most this often.
        // A running shockwave kills every enemy inside its ring, so none is placed until it ends; then
        // the cleared board refills to a bigger crowd at the faster pace, flanks among the formations,
        // until the take ends.
        private const int CrowdSize = 6;
        private const float FormationInterval = 1.8f;
        private const int RefillCrowdSize = 16;
        private const float RefillInterval = 0.2f;

        // The fatal hit waits for a packed board, so the shockwave clears a crowd: this many enemies on
        // screen, or this long past its beat, whichever comes first.
        private const int DeathCrowd = 10;
        private const float DeathWaitSeconds = 2f;

        // From here in the take the board surges ahead of the fatal hit: the refill's crowd, pace and
        // flanks, so there is a crowd for it to wait for.
        private const float SurgeAt = 7.5f;

        // Scouts per flank in the surge: heavy before the fatal hit, so the crowd is there to clear;
        // lighter after it.
        private const int SurgeFlankScouts = 6;
        private const int RefillFlankScouts = 4;

        // Once filming, kills drop pickups often enough to chase several; power drops wait for the
        // camera, so every upgrade from the starting gun is on screen.
        private const float PowerChance = 0.3f;
        private const float HealthChance = 0.06f;
        private const float PowerCooldown = 1.5f;

        // Pilot: threats inside these radii push the ship off their predicted path.
        private const float BulletReach = 0.9f;
        private const float BulletHorizon = 0.35f;
        private const float EnemyReach = 1.2f;
        private const float DodgeWeight = 1.5f;

        // A crowd of threats deflects the ship; it never outweighs the goal so much it hides.
        private const float MaxDodge = 1.6f;

        // The side walls push too, so a dodge never pins the ship against one.
        private const float WallReach = 0.9f;

        // Home is the bottom of the board, as a player holds it: a fraction of the half-height below
        // centre. Pickups are chased once they fall below ChaseCeiling, then the ship drops back.
        private const float HomeHeight = -0.72f;
        private const float ChaseCeiling = 0.6f;
        private const float HomePull = 0.6f;

        // A packed board's kills would keep the camera shaking: trauma is held low, but the lost
        // life's explosion still lands for a moment.
        private const float MaxTrauma = 0.3f;
        private const float LostLifeTrauma = 0.65f;
        private const float LostLifeShakeSeconds = 0.6f;
        private const float Lookahead = 1.5f;
        private const float HeadingSharpness = 12f;

        // Three real hits in the first half, seconds into the take: at each the shield drops and the
        // pilot flies into the nearest enemy fire until one lands. The third waits for a crowd (see
        // DeathCrowd), then stays open until it costs a life, so a health pickup in between only delays
        // it; the game's own shockwave then clears the board.
        private static readonly (float At, Beat Beat)[] Timeline =
        {
            (2.5f, Beat.Hit),
            (5.5f, Beat.Hit),
            (8.5f, Beat.LoseLife),
        };

        private readonly List<ShowcasePlacement> placements = new();
        private readonly Entity[] rolePrefabs = new Entity[3];
        private string folder;
        private World world;
        private EntityManager entityManager;
        private EntityQuery gameStateQuery;
        private EntityQuery playerQuery;
        private EntityQuery inputQuery;
        private EntityQuery enemyQuery;
        private EntityQuery bulletQuery;
        private EntityQuery pickupQuery;
        private EntityQuery dropQuery;
        private EntityQuery spawnerQuery;
        private EntityQuery shakeQuery;
        private EntityQuery shockwaveQuery;
        private float2 halfExtents;
        private float2 heading;
        private float clock;
        private float nextFormationAt;
        private int nextFormation;
        private bool filming;
        private bool maxedOnce;
        private bool queriesBound;
        private float blinkInterval;
        private float shieldOffUntil;
        private int nextBeat;
        private bool exposed;
        private Beat exposedUntil;
        private int lastHealth;
        private int lastLives;
        private float lifeLostAt = -1f;
        private TakeCapture capture;

        private enum Beat
        {
            Hit,
            LoseLife,
        }

        /// <summary>Whether this run films the showcase: the loader then skips the start menu.</summary>
        public static bool IsRequested => TakeCapture.IsRequested(FolderArgument);

        private void Update()
        {
            if (!TryBind())
            {
                return;
            }

            clock += Time.deltaTime;
            capture.Listen(clock >= WarmUpSeconds);
            FreezeSpawner();
            TopUpCrowd();
            UpdateDrops();

            Steer();
            Shield();
            PlayBeats();
            if (clock >= WarmUpSeconds)
            {
                capture.Frame();
            }

            if (clock >= WarmUpSeconds + TakeSeconds)
            {
                Finish();
            }
        }

        private void LateUpdate()
        {
            if (capture == null)
            {
                return;
            }

            // After the frame's systems, so a lost life's shake is known before it is clamped.
            WatchHits();
            if (shakeQuery.IsEmptyIgnoreFilter)
            {
                return;
            }

            var cap = lifeLostAt >= 0f && clock < lifeLostAt + LostLifeShakeSeconds ? LostLifeTrauma : MaxTrauma;
            var shake = shakeQuery.GetSingleton<Effects.ScreenShake>();
            shake.Trauma = math.min(shake.Trauma, cap);
            shakeQuery.SetSingleton(shake);
        }

        private void OnDestroy()
        {
            // Queries belong to their world; only dispose while it still exists (it's torn down at quit).
            capture?.Dispose();
            if (world == null || !world.IsCreated)
            {
                return;
            }

            gameStateQuery.Dispose();
            if (queriesBound)
            {
                DisposeBoundQueries();
            }
        }

        /// <summary>
        /// The spawner's enemy prefabs by speed, one per <see cref="ShowcaseRole"/>: scouts are the
        /// fastest, gunships the slowest. Shared with <see cref="WormShotDirector"/>.
        /// </summary>
        internal static void RankPrefabs(EntityManager entityManager, Entity spawner, Entity[] into)
        {
            var prefabs = entityManager.GetBuffer<EnemyPrefabElement>(spawner, true);
            var ranked = new List<(float Speed, Entity Prefab)>();
            foreach (var element in prefabs)
            {
                var speed = math.length(entityManager.GetComponentData<Velocity>(element.Prefab).Value);
                if (!ranked.Exists(entry => entry.Prefab == element.Prefab))
                {
                    ranked.Add((speed, element.Prefab));
                }
            }

            ranked.Sort((a, b) => b.Speed.CompareTo(a.Speed));
            for (var role = 0; role < into.Length; role++)
            {
                into[role] = ranked[math.min(role, ranked.Count - 1)].Prefab;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!IsRequested)
            {
                return;
            }

            TakeCapture.Prepare();
            var director = new GameObject(nameof(ShowcaseDirector)).AddComponent<ShowcaseDirector>();
            DontDestroyOnLoad(director.gameObject);
            director.folder = Path.GetFullPath(TakeCapture.Argument(FolderArgument, "Showcase"));
            Directory.CreateDirectory(director.folder);
        }

        // Waits for the round to start, then caches the queries and starts capturing the audio.
        private bool TryBind()
        {
            if (capture != null)
            {
                return true;
            }

            var current = World.DefaultGameObjectInjectionWorld;
            if (current == null || !current.IsCreated)
            {
                return false;
            }

            if (world != current)
            {
                world = current;
                entityManager = world.EntityManager;
                gameStateQuery = entityManager.CreateEntityQuery(typeof(GameState));
            }

            if (gameStateQuery.IsEmptyIgnoreFilter || !gameStateQuery.GetSingleton<GameState>().IsPlaying)
            {
                return false;
            }

            playerQuery = entityManager.CreateEntityQuery(typeof(PlayerTag), typeof(LocalTransform));
            inputQuery = entityManager.CreateEntityQuery(typeof(PlayerInput));
            enemyQuery = entityManager.CreateEntityQuery(typeof(EnemyTag), typeof(LocalTransform));
            bulletQuery = entityManager.CreateEntityQuery(typeof(EnemyBulletTag), typeof(LocalTransform), typeof(Velocity));
            pickupQuery = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            spawnerQuery = entityManager.CreateEntityQuery(typeof(EnemySpawner), typeof(EnemyPrefabElement));
            shakeQuery = entityManager.CreateEntityQuery(typeof(Effects.ScreenShake));
            shockwaveQuery = entityManager.CreateEntityQuery(typeof(Effects.Shockwave));
            queriesBound = true;
            dropQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAll<Drop>().WithOptions(EntityQueryOptions.IncludePrefab));
            using (var playfield = entityManager.CreateEntityQuery(typeof(Playfield)))
            {
                halfExtents = playfield.GetSingleton<Playfield>().HalfExtents;
            }

            blinkInterval = entityManager.GetComponentData<Invulnerability>(playerQuery.GetSingletonEntity()).BlinkInterval;
            RankPrefabs(entityManager, spawnerQuery.GetSingletonEntity(), rolePrefabs);
            Veteran();
            lastHealth = entityManager.GetComponentData<Health>(playerQuery.GetSingletonEntity()).Value;
            lastLives = gameStateQuery.GetSingleton<GameState>().Lives;
            SetDrops(0f, HealthChance, PowerCooldown);
            capture = new TakeCapture(folder);
            return true;
        }

        // A veteran's run: the score, rounds (which scale every kill's score) and wins. The gun starts
        // at the starting level, so the take shows it climb.
        private void Veteran()
        {
            var state = gameStateQuery.GetSingleton<GameState>();
            state.Score = VeteranScore;
            state.RoundsCleared = VeteranRounds;
            state.Kills = VeteranKills;
            state.Wins = VeteranWins;
            state.LevelStartScore = VeteranScore - LevelScoreSoFar;
            state.LevelStartRounds = VeteranRounds - LevelRoundsSoFar;
            state.LevelStartKills = VeteranKills - LevelKillsSoFar;
            gameStateQuery.SetSingleton(state);

            entityManager.SetComponentData(playerQuery.GetSingletonEntity(), new WeaponLevel());
        }

        // The spawner never fires: the board is staged instead.
        private void FreezeSpawner()
        {
            var spawner = spawnerQuery.GetSingleton<EnemySpawner>();
            spawner.Phase = SpawnerPhase.Spawning;
            spawner.Timer = float.MaxValue;
            spawnerQuery.SetSingleton(spawner);
        }

        private void TopUpCrowd()
        {
            var surging = lifeLostAt >= 0f || clock - WarmUpSeconds >= SurgeAt;
            if (clock < nextFormationAt || enemyQuery.CalculateEntityCount() >= (surging ? RefillCrowdSize : CrowdSize))
            {
                return;
            }

            if (!shockwaveQuery.IsEmptyIgnoreFilter && shockwaveQuery.GetSingleton<Effects.Shockwave>().Active)
            {
                return;
            }

            nextFormationAt = clock + (surging ? RefillInterval : FormationInterval);
            if (surging)
            {
                ShowcaseWaves.Refill(nextFormation++, halfExtents, lifeLostAt >= 0f ? RefillFlankScouts : SurgeFlankScouts, placements);
            }
            else
            {
                ShowcaseWaves.Formation(nextFormation++, halfExtents, placements);
            }

            Place();
        }

        // Instantiates the pending placements, each flying at its prefab's own speed.
        private void Place()
        {
            foreach (var placement in placements)
            {
                var prefab = rolePrefabs[(int)placement.Role];
                var transform = entityManager.GetComponentData<LocalTransform>(prefab);
                transform.Position.xy = placement.Position;
                var speed = math.length(entityManager.GetComponentData<Velocity>(prefab).Value);
                var enemy = entityManager.Instantiate(prefab);
                entityManager.SetComponentData(enemy, transform);
                entityManager.SetComponentData(enemy, new Velocity { Value = placement.Direction * speed });
            }

            placements.Clear();
        }

        // Power drops start with the camera and stop for good once the gun first reaches max: the take
        // shows one climb to max power, never a second.
        private void UpdateDrops()
        {
            if (clock >= WarmUpSeconds && !filming)
            {
                filming = true;
                SetDrops(PowerChance, HealthChance, PowerCooldown);
            }

            if (filming && !maxedOnce && IsMaxPower())
            {
                maxedOnce = true;
                SetDrops(0f, HealthChance, PowerCooldown);
            }
        }

        private bool IsMaxPower()
        {
            var player = playerQuery.GetSingletonEntity();
            var top = entityManager.GetBuffer<WeaponLevelStats>(player, true).Length - 1;
            return entityManager.GetComponentData<WeaponLevel>(player).Level >= top;
        }

        // Every enemy (and prefab) drops with these chances, and power drops come this often.
        private void SetDrops(float powerChance, float healthChance, float powerCooldown)
        {
            using var entities = dropQuery.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var drop = entityManager.GetComponentData<Drop>(entity);
                drop.PowerChance = powerChance;
                drop.HealthChance = healthChance;
                entityManager.SetComponentData(entity, drop);
            }

            using var rules = entityManager.CreateEntityQuery(typeof(WinRules), typeof(GameState));
            var game = rules.GetSingletonEntity();
            var winRules = entityManager.GetComponentData<WinRules>(game);
            winRules.PowerDropCooldown = powerCooldown;
            entityManager.SetComponentData(game, winRules);
            var state = entityManager.GetComponentData<GameState>(game);
            state.NextPowerDropAt = 0f;
            entityManager.SetComponentData(game, state);
        }

        // Always firing: heads for the best pickup (else under the lowest enemy), pushed off every
        // bullet's and enemy's path, smoothed so dodges read as flight, not jitter.
        private void Steer()
        {
            var ship = playerQuery.GetSingleton<LocalTransform>().Position.xy;
            // Waiting on a hit: into the nearest enemy fire, past any pickup (a health one would undo it).
            var pickup = float2.zero;
            var chasing = !exposed && TryBestPickup(ship, out pickup);
            var goal = exposed ? NearestBullet(ship) : chasing ? pickup : Hunt(ship);
            var dodge = exposed ? float2.zero : Threats(ship) * DodgeWeight;
            var wanted = ShowcasePilot.Seek(ship, goal) + math.normalizesafe(dodge) * math.min(math.length(dodge), MaxDodge);

            // Drifted up by a dodge (and not chasing): sink back to the bottom.
            if (!chasing && !exposed)
            {
                wanted.y += math.min(0f, HomeHeight * halfExtents.y - ship.y) * HomePull;
            }
            heading = math.lerp(wanted, heading, math.exp(-HeadingSharpness * Time.deltaTime));
            inputQuery.SetSingleton(new PlayerInput { Fire = true, HasTarget = true, Target = ship + heading * Lookahead });
        }

        // The closest enemy bullet, else the hunt's goal (a body rams just as well).
        private float2 NearestBullet(float2 ship)
        {
            using var bullets = bulletQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var nearest = Hunt(ship);
            var best = float.MaxValue;
            foreach (var bullet in bullets)
            {
                var distance = math.distancesq(ship, bullet.Position.xy);
                if (distance < best)
                {
                    best = distance;
                    nearest = bullet.Position.xy;
                }
            }

            return nearest;
        }

        private float2 Threats(float2 ship)
        {
            var push = float2.zero;
            using var bullets = bulletQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var velocities = bulletQuery.ToComponentDataArray<Velocity>(Allocator.Temp);
            for (var i = 0; i < bullets.Length; i++)
            {
                push += ShowcasePilot.Avoid(ship, bullets[i].Position.xy, velocities[i].Value, BulletReach, BulletHorizon);
            }

            using var enemies = enemyQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            foreach (var enemy in enemies)
            {
                push += ShowcasePilot.Avoid(ship, enemy.Position.xy, float2.zero, EnemyReach, 0f);
            }

            push += ShowcasePilot.Avoid(ship, new float2(-halfExtents.x, ship.y), float2.zero, WallReach, 0f);
            push += ShowcasePilot.Avoid(ship, new float2(halfExtents.x, ship.y), float2.zero, WallReach, 0f);
            return push;
        }

        // The nearest pickup low enough to fetch, power counting as three units closer (and ignored
        // once max power has been reached).
        private bool TryBestPickup(float2 ship, out float2 best)
        {
            using var pickups = pickupQuery.ToComponentDataArray<Pickup>(Allocator.Temp);
            using var transforms = pickupQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var bestScore = float.MaxValue;
            best = default;
            for (var i = 0; i < pickups.Length; i++)
            {
                var position = transforms[i].Position.xy;
                var power = pickups[i].Kind == PickupKind.Power;
                if (power && maxedOnce)
                {
                    continue;
                }

                var score = math.distance(ship, position) - (power ? 3f : 0f);
                if (position.y < ChaseCeiling * halfExtents.y && position.y > -halfExtents.y && score < bestScore)
                {
                    bestScore = score;
                    best = position;
                }
            }

            return bestScore < float.MaxValue;
        }

        // Home, along the bottom, drifting under the lowest enemy ahead.
        private float2 Hunt(float2 ship)
        {
            var goal = new float2(
                math.sin(clock * 0.9f) * halfExtents.x * 0.7f,
                HomeHeight * halfExtents.y + math.sin(clock * 1.4f) * halfExtents.y * 0.06f);
            if (TryLowestEnemyAhead(ship, out var enemyX))
            {
                goal.x = math.lerp(goal.x, enemyX, 0.7f);
            }

            return goal;
        }

        private bool TryLowestEnemyAhead(float2 ship, out float x)
        {
            using var enemies = enemyQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var lowest = float.MaxValue;
            x = 0f;
            foreach (var enemy in enemies)
            {
                var position = enemy.Position.xy;
                if (position.y > ship.y + 1f && position.y < lowest && math.abs(position.x) < halfExtents.x)
                {
                    lowest = position.y;
                    x = position.x;
                }
            }

            return lowest < float.MaxValue;
        }

        // Unhurt and unblinking between beats; a hit or a respawn still shows its real blink.
        private void Shield()
        {
            var player = playerQuery.GetSingletonEntity();
            var shield = entityManager.GetComponentData<Invulnerability>(player);
            if (exposed || clock < shieldOffUntil)
            {
                shield.BlinkInterval = blinkInterval;
            }
            else
            {
                shield.Remaining = math.max(shield.Remaining, 1f);
                shield.BlinkInterval = 0f;
            }

            entityManager.SetComponentData(player, shield);
        }

        // A beat drops the shield (its leftover time too) until the hit it waits for lands.
        private void PlayBeats()
        {
            while (nextBeat < Timeline.Length && clock - WarmUpSeconds >= Timeline[nextBeat].At)
            {
                var (at, beat) = Timeline[nextBeat];
                if (beat == Beat.LoseLife && OnScreenEnemies() < DeathCrowd && clock - WarmUpSeconds < at + DeathWaitSeconds)
                {
                    return;
                }

                nextBeat++;
                if (lifeLostAt >= 0f)
                {
                    continue;
                }

                exposed = true;
                exposedUntil = beat;
                var player = playerQuery.GetSingletonEntity();
                var shield = entityManager.GetComponentData<Invulnerability>(player);
                shield.Remaining = 0f;
                entityManager.SetComponentData(player, shield);
            }
        }

        private int OnScreenEnemies()
        {
            using var enemies = enemyQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var count = 0;
            foreach (var enemy in enemies)
            {
                if (math.all(math.abs(enemy.Position.xy) <= halfExtents))
                {
                    count++;
                }
            }

            return count;
        }

        // A lost life, or a hit while a Hit beat waits, closes the beat; the game's own
        // invulnerability then runs, blinking.
        private void WatchHits()
        {
            var player = playerQuery.GetSingletonEntity();
            var health = entityManager.GetComponentData<Health>(player).Value;
            var lives = gameStateQuery.GetSingleton<GameState>().Lives;
            var invulnerability = entityManager.GetComponentData<Invulnerability>(player);
            if (lives < lastLives)
            {
                lifeLostAt = clock;
                Debug.Log($"[Showcase] life lost {clock - WarmUpSeconds:F1} s into the take, {OnScreenEnemies()} enemies on screen");
                exposed = false;
                shieldOffUntil = clock + invulnerability.OnRespawn;
            }
            else if (health < lastHealth && exposed && exposedUntil == Beat.Hit)
            {
                exposed = false;
                shieldOffUntil = clock + invulnerability.OnHit;
            }

            lastHealth = health;
            lastLives = lives;
        }

        private void DisposeBoundQueries()
        {
            playerQuery.Dispose();
            inputQuery.Dispose();
            enemyQuery.Dispose();
            bulletQuery.Dispose();
            pickupQuery.Dispose();
            dropQuery.Dispose();
            spawnerQuery.Dispose();
            shakeQuery.Dispose();
            shockwaveQuery.Dispose();
        }

        private void Finish()
        {
            enabled = false;
            var frames = capture.Frames;
            capture.Dispose();
            Debug.Log($"[Showcase] {frames} frames at {TakeCapture.FrameRate} fps written to {folder}");
            Application.Quit();
        }
    }
}
