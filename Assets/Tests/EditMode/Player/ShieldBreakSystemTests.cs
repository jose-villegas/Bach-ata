using LunarDeploy.Effects;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace LunarDeploy.Tests.Player
{
    internal class ShieldBreakSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity effects;
        private Entity player;
        private BlobAssetReference<ScarShape> shape;

        [SetUp]
        public void SetUp()
        {
            world = new World("ShieldBreakSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<ShieldBreakSystem>();
            entityManager.CreateSingleton(new GameState { Phase = GamePhase.Playing, ElapsedSeconds = 10f });
            effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ScarMark>(effects);

            var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref root.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            shape = builder.CreateBlobAssetReference<ScarShape>(Allocator.Persistent);
            builder.Dispose();

            player = entityManager.CreateEntity();
            entityManager.AddComponentData(player, new ShieldScar { Shape = shape, Color = new float4(0.4f, 1.2f, 2f, 1f) });
            entityManager.AddComponentData(player, new Shield
            {
                Size = 2f, BreakScars = 3, BreakInterval = 0.1f, BreakGrowth = 1.5f,
                BrokeAt = 10f, BrokeWhere = new float2(1f, -2f), BrokeRotation = quaternion.identity, BreakScarsLeft = 3,
            });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            shape.Dispose();
        }

        [Test]
        public void Update_RunDry_LeavesItsOutlinesOneAtATime_EachBigger_WhereTheShipWas()
        {
            Step(10f);
            Assert.That(Marks().Length, Is.EqualTo(1), "the first at once");

            Step(10.05f);
            Assert.That(Marks().Length, Is.EqualTo(1), "the next waits its interval");

            Step(10.25f);
            var marks = Marks();
            Assert.That(marks.Length, Is.EqualTo(3), "a late step catches up");
            Assert.That(marks[0].Scale, Is.EqualTo(3f).Within(1e-5f));
            Assert.That(marks[1].Scale, Is.EqualTo(4.5f).Within(1e-5f));
            Assert.That(marks[2].Scale, Is.EqualTo(6.75f).Within(1e-5f));
            Assert.That(marks[2].Position, Is.EqualTo(new float2(1f, -2f)));

            Step(11f);
            Assert.That(Marks().Length, Is.EqualTo(3), "and no more");
        }

        [Test]
        public void Update_NotBroken_LeavesNothing()
        {
            entityManager.SetComponentData(player, new Shield { Size = 2f, BreakScars = 3, BreakInterval = 0.1f, BreakGrowth = 1.5f, BrokeAt = Shield.Never });

            Step(10f);

            Assert.That(Marks().Length, Is.Zero);
        }

        private DynamicBuffer<ScarMark> Marks()
        {
            return entityManager.GetBuffer<ScarMark>(effects);
        }

        private void Step(float elapsed)
        {
            using (var query = entityManager.CreateEntityQuery(typeof(GameState)))
            {
                query.SetSingleton(new GameState { Phase = GamePhase.Playing, ElapsedSeconds = elapsed });
            }

            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
