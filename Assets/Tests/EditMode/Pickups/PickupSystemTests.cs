using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Pickups;
using LunarDeploy.Player;
using LunarDeploy.Rendering;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Pickups
{
    internal class PickupSystemTests
    {
        private const float DeltaTime = 0.1f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;
        private Entity effects;

        [SetUp]
        public void SetUp()
        {
            world = new World("PickupSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<PickupSystem>();

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health), typeof(WeaponLevel));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            entityManager.SetComponentData(player, new CircleCollider { Radius = 0.3f });
            entityManager.SetComponentData(player, new Health { Value = 1, Max = 3 });
            var levels = entityManager.AddBuffer<WeaponLevelStats>(player);
            levels.Add(new WeaponLevelStats { Count = 2 });
            levels.Add(new WeaponLevelStats { Count = 3 });

            entityManager.AddComponentData(player, new Shield { PerLevel = 50, Levels = 2 });

            effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ScorePopup>(effects);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_TouchingHealth_HealsUpToFullAndIsConsumed()
        {
            var pickup = CreatePickup(PickupKind.Health, amount: 5, position: new float2(0.2f, 0f));

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3), "capped at Max");
            Assert.That(entityManager.IsComponentEnabled<Dead>(pickup), Is.True);
            Assert.That(entityManager.GetBuffer<ScorePopup>(effects)[0].Kind, Is.EqualTo(PopupKind.Heal));
        }

        [Test]
        public void Update_TouchingPower_RaisesTheLevelThenSaysMax()
        {
            CreatePickup(PickupKind.Power, amount: 1, position: float2.zero);
            Step();
            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Level, Is.EqualTo(1));
            Assert.That(entityManager.GetBuffer<ScorePopup>(effects)[0].Value, Is.EqualTo(1), "POWER 1, the new level");

            CreatePickup(PickupKind.Power, amount: 1, position: float2.zero);
            Step();

            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Level, Is.EqualTo(1), "only two levels");
            var popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups[popups.Length - 1].Kind, Is.EqualTo(PopupKind.MaxPower));
        }

        [Test]
        public void Update_TouchingShield_AddsALevel_AndSaysMaxOnReachingTheTop()
        {
            CreatePickup(PickupKind.Shield, amount: 1, position: float2.zero);
            Step();
            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(50));
            var popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups[0].Kind, Is.EqualTo(PopupKind.ShieldUp));
            Assert.That(popups[0].Value, Is.EqualTo(1), "SHIELD 1, the new level");

            CreatePickup(PickupKind.Shield, amount: 1, position: float2.zero);
            Step();
            CreatePickup(PickupKind.Shield, amount: 1, position: float2.zero);
            Step();

            Assert.That(entityManager.GetComponentData<Shield>(player).Level, Is.EqualTo(2), "two levels at most");
            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(100), "and as many points as they hold");
            popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups[1].Kind, Is.EqualTo(PopupKind.MaxShield), "reaching the top");
            Assert.That(popups[2].Kind, Is.EqualTo(PopupKind.MaxShield), "taken at the top");
        }

        [Test]
        public void Update_TouchingShield_AddsToWhatIsLeft()
        {
            entityManager.SetComponentData(player, new Shield { Points = 33, Level = 1, PerLevel = 50, Levels = 2 });
            CreatePickup(PickupKind.Shield, amount: 1, position: float2.zero);

            Step();

            var shield = entityManager.GetComponentData<Shield>(player);
            Assert.That(shield.Points, Is.EqualTo(83));
            Assert.That(shield.Level, Is.EqualTo(2));
            var popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups[popups.Length - 1].Kind, Is.EqualTo(PopupKind.MaxShield), "the top level, though not full");
        }

        [Test]
        public void Update_Collected_StampsItsOutlineWhereItWasTaken()
        {
            entityManager.AddBuffer<ScarMark>(effects);
            var builder = new BlobBuilder(Unity.Collections.Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            var blob = builder.CreateBlobAssetReference<ScarShape>(Unity.Collections.Allocator.Persistent);
            builder.Dispose();
            var pickup = CreatePickup(PickupKind.Power, amount: 1, position: new float2(0.2f, 0f));
            entityManager.AddComponentData(pickup, new DeathScar { Shape = blob, Color = new float4(1.6f, 1.3f, 0.3f, 1f) });

            Step();

            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks[0].Position, Is.EqualTo(new float2(0.2f, 0f)));
            Assert.That(marks[0].Life, Is.EqualTo(1f), "a kill's usual fade");
            blob.Dispose();
        }

        [Test]
        public void Update_OutOfReach_NotCollected()
        {
            var pickup = CreatePickup(PickupKind.Health, amount: 1, position: new float2(3f, 0f));

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(1));
            Assert.That(entityManager.IsComponentEnabled<Dead>(pickup), Is.False);
        }

        [Test]
        public void Update_LifeRunsOut_FlashesThenDisappears()
        {
            var pickup = CreatePickup(PickupKind.Health, amount: 1, position: new float2(3f, 0f), life: 0.35f);

            // 0.25 s left: inside the last second, on an off-beat of the 0.08 s blink.
            Step();
            Assert.That(entityManager.IsComponentEnabled<SpriteHidden>(pickup), Is.True);

            Step(3);
            Assert.That(entityManager.IsComponentEnabled<Dead>(pickup), Is.True);
        }

        [Test]
        public void Update_TouchedOnItsLastStep_StillCollected()
        {
            CreatePickup(PickupKind.Health, amount: 1, position: float2.zero, life: 0.05f);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(2));
        }

        // Already collected or expired earlier this step: touching it again must not double-apply.
        [Test]
        public void Update_AlreadyDead_Ignored()
        {
            var pickup = CreatePickup(PickupKind.Health, amount: 1, position: float2.zero);
            entityManager.SetComponentEnabled<Dead>(pickup, true);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(1));
            Assert.That(entityManager.GetBuffer<ScorePopup>(effects).Length, Is.EqualTo(0));
        }

        private Entity CreatePickup(PickupKind kind, int amount, float2 position, float life = 3f)
        {
            var pickup = entityManager.CreateEntity(typeof(Pickup), typeof(LocalTransform), typeof(CircleCollider), typeof(Dead), typeof(SpriteHidden));
            entityManager.SetComponentData(pickup, new Pickup { Kind = kind, Amount = amount, Life = life, BlinkFrom = 1f, BlinkInterval = 0.08f });
            entityManager.SetComponentData(pickup, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(pickup, new CircleCollider { Radius = 0.4f });
            entityManager.SetComponentEnabled<Dead>(pickup, false);
            entityManager.SetComponentEnabled<SpriteHidden>(pickup, false);
            return pickup;
        }

        private void Step(int steps = 1)
        {
            for (var i = 0; i < steps; i++)
            {
                world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
                system.Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }

        [Test]
        public void Heal_BelowFull_HealsUpToFull()
        {
            var health = new Health { Value = 2, Max = 3 };
            var state = new GameState { Lives = 2, MaxLives = 3 };

            PickupSystem.Heal(ref health, ref state, 1);

            Assert.That(health.Value, Is.EqualTo(3));
            Assert.That(state.Lives, Is.EqualTo(2));
        }

        [Test]
        public void Heal_AtFull_StartsTheNextLifeWithTheRest()
        {
            var health = new Health { Value = 3, Max = 3 };
            var state = new GameState { Lives = 2, MaxLives = 3 };

            PickupSystem.Heal(ref health, ref state, 1);

            Assert.That(state.Lives, Is.EqualTo(3), "a new life");
            Assert.That(health.Value, Is.EqualTo(1), "holding a third of the bar");
        }

        [Test]
        public void Heal_EveryLifeHeld_StaysFull()
        {
            var health = new Health { Value = 3, Max = 3 };
            var state = new GameState { Lives = 3, MaxLives = 3 };

            PickupSystem.Heal(ref health, ref state, 1);

            Assert.That(state.Lives, Is.EqualTo(3));
            Assert.That(health.Value, Is.EqualTo(3));
        }
    }
}
