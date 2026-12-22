using System.Collections;
using System.Linq;
using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Scores;
using BachAta.Rendering;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;

namespace BachAta.Tests.PlayMode
{
    internal class BossStageTests
    {
        [UnityTest]
        public IEnumerator BridgesKeepBothPhrasesInStepThroughPitchChanges()
        {
            var cues = MusicFlow.Tuning.Default.BossReturnCues;
            yield return CheckBridge(cues[2], 33.23f, 94.5f);
            yield return CheckBridge(cues[3], 45.33f, 61.27f);
        }

        private static IEnumerator CheckBridge(MusicFlow.ReturnCue cue, float offset, float entry)
        {
            var host = new GameObject("Bridge test");
            var clip = AudioClip.Create("Silent timeline", 100 * 8000, 1, 8000, false);
            try
            {
                var main = host.AddComponent<AudioSource>();
                var bridge = host.AddComponent<AudioSource>();
                var theme = new ThemeBridge(main, bridge);
                main.clip = clip;
                main.loop = true;
                main.Play();
                theme.Begin(cue);
                var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                var heardBridge = false;
                var heardBoth = false;
                while (bridge.clip != null && Time.realtimeSinceStartup < deadline)
                {
                    var position = bridge.time;
                    theme.Update(.5f, position < cue.Exit - 1f ? 2f : .88f);
                    if (position > cue.Start + 1f && position < cue.Exit - .3f)
                    {
                        Assert.That(theme.Lead, Is.SameAs(bridge));
                        Assert.That(main.volume, Is.Zero);
                        Assert.That(main.time - position, Is.EqualTo(offset).Within(.05f));
                        heardBridge = true;
                    }

                    if (bridge.clip != null && main.volume > 0f && bridge.volume > 0f)
                    {
                        Assert.That(main.volume * main.volume + bridge.volume * bridge.volume, Is.EqualTo(.25f).Within(.001f));
                        heardBoth = true;
                    }

                    yield return null;
                }

                Assert.That(heardBridge && heardBoth, Is.True);
                Assert.That(bridge.clip, Is.Null);
                Assert.That(main.time, Is.EqualTo(entry).Within(.3f));
                Assert.That(main.isPlaying, Is.True);
                Assert.That(main.volume, Is.EqualTo(.5f));
                theme.Begin(cue);
                theme.Stop();
                yield return null;
                Assert.That(bridge.clip, Is.Null);
                Assert.That(bridge.isPlaying, Is.False);
            }
            finally
            {
                Object.Destroy(host);
                Object.Destroy(clip);
            }
        }

        [UnityTest]
        public IEnumerator HoverStartsInvisibleWhenRenderedBeforeTheFirstFixedStep()
        {
            yield return GameScene.Boot();
            Assert.That(GameScene.Booted(), Is.True);
            var world = World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            using var games = manager.CreateEntityQuery(typeof(GameState));
            using var bodies = manager.CreateEntityQuery(typeof(BossBody));
            using var looks = manager.CreateEntityQuery(typeof(BossLook));
            var shader = looks.GetSingleton<BossLook>().Material.Value.shader;
            var game = games.GetSingleton<GameState>();
            game.Stage = EnemySpawnerAuthoring.DefaultStages.Next(34);
            games.SetSingleton(game);
            manager.CreateEntity(typeof(BossRequest));
            world.Unmanaged.GetExistingUnmanagedSystem<BossSpawnSystem>().Update(world.Unmanaged);
            var body = bodies.GetSingleton<BossBody>();
            Assert.That(body.Entrance.Kind, Is.EqualTo(EntranceKind.Hover));
            Assert.That(body.Entrance.Beat, Is.Zero);

            var renderer = world.GetExistingSystemManaged<BossRenderSystem>();
            renderer.Update();
            var initial = Resources.FindObjectsOfTypeAll<Material>()
                .Where(m => m.shader == shader).ToDictionary(m => m, m => m.GetVector("_Reveal").x);
            body.Entrance.Beat = 1f;
            bodies.SetSingleton(body);
            renderer.Update();

            // Only batches that draw during the fade participate; unused effects keep the template opacity.
            var fading = initial.Where(pair => pair.Key.GetVector("_Reveal").x is > 0f and < 1f).ToArray();
            Assert.That(fading, Is.Not.Empty);
            Assert.That(fading.Select(pair => pair.Value), Is.All.Zero);
        }

