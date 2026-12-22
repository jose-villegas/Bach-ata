using System.Collections;
using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Loading;
using BachAta.Presentation.Scores;
using BachAta.Rendering;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BachAta.Tests.PlayMode
{
    /// <summary>
    /// End-to-end boot: Game.unity must load the HUD (Addressables) and the gameplay subscene
    /// (streamed), show the start menu, then leave Ready and start the round when START is pressed. Guards the one failure no EditMode test
    /// sees: a loader that never starts the game, leaving it frozen in Ready with no error.
    /// </summary>
    internal class GameBootTests
    {
        [UnityTest]
        public IEnumerator GameScene_Boots_HudLoadedAndRoundPlaying()
        {
            yield return GameScene.Boot();

            Assert.That(Object.FindAnyObjectByType<HudPresenter>(), Is.Not.Null, "HUD was not instantiated through Addressables");
            Assert.That(Object.FindAnyObjectByType<SoundCues>(), Is.Not.Null, "sound cues not wired on the HUD");
            Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Playing), "the round never left Ready");
            Assert.That(Object.FindAnyObjectByType<LoadingScreen>(), Is.Null, "loading screen still showing");

            var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var shields = manager.CreateEntityQuery(typeof(PlayerTag), typeof(Shield));
            var shield = shields.GetSingleton<Shield>();
            foreach (var expected in new[] { 12, 24, 36, 48, 48 })
            {
                ShieldMath.Gain(ref shield);
                Assert.That(shield.Points, Is.EqualTo(expected));
            }
        }

        [UnityTest]
        public IEnumerator PlayAgainAfterGameOverStartsWithAFreshSeed()
        {
            yield return GameScene.Boot();
            Assert.That(GameScene.Booted(), Is.True);
            var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var games = manager.CreateEntityQuery(typeof(GameState));
            var first = games.GetSingleton<GameState>();
            Assert.That(first.Seed.Value, Is.Not.Zero);
            first.Score = 0;
            first.Phase = GamePhase.GameOver;
            games.SetSingleton(first);
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (GameScene.MenuButton("PlayAgainButton") == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            var button = GameScene.MenuButton("PlayAgainButton");
            Assert.That(button, Is.Not.Null);
            button.onClick.Invoke();
            while (!GameScene.Booted() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            var next = games.GetSingleton<GameState>();
            Assert.That(next.IsPlaying, Is.True);
            Assert.That(next.Seed.Value, Is.Not.Zero.And.Not.EqualTo(first.Seed.Value));
            Assert.That(next.Wins, Is.EqualTo(first.Wins));
        }

        [UnityTest]
        public IEnumerator GameScene_BakesWeightedRostersAndLaunchesTheLoomAfterWorms()
        {
            yield return GameScene.Boot();

            var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var query = manager.CreateEntityQuery(typeof(EnemySpawner));
            var spawner = query.GetSingleton<EnemySpawner>();
            var prefabs = manager.GetBuffer<EnemyPrefabElement>(query.GetSingletonEntity(), true);
            Assert.That(spawner.GunshipSlots, Is.EqualTo(1));
            Assert.That(spawner.TurretSlots, Is.EqualTo(1));
            Assert.That(prefabs.Length - spawner.GunshipSlots, Is.EqualTo(3), "two Scout slots and one Turret");
            for (var i = 0; i < prefabs.Length; i++)
            {
                Assert.That(manager.HasComponent<GunshipTag>(prefabs[i].Prefab), Is.EqualTo(i >= prefabs.Length - spawner.GunshipSlots));
                Assert.That(manager.HasComponent<TurretTag>(prefabs[i].Prefab), Is.EqualTo(i == 2));
            }

            var gunship = prefabs[prefabs.Length - 1].Prefab;
            Assert.That(manager.GetComponentData<Health>(gunship).Max, Is.EqualTo(10));

            using var waves = manager.CreateEntityQuery(typeof(WormSpawner));
            using var game = manager.CreateEntityQuery(typeof(GameState));
            using var folds = manager.CreateEntityQuery(typeof(LoomFold));
            using var holes = manager.CreateEntityQuery(typeof(WormHole));
            using var turrets = manager.CreateEntityQuery(typeof(TurretTag));
            var settings = manager.GetComponentData<WormSettings>(waves.GetSingletonEntity());
            var rules = manager.GetComponentData<WinRules>(game.GetSingletonEntity());
            Assert.That(rules.HealthPity, Is.EqualTo(.3f));
            Assert.That(settings.Health, Is.EqualTo(60));
            Assert.That(settings.Loom.Passes, Is.EqualTo(5));
            Assert.That(settings.Loom.DissolveSeconds, Is.Positive);
            Assert.That(settings.Loom.ReleaseKick, Is.Positive);
            var clock = waves.GetSingleton<WormSpawner>();
            var state = game.GetSingleton<GameState>();
            state.RoundsCleared = settings.FirstRound;
            game.SetSingleton(state);
            clock.Cycle = settings.WaveDuration + settings.WaveBreak - 0.1f;
            waves.SetSingleton(clock);

            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (folds.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(folds.CalculateEntityCount(), Is.EqualTo(2));
            Assert.That(holes.IsEmptyIgnoreFilter && turrets.IsEmptyIgnoreFilter, Is.True);
            Entity left;
            Entity right;
            using (var pair = folds.ToEntityArray(Allocator.Temp))
            {
                var firstIsLeft = manager.GetComponentData<LoomFold>(pair[0]).Side < 0f;
                left = pair[firstIsLeft ? 0 : 1];
                right = pair[firstIsLeft ? 1 : 0];
                foreach (var core in pair)
                {
                    Assert.That(manager.GetComponentData<LoomFold>(core).Moving, Is.False);
                    Assert.That(manager.GetComponentData<CircleCollider>(core).Radius, Is.Zero);
                    Assert.That(manager.GetComponentData<Health>(core).Max, Is.EqualTo(20));
                    AssertHeartDrop(manager, core, .25f);
                    var sprite = manager.GetSharedComponent<RenderSprite>(core);
                    Assert.That(sprite.Material.Value.name, Is.EqualTo("Loom"));
                }
            }

            var start = manager.GetComponentData<LoomFold>(left).Centre.y;
            while (manager.Exists(left) && manager.GetComponentData<LocalTransform>(left).Position.y >= start && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            var fold = manager.GetComponentData<LoomFold>(left);
            Assert.That(fold.Moving, Is.True);
            Assert.That(manager.GetComponentData<CircleCollider>(left).Radius, Is.EqualTo(settings.Loom.CoreRadius));
            Assert.That(fold.Centre.y, Is.LessThan(start));
            Assert.That(manager.GetComponentData<LocalTransform>(left).Position.xy, Is.EqualTo(fold.Centre));
            Assert.That(manager.GetComponentData<LocalTransform>(right).Position.y, Is.EqualTo(fold.Centre.y));
            Assert.That(turrets.IsEmptyIgnoreFilter, Is.True);

            // Force a heart even if the ship has held full health since boot.
            rules.FullPity = 0f;
            manager.SetComponentData(game.GetSingletonEntity(), rules);
            var drop = manager.GetComponentData<Drop>(right);
            drop.HealthChance = 1f;
            manager.SetComponentData(right, drop);
            var rightX = manager.GetComponentData<LoomFold>(right).Centre.x;
            Shoot(manager, right, settings.Loom.Health);
            while (manager.Exists(right) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(folds.GetSingletonEntity(), Is.EqualTo(left));
            Assert.That(folds.GetSingleton<LoomFold>().Spent, Is.False);
            using var pickups = manager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            using var items = pickups.ToEntityArray(Allocator.Temp);
            Assert.That(items, Has.Some.Matches<Entity>(item =>
                manager.GetComponentData<Pickup>(item).Kind == PickupKind.Health &&
                manager.GetComponentData<LocalTransform>(item).Position.x == rightX));
        }

        [UnityTest]
        public IEnumerator GameScene_BossPracticeLaunchesFromTheMenuAndKeepsWinsOffTheBoard()
        {
            Application.runInBackground = true;
            yield return SceneManager.LoadSceneAsync("Game");
            yield return WaitForMenu();
            var key = HighScores.PlayerPrefsKey;
            var saved = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            try
            {
                yield return LaunchPractice(new KeyboardState(Key.G), BossGoal.Core);
                Assert.That(GameScene.TryGetState(out var practice), Is.True);
                Assert.That(practice.Seed.Value, Is.Zero);
                var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
                using var settings = manager.CreateEntityQuery(typeof(BossSettings));
                using var bodies = manager.CreateEntityQuery(typeof(BossBody));
                using var enemies = manager.CreateEntityQuery(typeof(EnemyTag));
                using var parts = manager.CreateEntityQuery(typeof(BossPart));
                using var swarm = manager.CreateEntityQuery(typeof(Minion));
                using var pods = manager.CreateEntityQuery(typeof(BossBrood));
                using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
                using var stress = manager.CreateEntityQuery(typeof(Stress));
                Assert.That(stress.TryGetSingleton<Stress>(out var load) && load.IsActive, Is.False);
                var config = settings.GetSingleton<BossSettings>();
                var firstSeed = config.FirstSeed;
                Assert.That(manager.GetComponentData<BossPlating>(settings.GetSingletonEntity()).Shell.Width.x, Is.Positive);
                Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(firstSeed));
                Assert.That(bodies.GetSingleton<BossBody>().Fallback, Is.False);
                var mounted = parts.CalculateEntityCount();
                Assert.That(mounted, Is.GreaterThan(1));
                var root = bodies.GetSingletonEntity();
                Assert.That(manager.GetBuffer<BossPlate>(root).Length, Is.GreaterThan(mounted));
                Assert.That(settings.GetSingleton<BossSettings>().Weight.Sag, Is.Positive);
                var core = manager.GetBuffer<BossJoint>(root)[0].Part;
                Assert.That(manager.GetComponentData<BossPart>(core).Role, Is.EqualTo(BossRole.Core));
                var centre = manager.GetComponentData<LocalTransform>(core).Position;
                var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                var guns = 0;
                var podCount = 0;
                foreach (var joint in manager.GetBuffer<BossJoint>(root))
                {
                    Assert.That(config.Bias.Weight(joint.Trait), Is.Positive);
                    guns += joint.Role >= BossRole.Fan ? 1 : 0;
                    podCount += joint.Role == BossRole.Brood ? 1 : 0;
                }

                Assert.That(guns + podCount, Is.Positive);
                Assert.That(pods.CalculateEntityCount(), Is.EqualTo(podCount));
                Assert.That(manager.HasComponent<BossArm>(root), Is.True);
                Assert.That(manager.HasComponent<BossSpecial>(root), Is.True);
                Assert.That(config.Routes.Dive, Is.Positive);
                Assert.That(config.Specials.GateWidth, Is.GreaterThan(config.Specials.TentacleRadius * 2f));
                if (guns > 0)
                {
                    while (bullets.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                    }

                    Assert.That(bullets.IsEmptyIgnoreFilter, Is.False);
                }

                if (podCount > 0)
                {
                    yield return ExpectSwarm(swarm, settings.GetSingleton<BossSettings>().Swarm.Limit);
                }

                Assert.That(enemies.CalculateEntityCount(), Is.EqualTo(parts.CalculateEntityCount() + swarm.CalculateEntityCount()));
                Assert.That(manager.GetComponentData<LocalTransform>(core).Position, Is.Not.EqualTo(centre));
                while (bodies.GetSingleton<BossBody>().Shielded && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Shoot(manager, core, manager.GetComponentData<Health>(core).Max);
                yield return ExpectPracticeVictory(saved, 1);
                Assert.That(swarm.IsEmptyIgnoreFilter && pods.IsEmptyIgnoreFilter, Is.True);
                Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
                GameScene.MenuButton("PlayAgainButton").onClick.Invoke();
                deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                while (bodies.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(firstSeed + 1u));
                if (!pods.IsEmptyIgnoreFilter)
                {
                    yield return ExpectSwarm(swarm, settings.GetSingleton<BossSettings>().Swarm.Limit);
                }

                GameScene.HudButton("OptionsButton").onClick.Invoke();
                yield return null;
                GameScene.HudButton("QuitButton").onClick.Invoke();
                yield return WaitForMenu();
                Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
                Assert.That(swarm.IsEmptyIgnoreFilter && pods.IsEmptyIgnoreFilter, Is.True);
                yield return LaunchPractice(new KeyboardState(Key.LeftShift, Key.G), BossGoal.Dismantle);
                Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(firstSeed));
                Assert.That(GameScene.TryGetState(out var next), Is.True);
                Assert.That(next.BossRemaining, Is.EqualTo(mounted - 1));
                Assert.That(next.BossRemaining, Is.EqualTo(parts.CalculateEntityCount()));
                Assert.That(manager.GetBuffer<BossJoint>(bodies.GetSingletonEntity())[0].Part, Is.EqualTo(Entity.Null));
                using (var targets = parts.ToEntityArray(Allocator.Temp))
                {
                    foreach (var target in targets)
                    {
                        Shoot(manager, target, manager.GetComponentData<Health>(target).Max);
                    }
                }

                yield return ExpectPracticeVictory(saved, next.BossRemaining);
                Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
                GameScene.MenuButton("ResultQuitButton").onClick.Invoke();
                yield return WaitForMenu();
                GameScene.MenuButton("PlayAgainButton").onClick.Invoke();
                deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                while (!GameScene.Booted() && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(GameScene.TryGetState(out var regular), Is.True);
                Assert.That(regular.IsPlaying && regular.Practice == BossGoal.None, Is.True);
                Assert.That(regular.Seed.Value, Is.Not.Zero);
                Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
            }
            finally
            {
                if (saved == null)
                {
                    PlayerPrefs.DeleteKey(key);
                }
                else
                {
                    PlayerPrefs.SetString(key, saved);
                }
            }
        }

        private static IEnumerator ExpectPracticeVictory(string saved, int kills)
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (GameScene.MenuButton("PlayAgainButton") == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(GameScene.TryGetState(out var result), Is.True);
            Assert.That(result.Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(result.Kills, Is.EqualTo(kills));
            Assert.That(result.Score, Is.Positive);
            Assert.That(result.BossRemaining, Is.Zero);
            var key = HighScores.PlayerPrefsKey;
            Assert.That(PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null, Is.EqualTo(saved));
        }

        private static IEnumerator WaitForMenu()
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (GameScene.Phase() == GamePhase.Ready && GameScene.MenuButton("PlayAgainButton") != null &&
                    !Object.FindAnyObjectByType<HudView>().OptionsOpen)
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail("The start menu was not ready for input.");
        }

        private static IEnumerator ExpectSwarm(EntityQuery swarm, int limit)
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (swarm.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(swarm.CalculateEntityCount(), Is.InRange(1, limit));
            using var children = swarm.ToEntityArray(Allocator.Temp);
            foreach (var child in children)
            {
                AssertHeartDrop(World.DefaultGameObjectInjectionWorld.EntityManager, child, .03f);
            }
        }

        private static void AssertHeartDrop(EntityManager manager, Entity enemy, float chance)
        {
            var drop = manager.GetComponentData<Drop>(enemy);
            Assert.That(drop.HealthChance, Is.EqualTo(chance));
            Assert.That(manager.GetComponentData<Pickup>(drop.HealthPrefab).Kind, Is.EqualTo(PickupKind.Health));
            Assert.That(drop.PowerPrefab, Is.EqualTo(Entity.Null));
            Assert.That(drop.ShieldPrefab, Is.EqualTo(Entity.Null));
        }

        private static IEnumerator LaunchPractice(KeyboardState keys, BossGoal expected)
        {
            // An unfocused batch editor normally disables and diverts keyboard input.
            var input = InputSystem.settings;
            var background = input.backgroundBehavior;
            var routing = input.editorInputBehaviorInPlayMode;
            Keyboard keyboard = null;
            try
            {
                input.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                input.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard, keys);
                InputSystem.Update();
            }
            finally
            {
                if (keyboard != null)
                {
                    InputSystem.RemoveDevice(keyboard);
                }

                input.backgroundBehavior = background;
                input.editorInputBehaviorInPlayMode = routing;
            }

            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (!GameScene.Booted() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(GameScene.Booted(), Is.True, $"phase: {GameScene.Phase()}");
            Assert.That(GameScene.TryGetState(out var state), Is.True);
            Assert.That(state.Practice, Is.EqualTo(expected));
        }

        private static void Shoot(EntityManager manager, Entity target, int damage)
        {
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var bullet = commands.CreateEntity();
            commands.AddComponent<PlayerBulletTag>(bullet);
            commands.AddComponent(bullet, manager.GetComponentData<LocalTransform>(target));
            commands.AddComponent(bullet, new CircleCollider { Radius = 0.1f });
            commands.AddComponent(bullet, new ContactDamage { Value = damage });
            commands.AddComponent<Dead>(bullet);
            commands.SetComponentEnabled<Dead>(bullet, false);
            commands.Playback(manager);
        }
    }
}
