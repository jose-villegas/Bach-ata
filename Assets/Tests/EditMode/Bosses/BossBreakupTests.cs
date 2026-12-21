using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Rendering;
using BachAta.Rules;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [Test]
        public void BrokenFootFallsBeforeItsLegAndTheOtherFeetStayAttached()
        {
            Start(BossGoal.Core);
            var before = manager.GetBuffer<BossJoint>(root).AsNativeArray().ToArray();
            var toe = System.Array.FindIndex(before, joint => joint.StepGroup != 0);
            Assert.That(toe, Is.Positive);
            Shoot(before[toe].Part, 1000);
            var joints = manager.GetBuffer<BossJoint>(root);
            var knee = before[toe].Parent;
            var hip = before[knee].Parent;
            for (var i = 0; i < joints.Length; i++)
            {
                Assert.That(joints[i].Detached, Is.EqualTo(i == toe || i == knee || i == hip));
            }

            var plates = manager.GetBuffer<BossPlate>(root);
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            var pieces = manager.GetBuffer<BossFragment>(debris.GetSingletonEntity());
            Assert.That(pieces.Length, Is.EqualTo(4));
            var delays = new float[joints.Length];
            var first = -1f;
            foreach (var piece in pieces)
            {
                if (piece.Plate >= 0)
                {
                    var plate = plates[piece.Plate];
                    Assert.That(plate.Visible(joints[plate.To]), Is.False);
                    delays[plate.To] = -piece.Age;
                }
                else
                {
                    Assert.That(piece.Position, Is.EqualTo(before[toe].Position));
                    first = -piece.Age;
                }
            }

            Assert.That(first, Is.InRange(0f, delays[toe]));
            Assert.That(delays[toe], Is.LessThan(delays[knee]));
            Assert.That(delays[knee], Is.LessThan(delays[hip]));
            Assert.That(ReadRun().IsPlaying, Is.True);

            var oldPosition = pieces[0].Position;
            SetPhase(.35f);
            Tick<BossDebrisSystem>();
            var pending = manager.GetBuffer<BossFragment>(debris.GetSingletonEntity())[0];
            var link = manager.GetBuffer<BossPlate>(root)[pending.Plate];
            var moved = link.Pose(manager.GetBuffer<BossJoint>(root), bodies.GetSingleton<BossBody>().Scale);
            Assert.That(pending.Age, Is.Negative);
            Assert.That(pending.Shrink, Is.EqualTo(1f));
            Assert.That(math.distance(pending.Position, oldPosition), Is.GreaterThan(.01f));
            Assert.That(math.distance(pending.Position, moved.Centre), Is.LessThan(.0001f));
        }

        [Test]
        public void DebrisShrinksFromReleaseAndSlowsDownBeforeItDisappears()
        {
            var tuning = EnemySpawnerAuthoring.DefaultBoss.Breakup;
            var piece = new BossFragment { Life = tuning.FallSeconds, FinalScale = tuning.FinalScale, Spin = 1f };
            var step = piece.Life * .25f;
            piece.Advance(step, tuning);
            Assert.That(piece.Shrink, Is.InRange(.6f, .75f));
            piece.Advance(step, tuning);
            Assert.That(piece.Shrink, Is.InRange(.4f, .5f));
            var halfway = piece;
            piece.Advance(step, tuning);
            var late = piece;
            piece.Advance(step, tuning);
            Assert.That(piece.Shrink, Is.EqualTo(.25f).Within(.00001f));
            Assert.That(halfway.Shrink, Is.GreaterThan(late.Shrink));
            Assert.That(late.Shrink, Is.GreaterThan(piece.Shrink));
            var drop = late.Position.y - piece.Position.y;
            Assert.That(drop, Is.Positive.And.LessThan((halfway.Position.y - late.Position.y) * .5f));
            Assert.That(piece.Angle - late.Angle, Is.Positive.And.LessThan(late.Angle - halfway.Angle));
        }

        [TestCase(.01f, .9967f)]
        [TestCase(.5f, .8755f)]
        [TestCase(1f, .834f)]
        public void TravelDragBuildsAfterLaunchWithoutChangingSpinShrinkOrLifetime(float fraction, float reach)
        {
            var tuning = EnemySpawnerAuthoring.DefaultBoss.Breakup;
            var noDrag = tuning;
            noDrag.TravelDrag = 0f;
            var piece = new BossFragment
            {
                Life = tuning.FallSeconds, Velocity = new float2(2f, 0f), Spin = 3f, FinalScale = tuning.FinalScale,
            };
            var original = piece;
            var step = piece.Life * fraction;
            piece.Advance(step, tuning);
            original.Advance(step, noDrag);
            Assert.That(piece.Position.x / original.Position.x, Is.EqualTo(reach).Within(.0001f));
            Assert.That(piece.Position.y / original.Position.y, Is.EqualTo(reach * reach).Within(.0001f));
            Assert.That(piece.Angle, Is.EqualTo(original.Angle));
            Assert.That(piece.Shrink, Is.EqualTo(original.Shrink));
            Assert.That(piece.Age, Is.EqualTo(original.Age));
        }

        [TestCase(0f, 1.5f, 2f, -4f)]
        [TestCase(.16f, 1.41f, 1.84f, -3.312f)]
        [TestCase(.332f, 1.31325f, 1.668f, -2.64378f)]
        public void DebrisCrossingReleaseAndExpiryKeepsTheSameArcAcrossStepSizes(float drag, float midway, float x, float y)
        {
            var tuning = new BreakupSettings { Gravity = 10f, TravelDrag = drag };
            var piece = new BossFragment
            {
                Age = -.1f, Life = 1f, Velocity = new float2(2f, 1f), Spin = -3f, FinalScale = .3f,
            };
            var single = piece;
            single.Advance(1.2f, tuning);
            piece.Advance(.05f, tuning);
            Assert.That(piece.Position, Is.EqualTo(float2.zero));
            Assert.That(piece.Shrink, Is.EqualTo(1f));
            piece.Advance(.55f, tuning);
            Assert.That(piece.Position.x, Is.EqualTo(midway).Within(.00001f));
            piece.Advance(.6f, tuning);
            Assert.That(math.distance(piece.Position, new float2(x, y)), Is.LessThan(.00001f));
            Assert.That(math.distance(piece.Position, single.Position), Is.LessThan(.00001f));
            Assert.That(piece.Angle, Is.EqualTo(-3f).Within(.00001f));
            Assert.That(piece.Shrink, Is.EqualTo(piece.FinalScale).Within(.00001f));
        }

        [Test]
        public void SharedBranchesStayConnectedAndEveryPlateFallsExactlyOnce()
        {
            var shared = false;
            for (uint seed = 1; seed <= 32; seed++)
            {
                Start(BossGoal.Dismantle, seed);
                var plateCount = manager.GetBuffer<BossPlate>(root).Length;
                using var targets = parts.ToEntityArray(Allocator.Temp);
                foreach (var target in targets)
                {
                    var old = manager.GetBuffer<BossJoint>(root).AsNativeArray().ToArray();
                    var broken = System.Array.FindIndex(old, joint => joint.Part == target);
                    Shoot(target, 1000);
                    if (!manager.Exists(root))
                    {
                        continue;
                    }

                    var joints = manager.GetBuffer<BossJoint>(root);
                    Assert.That(joints[broken].Detached, Is.True);
                    shared |= old[broken].Parent > 0 && !joints[old[broken].Parent].Detached;
                    foreach (var joint in joints)
                    {
                        if (!joint.Detached && joint.Parent >= 0)
                        {
                            Assert.That(joints[joint.Parent].Detached, Is.False);
                            if (joint.Brace >= 0)
                            {
                                Assert.That(joints[joint.Brace].Detached, Is.False);
                            }
                        }
                    }
                }

                using var debris = manager.CreateEntityQuery(typeof(BossDebris));
                using var wrecks = debris.ToEntityArray(Allocator.Temp);
                var seen = new bool[plateCount];
                var count = 0;
                foreach (var wreck in wrecks)
                {
                    foreach (var piece in manager.GetBuffer<BossFragment>(wreck))
                    {
                        if (piece.Plate >= 0)
                        {
                            Assert.That(seen[piece.Plate], Is.False);
                            seen[piece.Plate] = true;
                        }

                        count++;
                    }
                }

                Assert.That(count, Is.EqualTo(targets.Length + plateCount));
            }

            Assert.That(shared, Is.True);
        }

        [TestCase(3, false)]
        [TestCase(13, true)]
        [TestCase(28, true)]
        public void DefeatKeepsOnlyHarmlessDebrisWithScarsAndMajorBursts(int cleared, bool major)
        {
            var config = StageRun(cleared);
            var tuning = manager.GetComponentData<BossSettings>(config).Breakup;
            var effects = manager.CreateEntity(typeof(ScreenShake));
            manager.AddBuffer<ScarMark>(effects);
            manager.AddBuffer<ScarLoop>(effects);
            manager.AddBuffer<ExplosionEvent>(effects);
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-.5f, 0f, .5f, 0f);
            using var stroke = builder.CreateBlobAssetReference<ScarShape>(Allocator.Persistent);
            manager.AddComponentData(config, new BossTrail { Stroke = stroke });
            StepRound();
            EnterStage();
            var joints = manager.GetBuffer<BossJoint>(root).AsNativeArray().ToArray();
            var plates = manager.GetBuffer<BossPlate>(root).AsNativeArray().ToArray();
            var centre = joints[0].Position;
            using var targets = parts.ToEntityArray(Allocator.Temp);
            foreach (var part in targets)
            {
                manager.AddComponentData(part, new Explosion { SparkPrefab = config });
                if (ReadRun().Objective == BossGoal.Dismantle || manager.GetComponentData<BossPart>(part).Role == BossRole.Core)
                {
                    manager.SetComponentEnabled<Dead>(part, true);
                }
            }

            Tick<BossVictorySystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(bodies.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter, Is.True);
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            var wreck = debris.GetSingletonEntity();
            var blasts = manager.GetBuffer<BossBlast>(wreck);
            Assert.That(blasts.Length, Is.EqualTo(major ? tuning.Blasts : 0));
            AssertReleaseOrder(joints, plates, manager.GetBuffer<BossFragment>(wreck), blasts);
            if (major)
            {
                Assert.That(blasts[blasts.Length - 1].Position, Is.EqualTo(centre));
                for (var i = 1; i < blasts.Length; i++)
                {
                    Assert.That(blasts[i].Age, Is.LessThan(blasts[i - 1].Age));
                    Assert.That(math.distance(blasts[i - 1].Position, centre), Is.InRange(.01f, tuning.BurstSpread));
                }
            }

            var clock = manager.GetBuffer<BossFragment>(wreck)[0].Age;
            var pause = manager.CreateEntity(typeof(GamePause));
            Tick<BossDebrisSystem>();
            Assert.That(manager.GetBuffer<BossFragment>(wreck)[0].Age, Is.EqualTo(clock));
            manager.DestroyEntity(pause);
            var bursts = 0;
            var falling = false;
            var painted = 0;
            var outlines = 0;
            var armor = 0;
            var state = ReadRun();
            state.Phase = GamePhase.Victory;
            manager.SetComponentData(game, state);
            world.SetTime(new TimeData(1, 1f / 60f));
            for (var i = 0; i < 240 && manager.Exists(wreck); i++)
            {
                Tick<BossDebrisSystem>();
                var events = manager.GetBuffer<ExplosionEvent>(effects);
                bursts += events.Length;
                events.Clear();
                var marks = manager.GetBuffer<ScarMark>(effects);
                var loops = manager.GetBuffer<ScarLoop>(effects);
                foreach (var loop in loops)
                {
                    Assert.That(loop.Life, Is.EqualTo(major ? tuning.MajorScarLife : tuning.ScarLife));
                    Assert.That(loop.Points.Length, Is.GreaterThanOrEqualTo(24));
                    Assert.That(math.distance(loop.Points[0], loop.Points[loop.Points.Length / 2]), Is.Positive);
                    armor += loop.Tint.Equals(BossPlating.Default.Tint) ? 1 : 0;
                }

                outlines += loops.Length;
                loops.Clear();
                foreach (var mark in marks)
                {
                    Assert.That(mark.Life, Is.EqualTo(major ? tuning.MajorScarLife : tuning.ScarLife));
                    falling |= mark.Position.y < centre.y - 3f;
                }

                painted += marks.Length;
                marks.Clear();
                commands.Update();
            }

            Assert.That(tuning.MajorScarLife, Is.GreaterThan(tuning.ScarLife));
            Assert.That(painted, Is.GreaterThan(100));
            Assert.That(armor, Is.EqualTo(plates.Length));
            Assert.That(outlines, Is.EqualTo(plates.Length + targets.Length));
            Assert.That(falling, Is.True);
            Assert.That(bursts, Is.EqualTo(major ? tuning.Blasts : 0));
            Assert.That(debris.IsEmptyIgnoreFilter, Is.True);
            Assert.That(ReadRun(), Is.EqualTo(state));
        }

        [Test]
        public void ScarFollowsTheMovingMirroredBladeAndTheCurledCore()
        {
            var effects = manager.CreateEntity();
            var loops = manager.AddBuffer<ScarLoop>(effects);
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            var plating = BossPlating.Default;
            var debris = new BossDebris { Seed = 47, ScarLife = 1f };
            var piece = new BossFragment
            {
                Role = BossRole.Frame, Kind = PlateKind.Blade, Position = new float2(-1, 3),
                Angle = .73f, Size = new float2(1.42f, -.61f), Age = 1, Life = 1, FinalScale = settings.Breakup.FinalScale,
            };
            BossScars.Fragment(loops, piece, debris, settings, plating);
            piece.Role = BossRole.Core;
            BossScars.Fragment(loops, piece, debris, settings, plating);
            var blade = new BossPlateShape(debris.Seed, PlateKind.Blade, plating.Blade);
            var core = new BossOutline(debris.Seed, settings.Core);
            var undo = float2x2.Rotate(-piece.Angle);
            foreach (var point in loops[0].Points)
            {
                var local = math.mul(undo, point - piece.Position) / (piece.Size * .5f * piece.FinalScale);
                Assert.That(blade.Distance(local), Is.EqualTo(1f).Within(.00001f));
            }

            foreach (var point in loops[1].Points)
            {
                var local = math.mul(undo, point - piece.Position) / (piece.Size * .5f * piece.FinalScale);
                Assert.That(core.Distance(local), Is.Zero.Within(.00001f));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LeavingTheBattleCancelsPendingExplosions(bool quit)
        {
            StageRun(13);
            StepRound();
            EnterStage();
            SetPhase(.85f);
            manager.SetComponentEnabled<Dead>(Part(BossRole.Core), true);
            Tick<BossVictorySystem>();
            Tick<DeathSystem>();
            commands.Update();
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            Assert.That(debris.IsEmptyIgnoreFilter, Is.False);
            if (quit)
            {
                manager.CreateEntity(typeof(QuitRequest));
                Tick<QuitSystem>();
            }
            else
            {
                manager.CreateEntity(typeof(RestartRequest));
                Tick<RestartSystem>();
            }

            Assert.That(debris.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void DefeatWaveKeepsTheScrollingGridFacingForwardAfterTheBodyIsGone()
        {
            StageRun(13);
            var field = AddGrid(.6f);
            var effects = manager.CreateEntity(typeof(ScreenShake), typeof(Shockwave));
            manager.CreateSingleton(new ShockwaveSettings { Speed = 8f, MaxRadius = 24f, GridBand = 1.5f, GridKick = 35f });
            StepRound();
            EnterStage();
            world.SetTime(new TimeData(1, 1f / 60f));
            manager.SetComponentEnabled<Dead>(Part(BossRole.Core), true);
            Tick<BossVictorySystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(bodies.IsEmptyIgnoreFilter, Is.True);
            var wave = manager.GetComponentData<Shockwave>(effects);
            Assert.That(wave.Active && !wave.Entrance, Is.True);
            var peak = 0f;
            for (var i = 0; i < 210; i++)
            {
                Tick<BossDebrisSystem>();
                Tick<ShockwaveSystem>();
                Tick<GridSystem>();
                commands.Update();
                var grid = manager.GetComponentData<Grid>(field);
                var offsets = manager.GetBuffer<GridDisplacement>(field);
                Assert.That(MinimumArea(grid, offsets), Is.Positive, $"Frame {i}");
                peak = math.max(peak, math.length(OffsetAt(field, new float2(0f, -1.5f))));
            }

            Assert.That(peak, Is.GreaterThan(.5f));
        }

        private static void AssertReleaseOrder(BossJoint[] joints, BossPlate[] plates, DynamicBuffer<BossFragment> pieces,
            DynamicBuffer<BossBlast> blasts)
        {
            var first = new float[joints.Length];
            var last = new float[joints.Length];
            System.Array.Fill(first, float.MaxValue);
            foreach (var piece in pieces)
            {
                if (piece.Plate < 0)
                {
                    continue;
                }

                var index = plates[piece.Plate].To;
                first[index] = math.min(first[index], -piece.Age);
                last[index] = math.max(last[index], -piece.Age);
            }

            for (var i = 1; i < joints.Length; i++)
            {
                Assert.That(first[joints[i].Parent], Is.GreaterThan(last[i]));
                if (joints[i].Brace >= 0)
                {
                    Assert.That(first[joints[i].Brace], Is.GreaterThan(last[i]));
                }
            }

            if (blasts.Length > 0)
            {
                Assert.That(first[0], Is.GreaterThanOrEqualTo(-blasts[blasts.Length - 1].Age));
            }
        }
    }
}
