using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Enemies
{
    internal class EnemySpawnSystemTests
    {
        [TestCase(0, -4f, false, true)]
        [TestCase(1, -4f, false, false)]
        [TestCase(1, 0f, false, false)]
        [TestCase(1, 29f, false, false)]
        [TestCase(1, 31f, true, false)]
        [TestCase(1, 31f, false, true)]
        [TestCase(1, 45.9f, false, true)]
        [TestCase(1, 45.99f, false, false)]
        [TestCase(1, 49.99f, false, false)]
        [TestCase(1, 45.99f, false, true, true, false)]
        [TestCase(1, 3f, false, true, true, true)]
        [TestCase(1, 17f, false, true, true, true)]
        [TestCase(1, 33f, false, false, true, true)]
        public void Update_UsesTheRightRosterWithoutChangingRoundSize(int rounds, float cycle, bool links, bool expectGunships,
            bool alternate = false, bool loomTurn = false)
        {
            using var world = new World("EnemySpawnTest");
            var manager = world.EntityManager;
            var commands = world.CreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
            var system = world.CreateSystem<EnemySpawnSystem>();
            world.SetTime(new TimeData(0, 1f / 60f));
            manager.CreateSingleton(new Playfield { HalfExtents = new float2(4.5f, 8f) });
            manager.CreateSingleton(new GameState { RoundsCleared = rounds });
            manager.CreateSingleton(new WormSettings
            {
                FirstRound = 1, WaveDuration = 30f, WaveBreak = 20f, GunshipPauseLead = 4f,
                Loom = new LoomSettings { Passes = alternate ? 3 : 0, Warning = 1.35f, Sweep = 3.9f, Recovery = 0.15f, TurretPauseLead = 4f }
            });
            manager.CreateSingleton(new WormSpawner { Cycle = cycle, LoomTurn = loomTurn });
            if (links)
            {
                manager.CreateEntity(typeof(WormLink));
            }

            var shared = manager.CreateEntity(typeof(Prefab), typeof(EnemyTag), typeof(LocalTransform), typeof(Velocity));
            var turret = manager.CreateEntity(typeof(Prefab), typeof(EnemyTag), typeof(LocalTransform), typeof(Velocity), typeof(TurretTag));
            var gunship = manager.CreateEntity(typeof(Prefab), typeof(EnemyTag), typeof(LocalTransform), typeof(Velocity), typeof(GunshipTag));
            var spawner = manager.CreateSingleton(new EnemySpawner
            {
                Interval = 1f, RoundTarget = 12, Multiplier = 12f, GunshipSlots = 1, TurretSlots = 1, Random = Random.CreateFromIndex(42)
            });
            manager.AddComponent<EnemyEntry>(spawner);
            var prefabs = manager.AddBuffer<EnemyPrefabElement>(spawner);
            prefabs.Add(new EnemyPrefabElement { Prefab = shared });
            prefabs.Add(new EnemyPrefabElement { Prefab = turret });
            prefabs.Add(new EnemyPrefabElement { Prefab = gunship });

            system.Update(world.Unmanaged);
            commands.Update();

            Assert.That(manager.CreateEntityQuery(typeof(EnemyTag)).CalculateEntityCount(), Is.EqualTo(12));
            Assert.That(manager.CreateEntityQuery(typeof(GunshipTag)).CalculateEntityCount() > 0, Is.EqualTo(expectGunships));
            var expectTurrets = !alternate || (loomTurn && cycle >= 16.2f);
            Assert.That(manager.CreateEntityQuery(typeof(TurretTag)).CalculateEntityCount() > 0, Is.EqualTo(expectTurrets));
            Assert.That(manager.GetComponentData<EnemySpawner>(spawner).Phase, Is.EqualTo(SpawnerPhase.Clearing));
        }
    }
}
