using System.Collections;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Loading;
using BachAta.Rendering;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Collections;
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
                    Assert.That(manager.GetComponentData<Health>(core).Max, Is.EqualTo(25));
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
            Shoot(manager, right, settings.Loom.Health);
            while (manager.Exists(right) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(folds.GetSingletonEntity(), Is.EqualTo(left));
            Assert.That(folds.GetSingleton<LoomFold>().Spent, Is.False);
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
