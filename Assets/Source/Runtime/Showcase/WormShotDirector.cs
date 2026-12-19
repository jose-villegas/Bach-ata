using System.Collections.Generic;
using System.IO;
using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Enemies;
using LunarDeploy.Input;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Worms;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace LunarDeploy.Showcase
{
    /// <summary>
    /// Films the worms in one take. A player launched with <c>-wormshot &lt;folder&gt;</c> skips the
    /// start menu and stages a quiet board: a worm wave lets three out, and no other enemy comes but
    /// a stream of scouts down one side. The holes open where the take wants them: the first high up
    /// on the left, its worm heading up, the others on the right. The camera rolls as the first
    /// opens; while the three wind out, the ship (shielded, unseen) lines up under the first where no
    /// other worm is in the way, then shoots it down (its links burst and scar the grid, its pickup
    /// drops). The other two grow on through its burst; once its last link has burst the wave ends
    /// and they go back down their holes, each hole springing back in turn, while the ship turns on
    /// the scouts and keeps firing. The take ends as the last hole's bulge eases flat.
    /// <c>Tools/record-wormshot.sh</c> launches it and encodes the video.
    /// </summary>
    // Before CameraShake's LateUpdate, so the clamped trauma is what it reads.
    [DefaultExecutionOrder(-100)]
    public class WormShotDirector : MonoBehaviour
    {
        private const string FolderArgument = "-wormshot";
        private const int Worms = 3;

        // Seconds into the take (from the first hole opening): the ship lines up from AimAt and opens
        // fire at AttackAt, once all three are out; the scouts start StreamLead before it.
        private const float HoleInterval = 0.4f;
        private const float AimAt = 2f;
        private const float AttackAt = 3.5f;
        private const float StreamLead = 0.6f;
        private const float AimTolerance = 0.25f;

        // How near another worm's link may pass to the line of fire before it blocks the shot.
        private const float ClearWidth = 0.4f;

        // The target falls to a short burst of the starting gun; the others never fall to strays.
        private const int TargetHealth = 14;
        private const int SpareHealth = 100000;

        // The stream: one scout this often, down a column this far out on the side away from the target.
        private const float StreamInterval = 0.5f;
        private const float StreamColumn = 0.8f;
        private const float StreamJitter = 0.08f;

        // Just outside the playfield's top, where the spawner itself enters.
        private const float Offscreen = 0.8f;

        // Seconds the take runs on once the last hole starts springing back: its bulge, and the grid
        // easing flat. The spring settles for longer, too faintly to see.
        private const float ReleaseSeconds = 1.3f;

        // A take that never gets there still ends.
        private const float LongestTakeSeconds = 20f;

        // Where the ship waits: a fraction of the half-height below centre.
        private const float HomeHeight = -0.72f;
        private const float Lookahead = 1.5f;
        private const float MaxTrauma = 0.3f;

        // Where the holes open, in turn (playfield units), and which way each worm comes out (radians;
        // NaN: toward the field's middle). The first is the target: it comes out heading up, so it
        // stays high, its lowest link well above the ship.
        private static readonly (float2 Position, float Exit)[] HolePlaces =
        {
            (new float2(-1.2f, 2f), math.radians(80f)),
            (new float2(2.5f, -3f), float.NaN),
            (new float2(2f, 6f), float.NaN),
        };

        private readonly Entity[] rolePrefabs = new Entity[3];
        private readonly List<Entity> placed = new();
        private string folder;
        private World world;
        private EntityManager entityManager;
        private EntityQuery gameStateQuery;
        private EntityQuery playerQuery;
        private EntityQuery inputQuery;
        private EntityQuery enemyQuery;
        private EntityQuery bulletQuery;
        private EntityQuery spawnerQuery;
        private EntityQuery wormSpawnerQuery;
        private EntityQuery holeQuery;
        private EntityQuery linkQuery;
        private EntityQuery shakeQuery;
        private bool queriesBound;
        private float2 halfExtents;
        private TakeCapture capture;
        private Stage stage;
        private float clock;
        private float stageAt;
        private float rolledAt;
        private Entity target;
        private bool streaming;
        private float streamSide;
        private float nextEnemyAt;
        private int streamed;

        private enum Stage
        {
            Gathering,
            Spawning,
            Growing,
            Attacking,
            Bursting,
            Withdrawing,
            Done,
        }

        /// <summary>Whether this run films the worm take: the loader then skips the start menu.</summary>
        public static bool IsRequested => TakeCapture.IsRequested(FolderArgument);

        private bool Rolling => stage >= Stage.Spawning;

        private void Update()
        {
            if (!TryBind())
            {
                return;
            }

            clock += Time.deltaTime;
            capture.Listen(Rolling);
            FreezeSpawner();
            Shield();
            PlaceHoles();
            Direct();
            Stream();
            Steer();
            if (Rolling)
            {
                capture.Frame();
            }

            if (stage == Stage.Done || (Rolling && clock - rolledAt > LongestTakeSeconds))
            {
                Finish();
            }
        }

        private void LateUpdate()
        {
            if (capture == null || shakeQuery.IsEmptyIgnoreFilter)
            {
                return;
            }

            var shake = shakeQuery.GetSingleton<ScreenShake>();
            shake.Trauma = math.min(shake.Trauma, MaxTrauma);
            shakeQuery.SetSingleton(shake);
        }

        private void OnDestroy()
        {
            capture?.Dispose();
            if (world == null || !world.IsCreated)
            {
                return;
            }

            gameStateQuery.Dispose();
            if (queriesBound)
            {
                playerQuery.Dispose();
                inputQuery.Dispose();
                enemyQuery.Dispose();
                bulletQuery.Dispose();
                spawnerQuery.Dispose();
                wormSpawnerQuery.Dispose();
                holeQuery.Dispose();
                linkQuery.Dispose();
                shakeQuery.Dispose();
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
            var director = new GameObject(nameof(WormShotDirector)).AddComponent<WormShotDirector>();
            DontDestroyOnLoad(director.gameObject);
            director.folder = Path.GetFullPath(TakeCapture.Argument(FolderArgument, "WormShot"));
            Directory.CreateDirectory(director.folder);
        }

        // Waits for the round to start, then caches the queries, sets the wave up and starts the mix.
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

            // Worm links are enemies too; they never count as the stream.
            enemyQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<EnemyTag, LocalTransform>().WithNone<WormLink>().Build(entityManager);
            bulletQuery = entityManager.CreateEntityQuery(typeof(EnemyBulletTag));
            spawnerQuery = entityManager.CreateEntityQuery(typeof(EnemySpawner), typeof(EnemyPrefabElement));
            wormSpawnerQuery = entityManager.CreateEntityQuery(typeof(WormSpawner), typeof(WormSettings));
            holeQuery = entityManager.CreateEntityQuery(typeof(WormHole), typeof(Health));
            linkQuery = entityManager.CreateEntityQuery(typeof(WormLink), typeof(LocalTransform));
            shakeQuery = entityManager.CreateEntityQuery(typeof(ScreenShake));
            queriesBound = true;
            using (var playfield = entityManager.CreateEntityQuery(typeof(Playfield)))
            {
                halfExtents = playfield.GetSingleton<Playfield>().HalfExtents;
            }

            ShowcaseDirector.RankPrefabs(entityManager, spawnerQuery.GetSingletonEntity(), rolePrefabs);

            // A wave of three from the first round, coming out quickly, lasting until the take ends it.
            var settings = wormSpawnerQuery.GetSingleton<WormSettings>();
            settings.FirstRound = 0;
            settings.FirstWorms = settings.LastWorms = Worms;
            settings.FirstInterval = settings.LastInterval = HoleInterval;
            settings.WaveDuration = 10000f;
            wormSpawnerQuery.SetSingleton(settings);
            var spawner = wormSpawnerQuery.GetSingleton<WormSpawner>();
            spawner.Cycle = 0f;
            spawner.Timer = 0f;
            wormSpawnerQuery.SetSingleton(spawner);

            capture = new TakeCapture(folder);
            return true;
        }

        // The spawner never fires; until the stream starts, anything already on the board goes.
        private void FreezeSpawner()
        {
            var spawner = spawnerQuery.GetSingleton<EnemySpawner>();
            spawner.Phase = SpawnerPhase.Spawning;
            spawner.Timer = float.MaxValue;
            spawnerQuery.SetSingleton(spawner);
            if (!streaming)
            {
                entityManager.DestroyEntity(enemyQuery);
                entityManager.DestroyEntity(bulletQuery);
            }
        }

        // Unseen: the ship never blinks, and nothing that touches it costs a life.
        private void Shield()
        {
            var player = playerQuery.GetSingletonEntity();
            var shield = entityManager.GetComponentData<Invulnerability>(player);
            shield.Remaining = math.max(shield.Remaining, 1f);
            shield.BlinkInterval = 0f;
            entityManager.SetComponentData(player, shield);
        }

        private void Direct()
        {
            var since = clock - stageAt;
            var rolling = clock - rolledAt;
            switch (stage)
            {
                case Stage.Gathering when !holeQuery.IsEmptyIgnoreFilter:
                    // The first hole is opening: the camera rolls.
                    rolledAt = clock;
                    Enter(Stage.Spawning);
                    break;
                case Stage.Spawning when OpenWorms() >= Worms:
                    // All three are out: no more come.
                    var settings = wormSpawnerQuery.GetSingleton<WormSettings>();
                    settings.FirstWorms = settings.LastWorms = 0;
                    wormSpawnerQuery.SetSingleton(settings);
                    Enter(Stage.Growing);
                    break;
                case Stage.Growing:
                    // The first hole's worm, lined up from AimAt until the ship opens fire.
                    if (rolling >= AimAt)
                    {
                        target = placed[0];
                    }

                    if (!streaming && rolling >= AttackAt - StreamLead && TryLowestLink(target, out var link))
                    {
                        streaming = true;
                        streamSide = link.x > 0f ? -1f : 1f;
                        nextEnemyAt = clock;
                    }

                    if (rolling >= AttackAt && target != Entity.Null)
                    {
                        // The target falls to a short burst; the others never fall to strays.
                        SetHealths(SpareHealth);
                        entityManager.SetComponentData(target, new Health { Value = TargetHealth, Max = TargetHealth });
                        Enter(Stage.Attacking);
                    }

                    break;
                case Stage.Attacking when !entityManager.Exists(target) || entityManager.GetComponentData<WormHole>(target).Phase >= WormPhase.Dissolving:
                    Enter(Stage.Bursting);
                    break;
                case Stage.Bursting when !entityManager.Exists(target) || entityManager.GetComponentData<WormHole>(target).Phase == WormPhase.Releasing:
                    // Its last link has burst: the wave ends, and the others, grown meanwhile, go back down.
                    var spawner = wormSpawnerQuery.GetSingleton<WormSpawner>();
                    spawner.Cycle = wormSpawnerQuery.GetSingleton<WormSettings>().WaveDuration;
                    wormSpawnerQuery.SetSingleton(spawner);
                    Enter(Stage.Withdrawing);
                    break;
                case Stage.Withdrawing when !AllReleasing():
                    stageAt = clock;
                    break;
                case Stage.Withdrawing when since >= ReleaseSeconds:
                    Enter(Stage.Done);
                    break;
            }
        }

        private void Enter(Stage next)
        {
            stage = next;
            stageAt = clock;
        }

        // Each new hole moves to its place as it appears, before its worm is out, and turns so the
        // head comes out facing the way the take wants.
        private void PlaceHoles()
        {
            if (placed.Count >= HolePlaces.Length)
            {
                return;
            }

            var settings = wormSpawnerQuery.GetSingleton<WormSettings>();
            using var holes = holeQuery.ToEntityArray(Allocator.Temp);
            foreach (var hole in holes)
            {
                if (placed.Contains(hole) || placed.Count >= HolePlaces.Length)
                {
                    continue;
                }

                var (position, exit) = HolePlaces[placed.Count];
                exit = float.IsNaN(exit) ? math.atan2(-position.y, -position.x) : exit;
                var grid = entityManager.GetComponentData<GridHole>(hole);
                grid.Position = position;
                entityManager.SetComponentData(hole, grid);
                var worm = entityManager.GetComponentData<WormHole>(hole);
                worm.Spin = WormMath.StartSpin(exit, settings.Turns, settings.Spin, settings.EmergeRate);
                entityManager.SetComponentData(hole, worm);
                placed.Add(hole);
            }
        }

        // Scouts down one column, a little either side of it in turn, entering from over the top.
        private void Stream()
        {
            if (!streaming || clock < nextEnemyAt)
            {
                return;
            }

            nextEnemyAt += StreamInterval;
            var prefab = rolePrefabs[(int)ShowcaseRole.Scout];
            var transform = entityManager.GetComponentData<LocalTransform>(prefab);
            var column = StreamColumn + (streamed++ % 2 == 0 ? -StreamJitter : StreamJitter);
            transform.Position.xy = new float2(streamSide * column * halfExtents.x, halfExtents.y + Offscreen);
            var speed = math.length(entityManager.GetComponentData<Velocity>(prefab).Value);
            var enemy = entityManager.Instantiate(prefab);
            entityManager.SetComponentData(enemy, transform);
            entityManager.SetComponentData(enemy, new Velocity { Value = new float2(0f, -speed) });
        }

        // At the bottom: under the target, where no other worm is in the way, while lining up and
        // shooting it down, then under the stream's lowest enemy, firing until the take ends.
        private void Steer()
        {
            var ship = playerQuery.GetSingleton<LocalTransform>().Position.xy;
            var goal = new float2(ship.x, HomeHeight * halfExtents.y);
            var fire = false;
            if (stage <= Stage.Attacking && TryClearShot(target, ship.y, out var x))
            {
                goal.x = x;
                fire = stage == Stage.Attacking && math.abs(ship.x - x) < AimTolerance;
            }
            else if (stage >= Stage.Bursting)
            {
                fire = true;
                if (TryLowestEnemy(ship.y, out var enemyX))
                {
                    goal.x = enemyX;
                }
            }

            var heading = ShowcasePilot.Seek(ship, goal);
            inputQuery.SetSingleton(new PlayerInput { Fire = fire, HasTarget = true, Target = ship + heading * Lookahead });
        }

        private int OpenWorms()
        {
            using var holes = holeQuery.ToComponentDataArray<WormHole>(Allocator.Temp);
            var open = 0;
            foreach (var hole in holes)
            {
                open += hole.Phase == WormPhase.Open ? 1 : 0;
            }

            return open;
        }

        // Every hole left is springing back: none still has a worm going down or bursting.
        private bool AllReleasing()
        {
            using var holes = holeQuery.ToComponentDataArray<WormHole>(Allocator.Temp);
            foreach (var hole in holes)
            {
                if (hole.Phase != WormPhase.Releasing)
                {
                    return false;
                }
            }

            return true;
        }

        private void SetHealths(int value)
        {
            using var holes = holeQuery.ToEntityArray(Allocator.Temp);
            foreach (var hole in holes)
            {
                entityManager.SetComponentData(hole, new Health { Value = value, Max = value });
            }
        }

        private bool TryLowestLink(Entity hole, out float2 lowest)
        {
            lowest = new float2(0f, float.MaxValue);
            if (hole == Entity.Null)
            {
                return false;
            }

            using var links = linkQuery.ToComponentDataArray<WormLink>(Allocator.Temp);
            using var transforms = linkQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            for (var i = 0; i < links.Length; i++)
            {
                if (links[i].Hole == hole && transforms[i].Position.y < lowest.y)
                {
                    lowest = transforms[i].Position.xy;
                }
            }

            return lowest.y < float.MaxValue;
        }

        // The column under the target's lowest link that no other worm's link crosses between it and
        // the ship, so the shots reach the target and not a worm that crawled in under it.
        private bool TryClearShot(Entity hole, float shipY, out float x)
        {
            x = 0f;
            if (hole == Entity.Null)
            {
                return false;
            }

            using var links = linkQuery.ToComponentDataArray<WormLink>(Allocator.Temp);
            using var transforms = linkQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var lowest = float.MaxValue;
            for (var i = 0; i < links.Length; i++)
            {
                var link = transforms[i].Position.xy;
                if (links[i].Hole != hole || link.y <= shipY || link.y >= lowest || IsBlocked(link, shipY, hole, links, transforms))
                {
                    continue;
                }

                lowest = link.y;
                x = link.x;
            }

            return lowest < float.MaxValue;
        }

        private static bool IsBlocked(float2 link, float shipY, Entity hole, NativeArray<WormLink> links, NativeArray<LocalTransform> transforms)
        {
            for (var i = 0; i < links.Length; i++)
            {
                var other = transforms[i].Position.xy;
                if (links[i].Hole != hole && math.abs(other.x - link.x) < ClearWidth && other.y > shipY && other.y < link.y)
                {
                    return true;
                }
            }

            return false;
        }

        // The stream's lowest enemy still above the ship and on screen, so its shots can meet it.
        private bool TryLowestEnemy(float above, out float x)
        {
            x = 0f;
            var lowest = float.MaxValue;
            using var transforms = enemyQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            foreach (var transform in transforms)
            {
                var position = transform.Position.xy;
                if (position.y > above && position.y < halfExtents.y && position.y < lowest)
                {
                    lowest = position.y;
                    x = position.x;
                }
            }

            return lowest < float.MaxValue;
        }

        private void Finish()
        {
            enabled = false;
            var frames = capture.Frames;
            capture.Dispose();
            Debug.Log($"[WormShot] {frames} frames at {TakeCapture.FrameRate} fps written to {folder}");
            Application.Quit();
        }
    }
}
