using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Enemies;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Effects
{
    internal class ShockwaveSystemTests
    {
        private const float Step = 1f / 60f;

        private static readonly ShockwaveSettings Settings = new() { Speed = 60f, MaxRadius = 10f, ScarLife = 1.5f };

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity effects;

        [SetUp]
        public void SetUp()
        {
            world = new World("ShockwaveSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<ShockwaveSystem>();

            effects = entityManager.CreateEntity(typeof(Shockwave), typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            entityManager.AddBuffer<ScarMark>(effects);
            entityManager.SetComponentData(entityManager.CreateEntity(typeof(ShockwaveSettings)), Settings);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Grow_ExpandsAtSpeed_AndStopsPastTheMaxRadius()
        {
            var wave = ShockwaveSystem.Grow(Shockwave.At(float2.zero), Settings, 0.1f);
            Assert.That(wave.Radius, Is.EqualTo(6f).Within(1e-4f));
            Assert.That(wave.Active, Is.True);

            wave = ShockwaveSystem.Grow(wave, Settings, 0.1f);
            Assert.That(wave.Active, Is.False);
        }

        [Test]
        public void Update_TheRingReachesAnEnemy_ItExplodesWithoutShake()
        {
            var near = Enemy(new float2(0.5f, 0f));
            var far = Enemy(new float2(8f, 0f));
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            Assert.That(entityManager.IsComponentEnabled<Dead>(near), Is.True, "inside the 1-unit ring after one step");
            Assert.That(entityManager.IsComponentEnabled<Dead>(far), Is.False, "the ring hasn't reached it yet");
            var events = entityManager.GetBuffer<ExplosionEvent>(effects);
            Assert.That(events.Length, Is.EqualTo(1));
            Assert.That(events[0].Explosion.Trauma, Is.EqualTo(0f));
        }

        [Test]
        public void Update_ClearedEnemies_GoBackToTheRound()
        {
            var spawner = entityManager.CreateEntity(typeof(EnemySpawner));
            entityManager.SetComponentData(spawner, new EnemySpawner { Phase = SpawnerPhase.Clearing, SpawnedThisRound = 8, EnemiesPerRound = 8, RoundTarget = 8 });
            Enemy(new float2(0.5f, 0f));
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            var round = entityManager.GetComponentData<EnemySpawner>(spawner);
            Assert.That(round.SpawnedThisRound, Is.EqualTo(7), "it spawns again");
            Assert.That(round.Phase, Is.EqualTo(SpawnerPhase.Spawning), "the round isn't cleared by the wave");
        }

        [Test]
        public void Update_ClearedEnemyWithAnOutline_LeavesAScarMark()
        {
            var enemy = Enemy(new float2(0.5f, 0f));
            var builder = new Unity.Entities.BlobBuilder(Unity.Collections.Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            var blob = builder.CreateBlobAssetReference<ScarShape>(Unity.Collections.Allocator.Persistent);
            builder.Dispose();
            entityManager.AddComponentData(enemy, new DeathScar { Shape = blob, Color = new float4(1f, 0.5f, 0.2f, 1f) });
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks[0].Position, Is.EqualTo(new float2(0.5f, 0f)));
            Assert.That(marks[0].Life, Is.EqualTo(1.5f), "the ring's scars last longer");
            blob.Dispose();
        }

        [Test]
        public void Update_ClearedEnemies_AreCountedForTheirSound_NotScored()
        {
            var game = entityManager.CreateEntity(typeof(LunarDeploy.Simulation.GameState));
            Enemy(new float2(0.5f, 0f));
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            var state = entityManager.GetComponentData<LunarDeploy.Simulation.GameState>(game);
            Assert.That(state.WaveKills, Is.EqualTo(1));
            Assert.That(state.Kills, Is.EqualTo(0));
            Assert.That(state.Score, Is.EqualTo(0));
        }

        [Test]
        public void Update_EnemyBullets_AreClearedToo()
        {
            var bullet = entityManager.CreateEntity(typeof(EnemyBulletTag), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentEnabled<Dead>(bullet, false);
            entityManager.SetComponentData(bullet, LocalTransform.FromPosition(new float3(0.2f, 0f, 0f)));
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.True);
        }

        [Test]
        public void Update_ClearedBulletWithAnOutline_LeavesALongerScar()
        {
            var blob = Outline();
            var bullet = entityManager.CreateEntity(typeof(EnemyBulletTag), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentEnabled<Dead>(bullet, false);
            entityManager.SetComponentData(bullet, LocalTransform.FromPosition(new float3(0.2f, 0f, 0f)));
            entityManager.AddComponentData(bullet, new DeathScar { Shape = blob, Color = new float4(0.4f, 1f, 0.6f, 1f) });
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks[0].Position, Is.EqualTo(new float2(0.2f, 0f)));
            Assert.That(marks[0].Life, Is.EqualTo(1.5f), "as long as the enemies the ring destroys");
            blob.Dispose();
        }

        [Test]
        public void Update_TheRingCrossesAPickup_StampsItOnce_AndLeavesItCollectible()
        {
            var blob = Outline();
            var pickup = entityManager.CreateEntity(typeof(LunarDeploy.Pickups.Pickup), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentEnabled<Dead>(pickup, false);
            entityManager.SetComponentData(pickup, LocalTransform.FromPosition(new float3(1.5f, 0f, 0f)));
            entityManager.AddComponentData(pickup, new DeathScar { Shape = blob });
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();
            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(0), "radius 1: not there yet");

            Tick();
            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(1), "radius 2: the edge crossed it");
            Assert.That(entityManager.GetBuffer<ScarMark>(effects)[0].Life, Is.EqualTo(1.5f));

            Tick();
            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(1), "once, not every step it sits inside the ring");
            Assert.That(entityManager.IsComponentEnabled<Dead>(pickup), Is.False);
            blob.Dispose();
        }

        [Test]
        public void Update_APickupAlreadyTakenThisStep_IsNotStampedAgain()
        {
            var blob = Outline();
            var pickup = entityManager.CreateEntity(typeof(LunarDeploy.Pickups.Pickup), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentEnabled<Dead>(pickup, true);
            entityManager.SetComponentData(pickup, LocalTransform.FromPosition(new float3(0.5f, 0f, 0f)));
            entityManager.AddComponentData(pickup, new DeathScar { Shape = blob });
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            Assert.That(entityManager.GetBuffer<ScarMark>(effects).Length, Is.EqualTo(0), "collection already stamped it");
            blob.Dispose();
        }

        [Test]
        public void Crossed_OnlyTheBandTheEdgeSweptThisStep()
        {
            var wave = new Shockwave { Origin = float2.zero, Radius = 2f, Active = true };

            Assert.That(ShockwaveSystem.Crossed(wave, new float2(1.5f, 0f), 1f), Is.True);
            Assert.That(ShockwaveSystem.Crossed(wave, new float2(0.5f, 0f), 1f), Is.False, "crossed on an earlier step");
            Assert.That(ShockwaveSystem.Crossed(wave, new float2(2.5f, 0f), 1f), Is.False, "not reached yet");
        }

        [Test]
        public void Update_NoWave_NothingDies()
        {
            var enemy = Enemy(float2.zero);

            Tick();

            Assert.That(entityManager.IsComponentEnabled<Dead>(enemy), Is.False);
        }

        [Test]
        public void Update_TheRingReachesAWormLink_ItSurvives()
        {
            // A lost life closing holes for free would make losing a life a way to clear worms.
            var link = Enemy(new float2(0.5f, 0f));
            entityManager.AddComponentData(link, new HealthOwner { Value = entityManager.CreateEntity() });
            entityManager.SetComponentData(effects, Shockwave.At(float2.zero));

            Tick();

            Assert.That(entityManager.IsComponentEnabled<Dead>(link), Is.False);
        }

        private Entity Enemy(float2 position)
        {
            var enemy = entityManager.CreateEntity(typeof(EnemyTag), typeof(Dead), typeof(LocalTransform), typeof(Explosion));
            entityManager.SetComponentEnabled<Dead>(enemy, false);
            entityManager.SetComponentData(enemy, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(enemy, new Explosion { SparkCount = 8, Trauma = 0.3f });
            return enemy;
        }

        private static BlobAssetReference<ScarShape> Outline()
        {
            var builder = new BlobBuilder(Unity.Collections.Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            var blob = builder.CreateBlobAssetReference<ScarShape>(Unity.Collections.Allocator.Persistent);
            builder.Dispose();
            return blob;
        }

        private void Tick()
        {
            world.SetTime(new TimeData(1.0, Step));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void WaveSparks_AFractionOfTheBurst_AtLeastOne()
        {
            Assert.That(ShockwaveSystem.WaveSparks(24, 0.5f), Is.EqualTo(12));
            Assert.That(ShockwaveSystem.WaveSparks(1, 0.1f), Is.EqualTo(1));
        }
    }
}