        [UnityTest]
        public IEnumerator RegularRunPausesTheWarningSwitchesBothTracksAndResumesWaves()
        {
            var key = HighScores.PlayerPrefsKey;
            var saved = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            var volume = PlayerPrefs.GetFloat("MusicVolume", -1f);
            try
            {
                PlayerPrefs.SetFloat("MusicVolume", .75f);
                yield return GameScene.Boot();
                Assert.That(GameScene.Booted(), Is.True);
                var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
                using var settings = manager.CreateEntityQuery(typeof(BossStages));
                using var looks = manager.CreateEntityQuery(typeof(BossLook));
                var material = looks.GetSingleton<BossLook>().Material.Value;
                Assert.That(material.enableInstancing, Is.True);
                Assert.That(material.shader.name, Is.EqualTo("BachAta/BossReveal"));
                Assert.That(material.shader.isSupported, Is.True);
                Assert.That(material.mainTexture, Is.Not.Null);
                using var trails = manager.CreateEntityQuery(typeof(BossTrail));
                Assert.That(trails.GetSingleton<BossTrail>().Stroke.IsCreated, Is.True);
                Assert.That(settings.GetSingleton<BossStages>().EveryRounds, Is.EqualTo(5));
                Assert.That(settings.GetSingleton<BossStages>().MajorEvery, Is.EqualTo(3));
                Assert.That(settings.GetSingleton<BossStages>().WarningSeconds, Is.EqualTo(4f));
                yield return Fight(manager, 5, "Undertow");
                yield return Fight(manager, 15, "IronChoir");
                using var waves = manager.CreateEntityQuery(typeof(EnemySpawner));
                Assert.That(waves.GetSingleton<EnemySpawner>().Phase, Is.EqualTo(SpawnerPhase.Spawning));
            }
            finally
            {
                if (saved == null)
                {
                    PlayerPrefs.DeleteKey(key);
                }
                else
                {
                    PlayerPrefs.SetString(key, saved);
                }

                if (volume < 0f)
                {
                    PlayerPrefs.DeleteKey("MusicVolume");
                }
                else
                {
                    PlayerPrefs.SetFloat("MusicVolume", volume);
                }
            }
        }

