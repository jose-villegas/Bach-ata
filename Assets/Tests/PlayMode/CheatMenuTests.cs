using System.Collections;
using System.Linq;
using BachAta.Cheats;
using BachAta.Input;
using BachAta.Player;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using NUnit.Framework;
using Shared.Cheats;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace BachAta.Tests.PlayMode
{
    /// <summary>The cheat menu in the real game: three fingers, the game standing still, and a cheated run that leaves no trace.</summary>
    internal class CheatMenuTests
    {
        private const float HoldSeconds = 0.4f;

        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode routing;
        private Touchscreen screen;

        [SetUp]
        public void SetUp()
        {
            background = InputSystem.settings.backgroundBehavior;
            routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            screen = InputSystem.AddDevice<Touchscreen>();
        }

        [TearDown]
        public void TearDown()
        {
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
        }

        [UnityTest]
        public IEnumerator ThreeFingers_MidDrag_StopTheGameAndLetTheShipGo()
        {
            yield return GameScene.Boot();
            Assert.That(GameScene.Booted(), Is.True, "the game never started");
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
            yield return GameScene.Boot();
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
            var records = PlayerPrefs.GetString(HighScores.PlayerPrefsKey, string.Empty);
            yield return GameScene.Boot();
            var cheats = Cheats();
            cheats.Run.Score = 90_000_000;
            cheats.Run.Finish(win: true);
            yield return null;
            yield return null;
            Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Victory));
            Assert.That(PlayerPrefs.GetString(HighScores.PlayerPrefsKey, string.Empty), Is.EqualTo(records), "a cheated win was saved");

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var continued);
            Assert.That(continued.Ranked, Is.False, "the run goes on, and so does its mark");
            cheats.Run.Finish(win: false);
            yield return null;
            yield return null;
            Assert.That(PlayerPrefs.GetString(HighScores.PlayerPrefsKey, string.Empty), Is.EqualTo(records), "a cheated loss was saved");

            yield return Press(GamePhase.Playing);
            GameScene.TryGetState(out var fresh);
            Assert.That(fresh.Ranked, Is.True, "a new run counts again");
        }

        [UnityTest]
        public IEnumerator NextBoss_FromTheMenu_BringsOne()
        {
            yield return GameScene.Boot();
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
        }

        private static GameCheats Cheats()
        {
            return Object.FindAnyObjectByType<GameCheats>();
        }

        private static string[] Headings()
        {
            var sheet = Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include).Single(CheatMenu.Owns).rootVisualElement;
            return sheet.Query<Label>(className: "cheats-context").ToList().Select(label => label.text).ToArray();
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
