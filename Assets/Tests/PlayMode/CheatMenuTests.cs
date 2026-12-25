using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BachAta.Bosses;
using BachAta.Bots;
using BachAta.Cheats;
using BachAta.Input;
using BachAta.Player;
using BachAta.Presentation.Diagnostics;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using NUnit.Framework;
using Shared.Cheats;
using Shared.Localization;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace BachAta.Tests.PlayMode
{
    /// <summary>
    /// The cheat menu in the real game: three fingers, the game standing still, its rows doing what they say, and a
    /// cheated run that leaves no trace. Runs end on a board of their own, never the one of whoever runs the tests.
    /// </summary>
    internal class CheatMenuTests
    {
        private const float HoldSeconds = 0.4f;
        private const string BoardKey = "CheatMenuTests.HighScores";
        private const string LanguageKey = "Language";
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        private readonly List<long> sent = new();
        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode routing;
        private Touchscreen screen;
        private HighScores board;

        [SetUp]
        public void SetUp()
        {
            background = InputSystem.settings.backgroundBehavior;
            routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            screen = InputSystem.AddDevice<Touchscreen>();
            sent.Clear();
            DeleteBoard();
        }

        [TearDown]
        public void TearDown()
        {
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            DeleteBoard();
            Time.timeScale = 1f;
            Application.runInBackground = true;
            foreach (var bot in Object.FindObjectsByType<BotDirector>(FindObjectsInactive.Include))
            {
                Object.DestroyImmediate(bot.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator ThreeFingers_MidDrag_StopTheGameAndLetTheShipGo()
        {
            yield return Boot();
            var menu = Cheats().Menu;
            var middle = new Vector2(Screen.width, Screen.height) * 0.5f;

            Finger(1, middle, TouchPhase.Began);
            yield return null;
            Finger(1, middle + Vector2.up * 5f, TouchPhase.Moved);
            yield return null;
            Assert.That(PlayerInput().HasTarget, Is.True, "one finger steers");
            Finger(2, middle + Vector2.right * 40f, TouchPhase.Began);
            yield return null;
            Assert.That(menu.IsOpen, Is.False, "two fingers are play");
            Finger(3, middle + Vector2.left * 40f, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.That(menu.IsOpen, Is.True, "three fingers open it");
            Assert.That(Headings().First(), Is.EqualTo("Run"));

            GameScene.TryGetState(out var before);
            var ship = Ship();
            Finger(1, middle + Vector2.up * 200f, TouchPhase.Moved);
            yield return new WaitForSecondsRealtime(HoldSeconds);
            GameScene.TryGetState(out var after);
            Assert.That(PlayerInput().HasTarget, Is.False, "the ship let go");
            Assert.That(Ship(), Is.EqualTo(ship));
            Assert.That(after.ElapsedSeconds, Is.EqualTo(before.ElapsedSeconds), "the round stands still");
            Assert.That(after.Ranked, Is.True, "looking is no cheat");

            for (var finger = 1; finger <= 3; finger++)
            {
                Finger(finger, middle, TouchPhase.Ended);
            }

            yield return null;
            menu.Close();
            yield return new WaitForSecondsRealtime(HoldSeconds);
            GameScene.TryGetState(out var resumed);
            Assert.That(resumed.ElapsedSeconds, Is.GreaterThan(after.ElapsedSeconds), "the round goes on");
            Assert.That(GameScene.Paused(), Is.False);
        }

        [UnityTest]
        public IEnumerator Menu_OverThePause_LeavesThePauseAlone()
        {
            yield return Boot();
            var menu = Cheats().Menu;
            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            Assert.That(GameScene.Paused(), Is.True);

            menu.Open();
            yield return null;
            menu.Close();
            yield return new WaitForSecondsRealtime(HoldSeconds);

            Assert.That(InputHold.Active, Is.False);
            Assert.That(GameScene.Paused(), Is.True, "the options still hold the game");
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            // The pause belongs to the world, which outlives the scene and would freeze the next test.
            GameScene.HudButton("DoneButton").onClick.Invoke();
            yield return null;
            Assert.That(GameScene.Paused(), Is.False);
        }

        [UnityTest]
        public IEnumerator CheatedRun_WonAndLost_NeverReachesTheRecords()
        {
            yield return Boot();
            var cheats = Cheats();
            cheats.Run.Score = 90_000_000;
            cheats.Run.Finish(win: true);
            yield return null;
            yield return null;
            Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Victory));
            Assert.That(PlayerPrefs.HasKey(BoardKey), Is.False, "a cheated win was saved");
            Assert.That(sent, Is.Empty, "a cheated win was sent");

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var continued);
            Assert.That(continued.Ranked, Is.False, "the run goes on, and so does its mark");
            cheats.Run.Finish(win: false);
            yield return null;
            yield return null;
            Assert.That(PlayerPrefs.HasKey(BoardKey), Is.False, "a cheated loss was saved");
            Assert.That(sent, Is.Empty, "a cheated loss was sent");

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var fresh);
            Assert.That(fresh.Ranked, Is.True, "a new run counts again");
            yield return End(GamePhase.GameOver, 400);
            Assert.That(Scores(), Is.EqualTo(new[] { 400 }));
            Assert.That(sent, Is.EqualTo(new[] { 400L }));
        }

        [UnityTest]
        public IEnumerator Benchmark_AfterAWin_LeavesThatWinOnTheBoard()
        {
            yield return Boot();
            yield return End(GamePhase.Victory, 500);
            Assert.That(Scores(), Is.EqualTo(new[] { 500 }));
            yield return Press(GamePhase.Playing);

            var overlay = Object.FindAnyObjectByType<DiagnosticsOverlay>(FindObjectsInactive.Include);
            foreach (var (field, value) in new[] { ("warmupSeconds", 0.5f), ("sampleSeconds", 0.1f), ("giveUpMilliseconds", -1f) })
            {
                typeof(DiagnosticsOverlay).GetField(field, Hidden).SetValue(overlay, value);
            }

            for (var time = 0; time < 2; time++)
            {
                yield return PressRow("game.load", "Benchmark");
                Assert.That(overlay.Benchmarking, Is.True, "the benchmark never started");
                var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                while (overlay.Benchmarking && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(overlay.Benchmarking, Is.False, "the benchmark never ended");
                yield return null;
                yield return null;
                GameScene.TryGetState(out var after);
                Assert.That(after.IsPlaying, Is.True);
                Assert.That(after.Ranked, Is.False);
                Assert.That(Cheats().Run.Load, Is.Zero, "the load went with it");
            }

            yield return End(GamePhase.GameOver, 300);
            Assert.That(Scores(), Is.EqualTo(new[] { 500 }), "the run after the benchmark took the win's place");
            Assert.That(sent, Is.EqualTo(new[] { 500L }));

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var next);
            Assert.That(next.Ranked, Is.True);
        }

        [UnityTest]
        public IEnumerator SetAside_InARunThatWon_BringsItBackOnce([Values(false, true)] bool onTheVictoryScreen)
        {
            yield return Boot();
            yield return End(GamePhase.Victory, 500);
            if (onTheVictoryScreen)
            {
                yield return PressRow("game.records", "Set aside");
                yield return Press(GamePhase.Playing);
            }
            else
            {
                yield return Press(GamePhase.Playing);
                yield return PressRow("game.records", "Set aside");
            }

            Assert.That(Scores(), Is.Empty);
            yield return End(GamePhase.GameOver, 800);
            Assert.That(Scores(), Is.Empty, "the run went aside with its first entry");
            yield return PressRow("game.records", "Put back");
            Assert.That(Scores(), Is.EqualTo(new[] { 500 }));
            Assert.That(sent, Is.EqualTo(new[] { 500L }));

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var next);
            Assert.That(next.Ranked, Is.True, "a new run counts again");
        }

        [UnityTest]
        public IEnumerator StartAtLevel_Twice_StartsThereAndNeverCounts()
        {
            yield return Menu();
            foreach (var level in new[] { 4, 2 })
            {
                yield return SetRow("start.level", level);
                yield return PressRow("start.level", "Start");
                yield return Playing();
                GameScene.TryGetState(out var started);
                Assert.That(started.Wins, Is.EqualTo(level - 1));
                Assert.That(started.Ranked, Is.False);
                yield return Quit();
            }

            GameScene.MenuButton("PlayAgainButton").onClick.Invoke();
            yield return Playing();
            GameScene.TryGetState(out var ordinary);
            Assert.That(ordinary.Wins, Is.Zero, "the chosen level was for its own run only");
            Assert.That(ordinary.Ranked, Is.True);
        }

        [UnityTest]
        public IEnumerator ClearTheField_InBossPracticeTwice_WinsWithoutABrokenBoss()
        {
            yield return Menu();
            using var bodies = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(BossBody));
            using var parts = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(BossPart));
            yield return PressRow("start.boss", "Core");
            for (var time = 0; time < 2; time++)
            {
                yield return Playing();
                var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                while (parts.IsEmptyIgnoreFilter && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(bodies.CalculateEntityCount(), Is.EqualTo(1));
                yield return PressRow("run.clear", "Clear the field");
                yield return new WaitForSecondsRealtime(HoldSeconds);
                Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Victory));
                Assert.That(bodies.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter, Is.True);
                yield return Press(GamePhase.Playing);
            }

            Assert.That(PlayerPrefs.HasKey(BoardKey), Is.False);
        }

        [UnityTest]
        public IEnumerator Speed_OnceAndTwice_SetsThePaceAndMarksTheRun()
        {
            yield return Boot();
            for (var time = 0; time < 2; time++)
            {
                yield return PressRow("game.pace", "4x");
                Assert.That(Time.timeScale, Is.EqualTo(4f));
                yield return null;
                GameScene.TryGetState(out var fast);
                Assert.That(fast.Ranked, Is.False);

                yield return PressRow("game.pace", "Stop");
                GameScene.TryGetState(out var before);
                yield return new WaitForSecondsRealtime(HoldSeconds);
                GameScene.TryGetState(out var after);
                Assert.That(after.ElapsedSeconds, Is.EqualTo(before.ElapsedSeconds));
            }

            yield return PressRow("game.pace", "1x");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator Bot_OnceAndTwice_PlaysThenLetsGo()
        {
            yield return Boot();
            for (var time = 0; time < 2; time++)
            {
                foreach (var name in new[] { BotSkill.Average.Name, BotSkill.Expert.Name })
                {
                    yield return PressRow("game.bot", name);
                    Assert.That(BotDirector.IsPlaying, Is.True);
                    Assert.That(BotDirector.Playing.Name, Is.EqualTo(name));
                    Assert.That(Object.FindObjectsByType<BotDirector>(FindObjectsInactive.Include), Has.Length.EqualTo(1));
                }

                yield return null;
                GameScene.TryGetState(out var played);
                Assert.That(played.Ranked, Is.False);
                yield return PressRow("game.bot", "Off");
                Assert.That(BotDirector.IsPlaying, Is.False);
                Assert.That(Object.FindObjectsByType<BotDirector>(FindObjectsInactive.Include), Is.Empty);
            }
        }

        // Within one frame, or an editor without the focus would stop there.
        [TestCase(false)]
        [TestCase(true)]
        public void Bot_Gone_PutsRunInBackgroundBack(bool before)
        {
            Assert.That(BotLaunch.TryParse("skill=" + BotSkill.Average.Name + " tag=test", out var launch), Is.True);
            Application.runInBackground = before;

            var bot = BotDirector.Install(launch);
            var during = Application.runInBackground;
            Object.DestroyImmediate(bot.gameObject);
            var after = Application.runInBackground;
            Application.runInBackground = true;

            Assert.That(during, Is.True);
            Assert.That(after, Is.EqualTo(before));
        }

        [UnityTest]
        public IEnumerator Language_OnceAndTwice_SwitchesAndNeverWritesTheChoice()
        {
            var kept = new PlayerPrefsLanguageStore(LanguageKey).Read();
            yield return Boot();
            var own = LocalizerHost.Current.Language.Code;
            for (var time = 0; time < 2; time++)
            {
                foreach (var code in new[] { "de", "ja" })
                {
                    yield return PressRow("game.language", code);
                    Assert.That(LocalizerHost.Current.Language.Code, Is.EqualTo(code));
                }

                yield return PressRow("game.language", "Player's");
                Assert.That(LocalizerHost.Current.Language.Code, Is.EqualTo(own));
            }

            Assert.That(new PlayerPrefsLanguageStore(LanguageKey).Read(), Is.EqualTo(kept));
        }

        [UnityTest]
        public IEnumerator NextBoss_FromTheMenu_BringsOne()
        {
            yield return Boot();
            var cheats = Cheats();
            cheats.Run.Safe = true;
            cheats.Run.GoToBoss();

            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            var state = default(GameState);
            while (Time.realtimeSinceStartup < deadline && state.BossRemaining == 0)
            {
                yield return null;
                GameScene.TryGetState(out state);
            }

            Assert.That(state.Stage.Active, Is.True);
            Assert.That(state.BossRemaining, Is.GreaterThan(0), "the boss never came");
        }

        // The result screen's big button, once it can be pressed.
        private static IEnumerator Press(GamePhase expected)
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline && GameScene.Phase() != expected)
            {
                GameScene.MenuButton("PlayAgainButton")?.onClick.Invoke();
                yield return null;
            }

            Assert.That(GameScene.Phase(), Is.EqualTo(expected));

            // The HUD reads the phase at the end of the frame; a round ended before that never ends for it.
            yield return null;
        }

        private IEnumerator Boot()
        {
            yield return Menu();
            GameScene.MenuButton("PlayAgainButton").onClick.Invoke();
            yield return Playing();
        }

        // The start menu, with a board of the test's own behind it before anything can end on the real one.
        private IEnumerator Menu()
        {
            Application.runInBackground = true;
            yield return SceneManager.LoadSceneAsync("Game");
            yield return Ready();
            var hud = Object.FindAnyObjectByType<HudPresenter>();
            board = new HighScores(BoardKey);
            typeof(HudPresenter).GetField("highScores", Hidden).SetValue(hud, board);
            typeof(HudPresenter).GetField("recorder", Hidden).SetValue(hud, new RunRecorder(board, sent.Add));
            typeof(GameCheats).GetField("shelf", Hidden).SetValue(Cheats(), new RecordShelf(BoardKey));
            hud.ReloadScores();
        }

        private int[] Scores()
        {
            return new HighScores(BoardKey).Entries.Select(entry => entry.Score).ToArray();
        }

        private static IEnumerator Ready()
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline && (GameScene.Phase() != GamePhase.Ready ||
                GameScene.MenuButton("PlayAgainButton") == null || Object.FindAnyObjectByType<HudView>().OptionsOpen))
            {
                yield return null;
            }

            Assert.That(GameScene.MenuButton("PlayAgainButton"), Is.Not.Null, "the start menu never came");
        }

        private static IEnumerator Playing()
        {
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (!GameScene.Booted() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(GameScene.Booted(), Is.True, "the game never started");
        }

        private static IEnumerator Quit()
        {
            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            GameScene.HudButton("QuitButton").onClick.Invoke();
            yield return null;
            yield return Ready();
        }

        private static void DeleteBoard()
        {
            PlayerPrefs.DeleteKey(BoardKey);
            PlayerPrefs.DeleteKey(BoardKey + ".aside");
        }

        // Ends the round as playing would, without a cheat.
        private static IEnumerator End(GamePhase phase, int score)
        {
            using (var games = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(GameState)))
            {
                var game = games.GetSingleton<GameState>();
                game.Score = score;
                game.Phase = phase;
                games.SetSingleton(game);
            }

            yield return null;
            yield return null;
        }

        private static IEnumerator PressRow(string id, string words)
        {
            yield return Open();
            var button = Row(id).Query<UnityEngine.UIElements.Button>("action").ToList().Single(found => found.Q<Label>("face").text == words);
            using (var press = NavigationSubmitEvent.GetPooled())
            {
                press.target = button;
                button.SendEvent(press);
            }

            yield return Close();
        }

        private static IEnumerator SetRow(string id, int value)
        {
            yield return Open();
            Row(id).Q<IntegerField>("value").value = value;
            yield return Close();
        }

        private static IEnumerator Open()
        {
            Cheats().Menu.Open();
            yield return null;
            yield return null;
        }

        private static IEnumerator Close()
        {
            yield return null;
            Cheats().Menu.Close();

            // The menu holds on for a few frames more, so the touch that closed it doesn't reach the game.
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            while (InputHold.Active && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(InputHold.Active, Is.False, "the menu never let the game go");
        }

        private static VisualElement Row(string id)
        {
            var row = Sheet().Query(className: "cheats-row").Where(found => (string)found.userData == id).First();
            Assert.That(row, Is.Not.Null, "no row " + id);
            return row;
        }

        private static VisualElement Sheet()
        {
            return Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include).Single(CheatMenu.Owns).rootVisualElement;
        }

        private static GameCheats Cheats()
        {
            return Object.FindAnyObjectByType<GameCheats>();
        }

        private static string[] Headings()
        {
            return Sheet().Query<Label>(className: "cheats-context").ToList().Select(label => label.text).ToArray();
        }

        private static BachAta.Input.PlayerInput PlayerInput()
        {
            using var query = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(BachAta.Input.PlayerInput));
            return query.GetSingleton<BachAta.Input.PlayerInput>();
        }

        private static Vector3 Ship()
        {
            using var query = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(PlayerTag), typeof(LocalTransform));
            return query.GetSingleton<LocalTransform>().Position;
        }

        private void Finger(int id, Vector2 position, TouchPhase phase)
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, position = position, phase = phase });
        }
    }
}
