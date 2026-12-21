using System.Collections.Generic;
using System.IO;
using BachAta.Bosses;
using BachAta.Bots;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace BachAta.Tests.Bots
{
    internal class BotTests
    {
        private static readonly float2 Field = new(4.5f, 8f);
        private const float BulletRadius = 0.09f;
        private const float ShipRadius = 0.12f;
        private const float ShipSpeed = 9f;
        private static readonly BotPickup[] NoPickups = new BotPickup[0];
        private static readonly float2 Limit = Field - 0.5f;
        private static readonly float2 Home = new(0f, -5.76f);

        [Test]
        public void TryParse_ReadsTheSpec_AndKnowsBothSkills()
        {
            Assert.That(BotLaunch.TryParse("skill=expert runs=20 minutes=12.5 tag=n1", out var launch), Is.True);
            Assert.That(launch.Skill.Name, Is.EqualTo("expert"));
            Assert.That(launch.Runs, Is.EqualTo(20));
            Assert.That(launch.Minutes, Is.EqualTo(12.5f));
            Assert.That(launch.Tag, Is.EqualTo("n1"));

            Assert.That(BotLaunch.TryParse("skill=Average", out launch), Is.True);
            Assert.That(launch.Skill.Name, Is.EqualTo("average"));
            Assert.That(launch.Runs, Is.EqualTo(0), "endless");
            Assert.That(launch.Minutes, Is.EqualTo(30f));
            Assert.That(launch.Tag, Is.EqualTo("average"), "the skill names the report");
        }

        [Test]
        public void TryParse_WithoutAKnownSkill_IsNoBot()
        {
            Assert.That(BotLaunch.TryParse(null, out _), Is.False);
            Assert.That(BotLaunch.TryParse("runs=3", out _), Is.False);
            Assert.That(BotLaunch.TryParse("skill=godlike", out _), Is.False);
        }

        [Test]
        public void TheExpert_ReactsFaster_AndSeesFurther()
        {
            Assert.That(BotSkill.Expert.ReactionTime, Is.LessThan(BotSkill.Average.ReactionTime));
            Assert.That(BotSkill.Expert.SightRadius, Is.GreaterThan(BotSkill.Average.SightRadius));
            Assert.That(BotSkill.Expert.Wobble, Is.EqualTo(0f));
            Assert.That(BotSkill.Expert.LapseInterval, Is.EqualTo(0f));
        }

        [Test]
        public void Recall_SeesNothingUntilAReactionTimeHasPassed()
        {
            var sight = new BotSight();
            var recalled = new List<BotThreat>();
            sight.Look(0f).Threats.Add(new BotThreat(new float2(0f, 3f), float2.zero, BulletRadius, true));
            sight.Recall(0.1f, 0.25f, recalled);
            Assert.That(recalled, Is.Empty);

            sight.Look(0.1f);
            sight.Recall(0.3f, 0.25f, recalled);
            Assert.That(recalled, Has.Count.EqualTo(1));
        }

        [Test]
        public void Recall_CarriesWhatItSawOnAlongItsVelocity()
        {
            var sight = new BotSight();
            var recalled = new List<BotThreat>();
            sight.Look(0f).Threats.Add(new BotThreat(new float2(0f, 3f), new float2(0f, -4f), BulletRadius, true));
            sight.Recall(0.5f, 0.3f, recalled);
            Assert.That(recalled[0].Position.y, Is.EqualTo(1f).Within(1e-5f), "3 - 4 * 0.5");
        }

        [Test]
        public void Recall_MissesWhatAppearedWithinTheReactionTime()
        {
            var sight = new BotSight();
            var recalled = new List<BotThreat>();
            sight.Look(0f);
            sight.Look(0.2f).Threats.Add(new BotThreat(new float2(0f, 1f), float2.zero, BulletRadius, true));
            sight.Recall(0.3f, 0.3f, recalled);
            Assert.That(recalled, Is.Empty, "the bullet fired at 0.2 s is not seen until 0.5 s");
            sight.Recall(0.55f, 0.3f, recalled);
            Assert.That(recalled, Has.Count.EqualTo(1));
        }

        [TestCase(true, ArmIntent.Pin)]
        [TestCase(false, ArmIntent.Pin)]
        [TestCase(true, ArmIntent.Strike)]
        [TestCase(false, ArmIntent.Strike)]
        public void WarnedArmMovesTheBotBeforeItsOrdinaryDodgeWindow(bool expert, ArmIntent intent)
        {
            var skill = expert ? BotSkill.Expert : BotSkill.Average;
            var arms = EnemySpawnerAuthoring.DefaultBoss.Arms;
            var pin = intent == ArmIntent.Pin;
            var arm = new BossArm
            {
                Intent = intent, Action = pin ? arms.Pin : arms.Strike, Target = Home,
                HalfLength = pin ? arms.PinLength * .5f : 0f,
            };
            var pilot = new BotPilot(skill, 1);
            var control = new BotPilot(skill, 1);
            var unmarked = Home;
            var sight = new BotSight();
            var recalled = new List<BotThreat>();
            var pickup = new[] { new BotPickup(Home, true) };
            var ship = Home;
            var firstDodge = float.MaxValue;
            const float step = .01f;
            for (var i = 0; i * step < arm.Action.Warning + arm.Action.Hold; i++)
            {
                arm.Age = i * step;
                sight.Look(arm.Age).Arm = arm;
                var view = sight.Recall(arm.Age, skill.ReactionTime, recalled);
                var target = pilot.Steer(Ship(ship), Field, recalled, pickup, step, view);
                ship = Advance(ship, target, step);
                var baseline = control.Steer(Ship(unmarked), Field, recalled, pickup, step);
                unmarked = Advance(unmarked, baseline, step);
                if (math.distance(ship, unmarked) > .3f)
                {
                    firstDodge = math.min(firstDodge, arm.Age);
                }

                Assert.That(arm.Touches(ship, ShipRadius), Is.False, $"Contact at {arm.Age}: {ship}");
            }

            Assert.That(firstDodge, Is.InRange(skill.ReactionTime, arm.Action.Warning - skill.Horizon));
        }

        [Test]
        public void Recall_DelaysCuesAndForgetsThemWhenTheRunRestarts()
        {
            var sight = new BotSight();
            var threats = new List<BotThreat>();
            sight.Look(0f).Arm = new BossArm { Intent = ArmIntent.Strike, Target = Home };
            sight.Look(.1f);
            Assert.That(sight.Recall(.14f, .15f, threats), Is.Null);
            var seen = sight.Recall(.2f, .15f, threats);
            Assert.That(seen.Arm.Intent, Is.EqualTo(ArmIntent.Strike));
            Assert.That(seen.Age, Is.EqualTo(.2f));
            Assert.That(sight.Recall(.26f, .15f, threats).Arm.Intent, Is.EqualTo(ArmIntent.None));
            Assert.That(sight.Look(.3f).Arm.Intent, Is.EqualTo(ArmIntent.None));
            sight.Clear();
            Assert.That(sight.Recall(2f, .15f, threats), Is.Null);
        }

        [Test]
        public void NearbyBulletCanOverrideThePreferredSideOfAWarnedPin()
        {
            var view = new BotGlimpse
            {
                Age = .15f,
                Arm = new BossArm
                {
                    Intent = ArmIntent.Pin, Action = EnemySpawnerAuthoring.DefaultBoss.Arms.Pin,
                    Target = Home, HalfLength = 1.75f,
                },
            };
            var pickups = new[] { new BotPickup(Home, true) };
            var clear = new BotPilot(BotSkill.Expert, 1).Steer(Ship(Home), Field, view.Threats, pickups, .1f, view);
            Assert.That(clear.x, Is.Positive);
            view.Threats.Add(new BotThreat(Home + new float2(.45f, .3f), new float2(0f, -6f), BulletRadius, true));
            var dodge = new BotPilot(BotSkill.Expert, 1).Steer(Ship(Home), Field, view.Threats, pickups, .1f, view);
            Assert.That(dodge.x, Is.Negative);
        }

        [TestCase(ArmIntent.Guard, false, 0f)]
        [TestCase(ArmIntent.Pin, true, 0f)]
        [TestCase(ArmIntent.Strike, false, 1.4f)]
        public void HarmlessArmsDoNotDriveThePilotAway(ArmIntent intent, bool spent, float age)
        {
            var view = new BotGlimpse
            {
                Age = .15f,
                Arm = new BossArm
                {
                    Intent = intent, Action = EnemySpawnerAuthoring.DefaultBoss.Arms.Strike, Target = Home,
                    Spent = spent, Age = age,
                },
            };
            var pilot = new BotPilot(BotSkill.Expert, 1);
            var target = pilot.Steer(Ship(Home), Field, view.Threats, new[] { new BotPickup(Home, true) }, .1f, view);
            Assert.That(target, Is.EqualTo(Home));
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void VisibleLoomThreadsGuideTheShipBeforeTheSweepAndReleaseTheBrokenSide(float side)
        {
            var fold = new LoomFold
            {
                Centre = new float2(-side, 4.5f), Side = side, Age = .8f, Speed = 3.3f, Width = 5f,
                Settings = new LoomSettings
                {
                    Warning = 1.35f, Sweep = 3.9f, WarpSeconds = .3f, GrowSeconds = .25f,
                    WeaveSeconds = .65f, CoreRadius = .4f, HalfThickness = .075f,
                },
            };
            var sight = new BotSight();
            sight.Look(0f).SeeFold(fold);
            var recalled = new List<BotThreat>();
            var view = sight.Recall(.3f, .3f, recalled);
            Assert.That(recalled, Is.Empty);
            var pilot = new BotPilot(BotSkill.Average, 1);
            var target = pilot.Steer(Ship(Home), Field, recalled, NoPickups, .1f, view);
            Assert.That(target.x * side, Is.LessThan(-.5f));
            sight.Recall(.65f, .3f, recalled);
            Assert.That(recalled, Has.Count.EqualTo(2));
            Assert.That(recalled[1].ThreadSide, Is.EqualTo(side));
            Assert.That(recalled[1].Position.y, Is.EqualTo(4.5f - .1f * fold.Speed).Within(.0001f));
            sight.Recall(5f, .3f, recalled);
            Assert.That(recalled, Is.Empty);
            Assert.That(view.ThroughGap(Ship(Home), Home, .3f), Is.EqualTo(Home));
            view.Reset(1f);
            fold.Spent = true;
            view.SeeFold(fold);
            Assert.That(view.ThroughGap(Ship(Home), Home, .3f), Is.EqualTo(Home));
            fold.Spent = false;
            fold.Age = .4f;
            view.SeeFold(fold);
            Assert.That(view.ThroughGap(Ship(Home), Home, .3f), Is.EqualTo(Home));
        }

        [Test]
        public void Cost_AMoveIntoABulletsPath_CostsMoreThanOneOutOfIt()
        {
            var ship = Ship(Home);
            var bullet = new[] { new BotThreat(Home + new float2(1f, 2f), new float2(0f, -5f), BulletRadius, true) };
            var into = BotPilot.Cost(ship, new float2(1f, 0f), 0.12f, Home, bullet, 0.8f, 0.3f);
            var away = BotPilot.Cost(ship, new float2(-1f, 0f), 0.12f, Home, bullet, 0.8f, 0.3f);
            Assert.That(into, Is.GreaterThan(away + 10f), "a hit");
        }

        [Test]
        public void TheExpert_SlipsABulletAimedStraightAtIt()
        {
            var bullet = new[] { new BotThreat(Home + new float2(0f, 4f), new float2(0f, -6f), BulletRadius, true) };
            Assert.That(Fly(BotSkill.Expert, Home, bullet, 1.5f), Is.GreaterThan(0f));
        }

        [Test]
        public void TheExpert_ThreadsAFanOfBullets()
        {
            // Seven bullets fanned from above at the ship, 0.6 units apart at its height.
            var threats = new List<BotThreat>();
            var source = Home + new float2(0f, 5f);
            for (var i = -3; i <= 3; i++)
            {
                var velocity = math.normalize(Home + new float2(i * 0.6f, 0f) - source) * 6f;
                threats.Add(new BotThreat(source, velocity, BulletRadius, true));
            }

            Assert.That(Fly(BotSkill.Expert, Home, threats, 2f), Is.GreaterThan(0f));
        }

        [Test]
        public void TheExpert_KeepsClearOfARam()
        {
            var ram = new[] { new BotThreat(Home + new float2(0.2f, 3f), new float2(0f, -3f), 0.35f, false) };
            Assert.That(Fly(BotSkill.Expert, Home, ram, 2f), Is.GreaterThan(0f));
        }

        [Test]
        public void Steer_IgnoresABulletBeyondItsSight()
        {
            var far = new[] { new BotThreat(Home + new float2(0f, BotSkill.Average.SightRadius + 0.5f), new float2(0f, -0.01f), BulletRadius, true) };
            Assert.That(
                Settled(BotSkill.Average, Home, far, 3),
                Is.EqualTo(Settled(BotSkill.Average, Home, new BotThreat[0], 3)));
        }

        [Test]
        public void Steer_GoesForAPickupInReach_ButNotOneTooFar()
        {
            var ship = Home;
            var near = new[] { new BotPickup(ship + new float2(2f, 0.5f), false) };
            var far = new[] { new BotPickup(ship + new float2(4f, 4f), false) };
            var pilot = new BotPilot(BotSkill.Average, 1);
            Assert.That(pilot.Steer(Ship(ship), Field, new BotThreat[0], near, 0.5f).x, Is.GreaterThan(ship.x + 0.5f));
            Assert.That(BotSkill.Average.PickupReach, Is.LessThan(math.length(far[0].Position - ship)));
            Assert.That(BotSkill.Expert.PickupReach, Is.GreaterThan(math.length(far[0].Position - ship)));
        }

        [Test]
        public void Steer_ALapse_CarriesTheHeadingOnUnchanged()
        {
            var ship = Ship(Home);
            var pilot = new BotPilot(BotSkill.Average, 3);
            var none = new BotThreat[0];
            var lapses = 0;
            var last = pilot.Steer(ship, Field, none, NoPickups, 0.02f) - ship.Position;
            for (var i = 0; i < 6000; i++)
            {
                var heading = pilot.Steer(ship, Field, none, NoPickups, 0.02f) - ship.Position;
                lapses += math.all(heading == last) ? 1 : 0;
                last = heading;
            }

            // About one 0.5 s lapse per 10 s: 120 s of frames hold about 6 s still.
            Assert.That(lapses * 0.02f, Is.InRange(2f, 15f));
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void Recall_LoomOnlyBlocksItsOwnSideAsItTravels(float side)
        {
            var sight = new BotSight();
            sight.Look(0f).Threats.Add(new BotThreat(new float2(side, 2f), new float2(0f, -4f), 0.1f, false, side));
            var recalled = new List<BotThreat>();
            sight.Recall(0.25f, 0.2f, recalled);
            Assert.That(recalled[0].DistanceSq(float2.zero, 0.25f), Is.EqualTo(1f));
            Assert.That(recalled[0].DistanceSq(new float2(3f * side, 0f), 0.25f), Is.Zero);
            Assert.That(recalled[0].DistanceSq(new float2(-3f * side, 0f), 0.25f), Is.EqualTo(16f));
        }

        [Test]
        public void Sight_SeesAWormOnlyOnceItEmerges()
        {
            using var world = new World("BotSight");
            var manager = world.EntityManager;
            var link = manager.CreateEntity(typeof(WormLink), typeof(LocalTransform), typeof(CircleCollider));
            Assert.That(BotDirector.TrySeeEnemy(manager, link, out _), Is.False);
            manager.SetComponentData(link, new CircleCollider { Radius = 0.2f });
            Assert.That(BotDirector.TrySeeEnemy(manager, link, out var threat), Is.True);
            Assert.That(threat.Radius, Is.EqualTo(0.2f));
        }

        [Test]
        public void Sight_IgnoresHarmlessBossPartsUntilTheyFinishForming()
        {
            using var world = new World("BotSight");
            var manager = world.EntityManager;
            var part = manager.CreateEntity(typeof(BossPart), typeof(BossForming), typeof(LocalTransform), typeof(CircleCollider));
            manager.SetComponentData(part, new CircleCollider { Radius = .4f });
            Assert.That(BotDirector.TrySeeEnemy(manager, part, out _), Is.False);
            manager.SetComponentEnabled<BossForming>(part, false);
            Assert.That(BotDirector.TrySeeEnemy(manager, part, out var threat), Is.True);
            Assert.That(threat.IsBossPart, Is.True);
        }

        [Test]
        public void Report_NewLifeFromAHeart_IsNotAHit()
        {
            BotLaunch.TryParse("skill=average", out var launch);
            var report = new BotReport(Path.GetTempPath(), launch);
            report.BeginRun(0f);
            var health = new Health { Max = 3, Value = 3 };
            var state = new GameState { MaxLives = 3, Lives = 2, PlayerHits = 3 };
            report.ObserveHits(state.PlayerHits);
            PickupSystem.Heal(ref health, ref state, 1);
            report.ObserveHits(state.PlayerHits);
            Assert.That(health.Value, Is.EqualTo(1));
            Assert.That(report.Run.hitsTaken, Is.EqualTo(3));
        }

        [Test]
        public void Report_WritesOneLinePerRun_WithItsLevelsAndDeaths()
        {
            var folder = Path.Combine(Path.GetTempPath(), "bot-report-test");
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            BotLaunch.TryParse("skill=average tag=t1", out var launch);
            var report = new BotReport(folder, launch);
            report.BeginRun(0f);
            report.ObserveHits(1);
            report.Power(2);
            report.EndLevel("cleared", 60f, 5000, 40, 5);
            report.BeginLevel(60f, 5000, 40, 5);
            report.ObserveHits(2);
            report.ObserveHits(2);
            report.LifeLost(75f, "worm", 3, 2);
            report.EndRun("gameover", 90f, 6500, 52, 6);
            report.BeginRun(0f);
            report.EndRun("timeout", 1800f, 100, 1, 0);

            var lines = File.ReadAllLines(Path.Combine(folder, "t1.jsonl"));
            Assert.That(lines, Has.Length.EqualTo(2));
            var run = JsonUtility.FromJson<BotRunRecord>(lines[0]);
            Assert.That(run.skill, Is.EqualTo("average"));
            Assert.That(run.run, Is.EqualTo(1));
            Assert.That(run.outcome, Is.EqualTo("gameover"));
            Assert.That(run.levelsCleared, Is.EqualTo(1));
            Assert.That(run.hitsTaken, Is.EqualTo(2));
            Assert.That(run.livesLost, Is.EqualTo(1));
            Assert.That(run.peakPower, Is.EqualTo(2));
            Assert.That(run.levels, Has.Length.EqualTo(2));
            Assert.That(run.levels[1].outcome, Is.EqualTo("died"));
            Assert.That(run.levels[1].hitsTaken, Is.EqualTo(1));
            Assert.That(run.levels[1].seconds, Is.EqualTo(30f));
            Assert.That(run.levels[1].score, Is.EqualTo(1500));
            Assert.That(run.levels[1].rounds, Is.EqualTo(1));
            Assert.That(run.deaths[0].cause, Is.EqualTo("worm"));
            Assert.That(run.deaths[0].level, Is.EqualTo(2));
            Assert.That(JsonUtility.FromJson<BotRunRecord>(lines[1]).run, Is.EqualTo(2));
            Assert.That(lines[0], Does.Not.Contain("startScore"), "bookkeeping stays out of the report");
            Directory.Delete(folder, true);
        }

        // Where the pilot's target ends up after a second of the same view.
        private static float2 Settled(BotSkill skill, float2 ship, IReadOnlyList<BotThreat> threats, uint seed = 1)
        {
            var pilot = new BotPilot(skill, seed);
            var target = ship;
            for (var i = 0; i < 50; i++)
            {
                target = pilot.Steer(Ship(ship), Field, threats, NoPickups, 0.02f);
            }

            return target;
        }

        private static BotShip Ship(float2 position)
        {
            return new BotShip(position, ShipSpeed, Limit, ShipRadius);
        }

        private static float2 Advance(float2 ship, float2 target, float step)
        {
            return PlayerMovementSystem.StepToward(ship, math.clamp(target, -Limit, Limit), ShipSpeed * step);
        }

        // Flies the ship as the game does (to the bot's target at full speed) while the threats move
        // on; the least room there ever was between hitboxes, below zero for a hit.
        private static float Fly(BotSkill skill, float2 start, IReadOnlyList<BotThreat> threats, float seconds)
        {
            const float Step = 1f / 60f;
            var pilot = new BotPilot(skill, 1);
            var ship = start;
            var seen = new List<BotThreat>();
            var least = float.MaxValue;
            for (var time = 0f; time < seconds; time += Step)
            {
                seen.Clear();
                foreach (var threat in threats)
                {
                    var position = threat.Position + threat.Velocity * time;
                    seen.Add(new BotThreat(position, threat.Velocity, threat.Radius, threat.IsBullet));
                    least = math.min(least, math.distance(ship, position) - ShipRadius - threat.Radius);
                }

                ship = Advance(ship, pilot.Steer(Ship(ship), Field, seen, NoPickups, Step), Step);
            }

            return least;
        }
    }
}
