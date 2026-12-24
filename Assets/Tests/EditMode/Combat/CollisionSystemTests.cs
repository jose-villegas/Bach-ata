using BachAta.Combat;
using BachAta.Effects;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Combat
{
    internal class CollisionSystemTests
    {
        private const float ColliderRadius = 0.5f;
        private const float BulletRadius = 0.1f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;

        [SetUp]
        public void SetUp()
        {
            world = new World("CollisionSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<CollisionSystem>();

            entityManager.CreateSingleton(new GameState { Score = 0, Lives = 3 });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void Update_DiamondDestroyedOnCrossingTick_ReleasesOnlyItsSideAndScoresOnce(float side)
        {
            var player = CreatePlayer(new float2(side * 3f, 0f), 3, 0f, 0f);
            var core = CreateFold(2f, side);
            var other = CreateFold(2f, -side);
            CreatePlayerBullet(new float2(side * 1.4f, 0f), 15);
            CreatePlayerBullet(new float2(side * 1.4f, 0f), 15);
            Step();
            Assert.That(entityManager.IsComponentEnabled<Dead>(core), Is.True);
            Assert.That(entityManager.IsComponentEnabled<Dead>(other), Is.False);
            Assert.That(entityManager.GetComponentData<Health>(other).Value, Is.EqualTo(15));
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
            Assert.That(GetGameState().Score, Is.EqualTo(500));
            Assert.That(GetGameState().Kills, Is.EqualTo(1));

            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(-side * 3f, 0f, 0f)));
            Step();
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(2), "the opposite thread still hits");
        }

        [Test]
        public void Update_OtherThreadHitsOnKillTick_StillAllowsBrokenThreadToDissolve()
        {
            var player = CreatePlayer(new float2(-3f, 0f), 3, 0f, 0f);
            var left = CreateFold(2f, -1f);
            var right = CreateFold(2f, 1f);
            CreatePlayerBullet(new float2(1.4f, 0f), 15);
            Step();
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(2));
            Assert.That(entityManager.GetComponentData<LoomFold>(left).Spent, Is.True);
            Assert.That(entityManager.IsComponentEnabled<Dead>(right), Is.True);
            Assert.That(entityManager.GetComponentData<LoomFold>(right).Spent, Is.False);
        }

        [Test]
        public void Update_BothDiamondsShotDuringWarning_ClearsThePass()
        {
            var left = CreateFold(0.5f, -1f);
            var right = CreateFold(0.5f, 1f);
            CreatePlayerBullet(new float2(-1.4f, 0f), 15);
            CreatePlayerBullet(new float2(1.4f, 0f), 15);
            Step();
            Assert.That(entityManager.IsComponentEnabled<Dead>(left), Is.True);
            Assert.That(entityManager.IsComponentEnabled<Dead>(right), Is.True);
            Assert.That(GetGameState().Score, Is.EqualTo(1000));
            Assert.That(GetGameState().Kills, Is.EqualTo(2));
        }

        [TestCase(0f, 2f, 3)]
        [TestCase(-0.49f, 2f, 3)]
        [TestCase(-0.51f, 2f, 2)]
        [TestCase(0.49f, 2f, 3)]
        [TestCase(0.51f, 2f, 2)]
        [TestCase(1.4f, 0.9f, 3)]
        [TestCase(-3f, 0.9f, 3)]
        [TestCase(3f, 2f, 2)]
        public void Update_FoldOnlyHurtsOnceOutsideGapAfterWarning(float x, float age, int remaining)
        {
            var player = CreatePlayer(new float2(x, 0f), 3, 0f, 0f);
            var core = CreateFold(age, 1f);
            CreateFold(age, -1f);
            Step();
            Step();
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(remaining));
            Assert.That(entityManager.GetComponentData<Health>(core).Value, Is.EqualTo(15));
        }

        [Test]
        public void Update_ShieldAbsorbsTheFoldOnce()
        {
            var player = CreatePlayer(float2.zero, 3, 0f, 0f);
            AddShield(player, 5);
            CreateFold(2f, -1f);
            CreateFold(2f, 1f);
            Step();
            Step();
            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(4));
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
        }

        [Test]
        public void Update_PlayerBulletOverlapsEnemy_ReducesEnemyHealthByContactDamage()
        {
            var enemy = CreateEnemy(float2.zero, health: 5, scoreValue: 10);
            CreatePlayerBullet(float2.zero, damage: 3);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(enemy).Value, Is.EqualTo(2));
        }

        // Regression: EnabledRefRW<Dead> alone only matches entities whose Dead is already enabled.
        // Without [WithPresent(typeof(Dead))] a hit bullet is never flagged, so it keeps travelling
        // and keeps hitting.
        [Test]
        public void Update_PlayerBulletOverlapsEnemy_MarksBulletDead()
        {
            CreateEnemy(float2.zero, health: 5, scoreValue: 10);
            var bullet = CreatePlayerBullet(float2.zero, damage: 1);

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.True);
        }

        // Enemy and bullet overlap but hash into different grid cells: the 3x3 neighbour search must find it.
        [TestCase(1.95f, 0.5f, 2.05f, 0.5f, TestName = "Update_OverlapAcrossVerticalCellEdge_Hits")]
        [TestCase(0.5f, 1.95f, 0.5f, 2.05f, TestName = "Update_OverlapAcrossHorizontalCellEdge_Hits")]
        [TestCase(1.95f, 1.95f, 2.05f, 2.05f, TestName = "Update_OverlapAcrossCellCorner_Hits")]
        [TestCase(-0.05f, -0.05f, 0.05f, 0.05f, TestName = "Update_OverlapAcrossOriginCorner_Hits")]
        public void Update_OverlapAcrossCellBoundary_Hits(float enemyX, float enemyY, float bulletX, float bulletY)
        {
            var enemyPosition = new float2(enemyX, enemyY);
            var bulletPosition = new float2(bulletX, bulletY);
            Assume.That(CollisionSystem.CellOf(enemyPosition), Is.Not.EqualTo(CollisionSystem.CellOf(bulletPosition)));

            var enemy = CreateEnemy(enemyPosition, health: 5, scoreValue: 10);
            CreatePlayerBullet(bulletPosition, damage: 1);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(enemy).Value, Is.EqualTo(4));
        }

        // Stress mode keeps the full collision cost (bullets still hit and die) but applies no outcome.
        [Test]
        public void Update_StressActive_BulletConsumedButNoDamage()
        {
            entityManager.CreateSingleton(new Stress { Level = 2 });
            var enemy = CreateEnemy(float2.zero, health: 5, scoreValue: 10);
            var bullet = CreatePlayerBullet(float2.zero, damage: 3);

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.True);
            Assert.That(entityManager.GetComponentData<Health>(enemy).Value, Is.EqualTo(5));
            Assert.That(GetGameState().Score, Is.EqualTo(0));
        }

        [Test]
        public void Update_StressTurnedOffAgain_RunStaysOffTheBoards()
        {
            var stress = entityManager.CreateSingleton(new Stress { Level = 1 });
            Step();
            entityManager.SetComponentData(stress, new Stress());
            Step();

            Assert.That(GetGameState().Ranked, Is.False);
        }

        [Test]
        public void Update_NoStress_RunCounts()
        {
            entityManager.CreateSingleton(new Stress());
            Step();

            Assert.That(GetGameState().Ranked, Is.True);
        }

        [Test]
        public void Update_EnemyKilled_AppendsOneExplosionAtItsPosition()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            var enemy = CreateEnemy(new float2(3f, 4f), health: 1, scoreValue: 10);
            entityManager.AddComponentData(enemy, new Explosion { SparkCount = 8, Trauma = 0.2f });
            CreatePlayerBullet(new float2(3f, 4f), damage: 1);
            CreatePlayerBullet(new float2(3f, 4f), damage: 1);

            Step();

            var events = entityManager.GetBuffer<ExplosionEvent>(effects);
            Assert.That(events.Length, Is.EqualTo(1), "two hits, one kill, one explosion");
            Assert.That(events[0].Position, Is.EqualTo(new float2(3f, 4f)));
            Assert.That(events[0].Explosion.SparkCount, Is.EqualTo(8));
        }

        [Test]
        public void Update_EnemyKilled_PostsItsScarMarkWhereItDied()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            entityManager.AddBuffer<ScarMark>(effects);
            var enemy = CreateEnemy(new float2(3f, 4f), health: 1, scoreValue: 10);
            var builder = new BlobBuilder(Unity.Collections.Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            var blob = builder.CreateBlobAssetReference<ScarShape>(Unity.Collections.Allocator.Persistent);
            builder.Dispose();
            entityManager.AddComponentData(enemy, new DeathScar { Shape = blob, Color = new float4(1f, 0.5f, 0.2f, 1f) });
            CreatePlayerBullet(new float2(3.2f, 4f), damage: 1);

            Step();

            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks[0].Position, Is.EqualTo(new float2(3f, 4f)));
            Assert.That(marks[0].Color, Is.EqualTo(new float4(1f, 0.5f, 0.2f, 1f)));
            Assert.That(marks[0].Life, Is.EqualTo(1f), "a kill's scar lasts the usual time");
            blob.Dispose();
        }

        [Test]
        public void Update_EnemyHitNotKilled_AppendsItsHitBurstWhereTheBulletLanded()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            var enemy = CreateEnemy(new float2(3f, 4f), health: 5, scoreValue: 10);
            entityManager.AddComponentData(enemy, new Explosion { SparkCount = 8, Trauma = 0.2f, HitSparkCount = 3, HitTrauma = 0f });
            CreatePlayerBullet(new float2(3.2f, 4f), damage: 1);

            Step();

            var events = entityManager.GetBuffer<ExplosionEvent>(effects);
            Assert.That(events.Length, Is.EqualTo(1));
            Assert.That(events[0].Position, Is.EqualTo(new float2(3.2f, 4f)));
            Assert.That(events[0].Explosion.SparkCount, Is.EqualTo(3), "the hit burst, not the kill burst");
            Assert.That(events[0].Explosion.Trauma, Is.EqualTo(0f));
            Assert.That(GetGameState().EnemyHits, Is.EqualTo(1), "counted for the hit sound");
        }

        // The player has no Dead tag: its death burst is PlayerLifeSystem's, so a fatal hit adds no hit burst.
        [Test]
        public void Update_PlayerHitToZero_AddsNoHitBurst()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            var player = CreatePlayer(float2.zero, health: 1, invulnerabilityRemaining: 0f, onHit: 1f);
            entityManager.AddComponentData(player, new Explosion { SparkCount = 40, HitSparkCount = 10, HitTrauma = 0.3f });
            CreateEnemyBullet(float2.zero, damage: 1);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(0));
            Assert.That(entityManager.GetBuffer<ExplosionEvent>(effects).Length, Is.EqualTo(0));
            Assert.That(GetGameState().EnemyHits, Is.EqualTo(0), "the player's hits aren't enemy hits");
        }

        [Test]
        public void Update_EnemyKilled_PostsItsRoundScaledScoreForTheHud()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ScorePopup>(effects);
            entityManager.CreateSingleton(new WinRules { ScoreBonusPerRound = 0.5f });
            var state = GetGameState();
            state.RoundsCleared = 2;
            entityManager.SetComponentData(entityManager.CreateEntityQuery(typeof(GameState)).GetSingletonEntity(), state);
            CreateEnemy(new float2(3f, 4f), health: 1, scoreValue: 100);
            CreatePlayerBullet(new float2(3f, 4f), damage: 1);

            Step();

            var popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups.Length, Is.EqualTo(1));
            Assert.That(popups[0].Value, Is.EqualTo(200), "100 x (1 + 2 rounds x 0.5)");
            Assert.That(popups[0].Position, Is.EqualTo(new float2(3f, 4f)));
            Assert.That(popups[0].Sequence, Is.EqualTo(1));
            Assert.That(GetGameState().Score, Is.EqualTo(200));
        }

        // The HUD reads by sequence and never clears the buffer, so the simulation keeps it bounded.
        [Test]
        public void Update_ManyKills_KeepsOnlyTheNewestPopupsWithRisingSequence()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ScorePopup>(effects);
            for (var i = 0; i < ScorePopup.Capacity + 5; i++)
            {
                var position = new float2(i * 3f, 0f);
                CreateEnemy(position, health: 1, scoreValue: 10);
                CreatePlayerBullet(position, damage: 1);
            }

            Step();

            var popups = entityManager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups.Length, Is.EqualTo(ScorePopup.Capacity));
            Assert.That(popups[popups.Length - 1].Sequence, Is.EqualTo(ScorePopup.Capacity + 5));
        }

        [Test]
        public void Update_PlayerBulletOutOfReach_NothingHappens()
        {
            var enemy = CreateEnemy(float2.zero, health: 5, scoreValue: 10);
            var bullet = CreatePlayerBullet(new float2(50f, 50f), damage: 3);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(enemy).Value, Is.EqualTo(5));
            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.False);
        }

        [Test]
        public void Update_EnemyKilledByTwoBulletsInSameStep_ScoreIncreasesByScoreValueExactlyOnce()
        {
            var enemy = CreateEnemy(float2.zero, health: 1, scoreValue: 10);
            CreatePlayerBullet(float2.zero, damage: 1);
            CreatePlayerBullet(float2.zero, damage: 1);

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(enemy), Is.True);
            Assert.That(GetGameState().Score, Is.EqualTo(10));
        }

        [Test]
        public void Update_InvulnerablePlayer_IgnoresEnemyBulletAndBulletNotConsumed()
        {
            var player = CreatePlayer(float2.zero, health: 10, invulnerabilityRemaining: 1f, onHit: 2f);
            var bullet = CreateEnemyBullet(float2.zero, damage: 5);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(10));
            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.False);
        }

        [Test]
        public void Update_TwoSimultaneousLethalBullets_CountOnePlayerHit()
        {
            CreatePlayer(float2.zero, health: 1, invulnerabilityRemaining: 0f, onHit: 1f);
            CreateEnemyBullet(float2.zero, damage: 1);
            CreateEnemyBullet(float2.zero, damage: 1);
            Step();
            Assert.That(GetGameState().PlayerHits, Is.EqualTo(1));
        }

        [Test]
        public void Update_EnemyBulletHitsPlayer_SetsInvulnerabilityRemainingToOnHit()
        {
            var player = CreatePlayer(float2.zero, health: 10, invulnerabilityRemaining: 0f, onHit: 2f);
            CreateEnemyBullet(float2.zero, damage: 3);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(7));
            Assert.That(GetGameState().PlayerHits, Is.EqualTo(1));
            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.EqualTo(2f));
        }

        [Test]
        public void Update_PartOfABodyHit_TheHitLandsOnTheBody_ThePartLivesOn()
        {
            var body = Body(health: 3, scoreValue: 0);
            var part = CreatePart(float2.zero, body);
            CreatePlayerBullet(float2.zero, damage: 1);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(body).Value, Is.EqualTo(2));
            Assert.That(entityManager.IsComponentEnabled<Dead>(part), Is.False, "the body's own system plays its death out");
            Assert.That(GetGameState().EnemyHits, Is.EqualTo(1));
        }

        [Test]
        public void Update_BodyBroughtDownThroughTwoParts_ScoresOnceAsOneKill()
        {
            var body = Body(health: 1, scoreValue: 10);
            CreatePart(float2.zero, body);
            CreatePart(new float2(3f, 0f), body);
            CreatePlayerBullet(float2.zero, damage: 1);
            CreatePlayerBullet(new float2(3f, 0f), damage: 1);

            Step();

            Assert.That(GetGameState().Kills, Is.EqualTo(1));
            Assert.That(GetGameState().Score, Is.EqualTo(10));
            Assert.That(entityManager.GetComponentData<Health>(body).Value, Is.EqualTo(0));
        }

        [Test]
        public void Update_PlayerRamsAPart_OnlyThePlayerIsHurt()
        {
            var body = Body(health: 3, scoreValue: 0);
            var part = CreatePart(float2.zero, body);
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(2));
            Assert.That(entityManager.GetComponentData<Health>(body).Value, Is.EqualTo(3));
            Assert.That(entityManager.IsComponentEnabled<Dead>(part), Is.False);
        }

        [Test]
        public void Update_EnemyBulletReachesTheShield_CostsAPoint_TheShipIsUntouched()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 50);
            var bullet = CreateEnemyBullet(new float2(1.2f, 0f), damage: 1);

            Step();

            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(49));
            Assert.That(GetGameState().PlayerHits, Is.Zero);
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.True);
            Assert.That(entityManager.GetComponentData<Invulnerability>(player).Remaining, Is.Zero, "no i-frames: the ship wasn't hit");
        }

        [Test]
        public void Update_ShieldEmpty_TheBulletPassesItsReach()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 0);
            var bullet = CreateEnemyBullet(new float2(1.2f, 0f), damage: 1);

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(bullet), Is.False);
        }

        [Test]
        public void Update_InvulnerableButShielded_TheShieldStillTakesTheBullet()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 1f, onHit: 1f);
            AddShield(player, points: 50);
            CreateEnemyBullet(new float2(1.2f, 0f), damage: 1);

            Step();

            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(49));
        }

        [Test]
        public void Update_EnemyTouchesAStrongerShield_TheEnemyDies_TheShieldPaysItsHealth()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 50);
            var enemy = CreateEnemy(new float2(1.5f, 0f), health: 3, scoreValue: 10);

            Step();

            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(47));
            Assert.That(entityManager.IsComponentEnabled<Dead>(enemy), Is.True);
            Assert.That(GetGameState().Kills, Is.EqualTo(1), "a kill, scored");
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
        }

        [Test]
        public void Update_EnemyTouchesAWeakerShield_TheShieldBreaks_TheEnemyKeepsTheRest()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 50);
            var enemy = CreateEnemy(new float2(1.5f, 0f), health: 80, scoreValue: 10);

            Step();

            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.Zero);
            Assert.That(entityManager.GetComponentData<Shield>(player).Level, Is.Zero, "gone, level and all");
            Assert.That(entityManager.GetComponentData<Shield>(player).BreakScarsLeft, Is.EqualTo(4), "its outlines to leave");
            Assert.That(entityManager.GetComponentData<Shield>(player).BrokeWhere, Is.EqualTo(float2.zero), "where the ship was");
            Assert.That(entityManager.GetComponentData<Health>(enemy).Value, Is.EqualTo(30));
            Assert.That(entityManager.IsComponentEnabled<Dead>(enemy), Is.False);
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3), "out of the ship's reach");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SubmergedPart_CannotHitShipOrAbsorbShots(bool shield)
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            if (shield)
            {
                AddShield(player, points: 100);
            }

            var body = Body(60, 0);
            var link = CreatePart(float2.zero, body);
            entityManager.SetComponentData(link, default(CircleCollider));
            var shot = CreatePlayerBullet(float2.zero, 1);
            Step();
            Assert.That(entityManager.GetComponentData<Health>(body).Value, Is.EqualTo(60));
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(3));
            Assert.That(entityManager.IsComponentEnabled<Dead>(shot), Is.False);
            if (shield)
            {
                Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(100));
            }
        }

        [Test]
        public void Update_ShieldTouchesTwoPartsOfABody_TheBodyPaysOnce()
        {
            var player = CreatePlayer(float2.zero, health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 100);
            var body = Body(health: 60, scoreValue: 0);
            CreatePart(new float2(1.5f, 0f), body);
            CreatePart(new float2(-1.5f, 0f), body);

            Step();

            Assert.That(entityManager.GetComponentData<Health>(body).Value, Is.Zero);
            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(40));
        }

        [Test]
        public void Update_ShieldHit_LeavesItsOutline_AtMostOnceAnInterval()
        {
            var effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            entityManager.AddBuffer<ScarMark>(effects);
            var player = CreatePlayer(new float2(2f, 3f), health: 3, invulnerabilityRemaining: 0f, onHit: 1f);
            AddShield(player, points: 50);
            var builder = new BlobBuilder(Unity.Collections.Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.5f, 0f, 0.5f, 0f);
            var blob = builder.CreateBlobAssetReference<ScarShape>(Unity.Collections.Allocator.Persistent);
            builder.Dispose();
            entityManager.AddComponentData(player, new ShieldScar { Shape = blob, Color = new float4(0.4f, 1.2f, 2f, 1f) });
            CreateEnemyBullet(new float2(3.2f, 3f), damage: 1);
            CreateEnemyBullet(new float2(0.8f, 3f), damage: 1);

            Step();

            var marks = entityManager.GetBuffer<ScarMark>(effects);
            Assert.That(entityManager.GetComponentData<Shield>(player).Points, Is.EqualTo(48));
            Assert.That(marks.Length, Is.EqualTo(1), "two hits in one step, one scar");
            Assert.That(marks[0].Position, Is.EqualTo(new float2(2f, 3f)), "around the ship");
            Assert.That(marks[0].Scale, Is.EqualTo(2f), "the shield's size");
            blob.Dispose();
        }

        private Entity CreateFold(float age, float side)
        {
            var fold = new LoomFold
            {
                Age = age, Side = side, Centre = new float2(1.4f * side, 0f),
                Settings = new LoomSettings { Health = 15, Score = 500, Warning = 1.35f, CoreRadius = 0.4f, GapWidth = 2f, HalfThickness = 0.075f }
            };
            using var commands = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            fold.Spawn(commands, default);
            commands.Playback(entityManager);
            using var query = entityManager.CreateEntityQuery(typeof(LoomFold));
            using var diamonds = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var diamond in diamonds)
            {
                if (entityManager.GetComponentData<LoomFold>(diamond).Side == side)
                {
                    return diamond;
                }
            }

            throw new AssertionException("Missing Loom diamond");
        }

        private void AddShield(Entity player, int points)
        {
            entityManager.AddComponentData(player, new Shield { Points = points, Level = (points + 49) / 50, PerLevel = 50, Levels = 4, BreakScars = 4, BreakInterval = 0.07f, BreakGrowth = 1.35f, BrokeAt = Shield.Never, Radius = 1.2f, Size = 2f, ScarInterval = 0.12f, LastHitAt = Shield.Never });
        }

        private Entity Body(int health, int scoreValue)
        {
            var entity = entityManager.CreateEntity(typeof(Health), typeof(ScoreValue));
            entityManager.SetComponentData(entity, new Health { Value = health, Max = health });
            entityManager.SetComponentData(entity, new ScoreValue { Value = scoreValue });
            return entity;
        }

        // A part has no health of its own: hits on it go to the body (a worm's link and its worm).
        private Entity CreatePart(float2 position, Entity body)
        {
            var entity = entityManager.CreateEntity(typeof(EnemyTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(HealthOwner), typeof(Dead));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(entity, new CircleCollider { Radius = ColliderRadius });
            entityManager.SetComponentData(entity, new ContactDamage { Value = 1 });
            entityManager.SetComponentData(entity, new HealthOwner { Value = body });
            entityManager.SetComponentEnabled<Dead>(entity, false);
            return entity;
        }

        private Entity CreatePlayer(float2 position, int health, float invulnerabilityRemaining, float onHit)
        {
            var entity = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health), typeof(Invulnerability));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(entity, new CircleCollider { Radius = ColliderRadius });
            entityManager.SetComponentData(entity, new Health { Value = health, Max = health });
            entityManager.SetComponentData(entity, new Invulnerability { Remaining = invulnerabilityRemaining, OnHit = onHit, OnRespawn = onHit });
            return entity;
        }

        private Entity CreateEnemy(float2 position, int health, int scoreValue)
        {
            var entity = entityManager.CreateEntity(
                typeof(EnemyTag), typeof(LocalTransform), typeof(CircleCollider),
                typeof(Health), typeof(ScoreValue), typeof(ContactDamage), typeof(Dead));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(entity, new CircleCollider { Radius = ColliderRadius });
            entityManager.SetComponentData(entity, new Health { Value = health, Max = health });
            entityManager.SetComponentData(entity, new ScoreValue { Value = scoreValue });
            entityManager.SetComponentData(entity, new ContactDamage { Value = 1 });
            entityManager.SetComponentEnabled<Dead>(entity, false);
            return entity;
        }

        private Entity CreatePlayerBullet(float2 position, int damage)
        {
            return CreateBullet<PlayerBulletTag>(position, damage);
        }

        private Entity CreateEnemyBullet(float2 position, int damage)
        {
            return CreateBullet<EnemyBulletTag>(position, damage);
        }

        private Entity CreateBullet<TFaction>(float2 position, int damage)
            where TFaction : unmanaged, IComponentData
        {
            var entity = entityManager.CreateEntity(typeof(TFaction), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(entity, new CircleCollider { Radius = BulletRadius });
            entityManager.SetComponentData(entity, new ContactDamage { Value = damage });
            entityManager.SetComponentEnabled<Dead>(entity, false);
            return entity;
        }

        private GameState GetGameState()
        {
            return entityManager.CreateEntityQuery(typeof(GameState)).GetSingleton<GameState>();
        }

        private void Step()
        {
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
