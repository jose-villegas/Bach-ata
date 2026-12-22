using System.Collections;
using BachAta.Simulation;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace BachAta.Tests.PlayMode
{
    /// <summary>
    /// The cog during a round, end to end: it pauses (the round's clock stops), RESUME plays on, and
    /// QUIT TO MENU goes back to the start menu, whose START begins a new run.
    /// </summary>
    internal class GamePauseTests
    {
        private const float HoldSeconds = 0.5f;

        // The quit run plays longer than the new one is watched, so the new run's clock reads lower.
        private const float PlaySeconds = 1f;
        private const float NewRunSeconds = 0.25f;

        [UnityTest]
        public IEnumerator Cog_MidRound_PausesResumesAndQuitsToTheMenu()
        {
            yield return GameScene.Boot();
            Assert.That(GameScene.Booted(), Is.True, "the game never started");
            Assert.That(GameScene.TryGetState(out var first), Is.True);
            Assert.That(first.Seed.Value, Is.Not.Zero);

            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            Assert.That(GameScene.Paused(), Is.True, "the cog didn't pause the round");
            Assert.That(Label("OptionsTitle"), Is.EqualTo("PAUSED"));

            var pausedAt = Elapsed();
            yield return new WaitForSecondsRealtime(HoldSeconds);
            Assert.That(Elapsed(), Is.EqualTo(pausedAt), "the round's clock ran while paused");

            GameScene.HudButton("DoneButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(PlaySeconds);
            Assert.That(GameScene.Paused(), Is.False, "RESUME left the round paused");
            Assert.That(Elapsed(), Is.GreaterThan(pausedAt), "the round's clock didn't run again after RESUME");
            Assert.That(GameScene.TryGetState(out var resumed), Is.True);
            Assert.That(resumed.Seed, Is.EqualTo(first.Seed));

            GameScene.HudButton("OptionsButton").onClick.Invoke();
            yield return null;
            GameScene.HudButton("QuitButton").onClick.Invoke();
            yield return null;
            yield return null;
            var start = GameScene.MenuButton("PlayAgainButton");
            Assert.That(start, Is.Not.Null, "QUIT TO MENU didn't show the start menu");
            Assert.That(start.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("START"));
            Assert.That(GameObject.Find("TitlePanel/StartLogo"), Is.Not.Null, "QUIT TO MENU didn't restore the logo");
            Assert.That(GameScene.Paused(), Is.False, "the intro behind the menu is still paused");
            Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Ready), "QUIT TO MENU didn't return to the intro");

            var quitAt = Elapsed();
            yield return new WaitForSecondsRealtime(HoldSeconds);
            Assert.That(Elapsed(), Is.EqualTo(quitAt), "the quit round's clock ran behind the menu");
            start.onClick.Invoke();
            yield return new WaitForSecondsRealtime(NewRunSeconds);
            Assert.That(GameScene.Paused(), Is.False, "START after a quit left the game paused");
            Assert.That(GameScene.Phase(), Is.EqualTo(GamePhase.Playing));
            Assert.That(Elapsed(), Is.LessThan(quitAt), "START after a quit didn't begin a new run");
            Assert.That(GameScene.TryGetState(out var restarted), Is.True);
            Assert.That(restarted.Seed.Value, Is.Not.Zero.And.Not.EqualTo(first.Seed.Value));
        }

        private static float Elapsed()
        {
            GameScene.TryGetState(out var state);
            return state.ElapsedSeconds;
        }

        private static string Label(string name)
        {
            foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            {
                if (text.name == name)
                {
                    return text.text;
                }
            }

            return null;
        }
    }
}