        private static IEnumerator Fight(EntityManager manager, int round, string track)
        {
            using var waves = manager.CreateEntityQuery(typeof(EnemySpawner));
            using var games = manager.CreateEntityQuery(typeof(GameState));
            using var bodies = manager.CreateEntityQuery(typeof(BossBody));
            using var encounters = manager.CreateEntityQuery(typeof(WormSpawner));
            using var holes = manager.CreateEntityQuery(typeof(WormHole));
            using var folds = manager.CreateEntityQuery(typeof(LoomFold));
            var spawner = waves.GetSingleton<EnemySpawner>();
            spawner.Phase = SpawnerPhase.Clearing;
            waves.SetSingleton(spawner);
            var game = games.GetSingleton<GameState>();
            // These fights check the authored walker and the major with brood pods.
            game.Seed = default;
            // Both core payouts must fit below the level target to exercise the post-fight break.
            game.Wins = 4;
            game.RoundsCleared = round - 2;
            game.LevelStartRounds = game.RoundsCleared;
            games.SetSingleton(game);
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (games.GetSingleton<GameState>().Stage.Warning < .5f && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            var warning = games.GetSingleton<GameState>();
            var cycle = encounters.GetSingleton<WormSpawner>();
            Assert.That(warning.BossIncoming, Is.True);
            Assert.That(warning.Stage.Major, Is.EqualTo(round == 15));
            Assert.That(warning.RoundsCleared, Is.EqualTo(round - 1));
            Assert.That(bodies.IsEmptyIgnoreFilter && holes.IsEmptyIgnoreFilter && folds.IsEmptyIgnoreFilter, Is.True);
            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            yield return null;
            Assert.That(games.GetSingleton<GameState>().Stage.Warning, Is.EqualTo(warning.Stage.Warning));
            GameScene.HudButton("DoneButton").onClick.Invoke();
            while (games.GetSingleton<GameState>().Stage.Warning < .72f && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            yield return null;
            var sounds = Object.FindAnyObjectByType<SoundCues>();
            var voices = sounds.GetComponents<AudioSource>();
            var main = voices.First(v => v.loop && v.clip != null && v.clip.name == "FugueForAVectorPilot");
            var battle = voices.First(v => v.loop && v.clip != null && v.clip.name == track);
            Assert.That(main.volume, Is.Positive);
            Assert.That(battle.volume, Is.GreaterThan(main.volume));
            Assert.That(main.pitch, Is.LessThan(battle.pitch * .9f));
            while (bodies.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            yield return null;
            Assert.That(bodies.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(encounters.GetSingleton<WormSpawner>(), Is.EqualTo(cycle));
            Assert.That(holes.IsEmptyIgnoreFilter && folds.IsEmptyIgnoreFilter, Is.True);
            Assert.That(games.GetSingleton<GameState>().Practice, Is.EqualTo(BossGoal.None));
            Assert.That(battle.clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
            Assert.That(battle.volume, Is.GreaterThanOrEqualTo(sounds.MusicVolume * .19f));
            Assert.That(main.volume, Is.Zero.Within(.0001f));
            sounds.MusicVolume = 0f;
            yield return null;
            Assert.That(battle.volume, Is.Zero);
            sounds.MusicVolume = .75f;
            yield return null;
            Assert.That(battle.volume, Is.Positive);
            var entrance = bodies.GetSingleton<BossBody>().Entrance;
            Assert.That(entrance.Kind, Is.EqualTo(round == 15 ? EntranceKind.Grow : EntranceKind.Walk));
            Assert.That(entrance.Active, Is.True);
            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            yield return null;
            Assert.That(bodies.GetSingleton<BossBody>().Entrance.Beat, Is.EqualTo(entrance.Beat));
            GameScene.HudButton("DoneButton").onClick.Invoke();
            while (bodies.GetSingleton<BossBody>().Entrance.Active && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(bodies.GetSingleton<BossBody>().Entrance.Active, Is.False);
            var loot = manager.GetComponentData<BossLoot>(bodies.GetSingletonEntity());
            Assert.That(loot.Choices.Length, Is.EqualTo(3));
            Assert.That(loot.Spark, Is.Not.EqualTo(Entity.Null));
            if (round == 15)
            {
                yield return PopMinion(manager, voices);
            }

            var core = manager.GetBuffer<BossJoint>(bodies.GetSingletonEntity())[0].Part;
            Assert.That(manager.IsComponentEnabled<BossForming>(core), Is.False);
            var before = games.GetSingleton<GameState>().Score;
            manager.SetComponentEnabled<Dead>(core, true);
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            using var rewards = manager.CreateEntityQuery(typeof(BossReward), typeof(Pickup), typeof(Trail));
            var rewardCount = 0;
            var sawFragments = false;
            var sawBlast = false;
            var sawTail = false;
            var paused = false;
            var defeatedAt = Time.time;
            deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            AudioSource lead = null;
            float? firstAudibleTime = null;
            while (battle.clip != null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (lead == null)
                {
                    lead = round == 5 ? voices.FirstOrDefault(v => !v.loop && v.clip == main.clip) : main;
                }

                if (!firstAudibleTime.HasValue && lead != null && lead.volume > 0f)
                {
                    firstAudibleTime = lead.time;
                }

                // Keep round 6 off the board. Let round 16 start, then pause before the
                // unattended ship can take damage during the rest of the fade.
                if (!paused && firstAudibleTime.HasValue && (round == 5 || waves.GetSingleton<EnemySpawner>().Phase == SpawnerPhase.Spawning))
                {
                    GameScene.HudButton("OptionsButton").onClick.Invoke();
                    paused = true;
                }

                var elapsed = Time.time - defeatedAt;
                if (elapsed > 12f && elapsed < 13f && lead != null && lead.volume > 0f)
                {
                    sawTail |= battle.isPlaying && battle.volume / lead.volume is > .04f and < .13f;
                }

                rewardCount = math.max(rewardCount, rewards.CalculateEntityCount());
                if (!debris.IsEmptyIgnoreFilter)
                {
                    var wreck = debris.GetSingletonEntity();
                    sawFragments |= manager.GetBuffer<BossFragment>(wreck).Length > 0;
                    sawBlast |= HasActiveBlast(manager, wreck);
                }
            }

            Assert.That(Time.time - defeatedAt, Is.EqualTo(15f).Within(.5f));
            Assert.That(GameScene.Paused(), Is.True);
            if (round == 5)
            {
                Assert.That(lead, Is.Not.Null);
                Assert.That(lead.isPlaying, Is.True);
                Assert.That(main.volume, Is.Zero);
                Assert.That(main.time - lead.time, Is.EqualTo(78.56f).Within(.05f));
                while (lead.clip != null && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(lead.clip, Is.Null);
                Assert.That(main.time, Is.EqualTo(94.5f).Within(.5f));
            }

            GameScene.HudButton("DoneButton").onClick.Invoke();
            yield return null;

            Assert.That(sawFragments, Is.True);
            Assert.That(rewardCount, Is.InRange(round == 15 ? 3 : 1, 3));
            Assert.That(games.GetSingleton<GameState>().Score, Is.GreaterThan(before));
            Assert.That(sawBlast, Is.EqualTo(round == 15));
            Assert.That(sawTail, Is.True, "Boss music should linger under the restored theme.");
            Assert.That(battle.clip, Is.Null);
            var cue = round == 5 ? 0f : 49.88f;
            Assert.That(firstAudibleTime, Is.EqualTo(cue).Within(.5f));
            Assert.That(main.pitch, Is.GreaterThanOrEqualTo(.99f));
            Assert.That(main.volume, Is.GreaterThanOrEqualTo(sounds.MusicVolume * .19f));
            Assert.That(games.GetSingleton<GameState>().IsPlaying, Is.True);
            Assert.That(games.GetSingleton<GameState>().RoundsCleared, Is.EqualTo(round));
            Assert.That(games.GetSingleton<GameState>().Stage.Active, Is.False);
        }

        private static IEnumerator PopMinion(EntityManager manager, AudioSource[] voices)
        {
            using var pods = manager.CreateEntityQuery(typeof(BossBrood));
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using (var entities = pods.ToEntityArray(Allocator.Temp))
            {
                var pod = manager.GetComponentData<BossBrood>(entities[0]);
                pod.Timer = 0;
                manager.SetComponentData(entities[0], pod);
            }

            var deadline = Time.realtimeSinceStartup + 2f;
            while (swarm.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            var pose = LocalTransform.FromPosition(new float3(2.5f, -2f, 0));
            using (var children = swarm.ToEntityArray(Allocator.Temp))
            {
                manager.SetComponentData(children[0], pose);
            }

            var shot = manager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
            manager.SetComponentData(shot, pose);
            manager.SetComponentData(shot, new CircleCollider { Radius = .1f });
            manager.SetComponentData(shot, new ContactDamage { Value = 1 });
            manager.SetComponentEnabled<Dead>(shot, false);
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (voices.Any(v => v.clip != null && v.clip.name == "MinionPop" && v.clip.loadState == AudioDataLoadState.Loaded))
                {
                    yield break;
                }
            }

            Assert.Fail("No loaded minion pop reached the HUD's effect voices.");
        }

        private static bool HasActiveBlast(EntityManager manager, Entity wreck)
        {
            foreach (var blast in manager.GetBuffer<BossBlast>(wreck))
            {
                if (blast.Age >= 0f)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
