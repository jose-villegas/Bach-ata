using System.Collections;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Loading;
using BachAta.Rendering;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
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

            using var waves = manager.CreateEntityQuery(typeof(WormSpawner));
            using var game = manager.CreateEntityQuery(typeof(GameState));
            using var folds = manager.CreateEntityQuery(typeof(LoomFold));
            using var holes = manager.CreateEntityQuery(typeof(WormHole));
            using var turrets = manager.CreateEntityQuery(typeof(TurretTag));
            var settings = manager.GetComponentData<WormSettings>(waves.GetSingletonEntity());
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

            Assert.That(folds.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(holes.IsEmptyIgnoreFilter && turrets.IsEmptyIgnoreFilter, Is.True);
            Assert.That(folds.GetSingleton<LoomFold>().Moving, Is.False);
            var core = folds.GetSingletonEntity();
            var sprite = manager.GetSharedComponent<RenderSprite>(core);
            Assert.That(sprite.Material.Value.name, Is.EqualTo("Loom"));
            var start = folds.GetSingleton<LoomFold>().Centre.y;
            while (manager.Exists(core) && manager.GetComponentData<LocalTransform>(core).Position.y >= start && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(manager.Exists(core), Is.True);
            var fold = folds.GetSingleton<LoomFold>();
            Assert.That(fold.Moving, Is.True);
            Assert.That(fold.Centre.y, Is.LessThan(start));
            Assert.That(manager.GetComponentData<LocalTransform>(core).Position.xy, Is.EqualTo(fold.Centre));
            Assert.That(turrets.IsEmptyIgnoreFilter, Is.True);
        }
    }
}
