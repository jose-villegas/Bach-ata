using System.Collections;
using BachAta.Enemies;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Loading;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Entities;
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
        public IEnumerator GameScene_OnlyGunshipsAreExcludedFromTheWormRoster()
        {
            yield return GameScene.Boot();

            var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var query = manager.CreateEntityQuery(typeof(EnemySpawner));
            var spawner = query.GetSingleton<EnemySpawner>();
            var prefabs = manager.GetBuffer<EnemyPrefabElement>(query.GetSingletonEntity(), true);
            Assert.That(spawner.GunshipSlots, Is.EqualTo(1));
            Assert.That(prefabs.Length - spawner.GunshipSlots, Is.EqualTo(3), "two Scout slots and one Turret");
            for (var i = 0; i < prefabs.Length; i++)
            {
                Assert.That(manager.HasComponent<GunshipTag>(prefabs[i].Prefab), Is.EqualTo(i >= prefabs.Length - spawner.GunshipSlots));
            }
        }
    }
}
