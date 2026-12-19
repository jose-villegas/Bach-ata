using LunarDeploy.Simulation;
using NUnit.Framework;

namespace LunarDeploy.Tests.Simulation
{
    internal class GamePhaseTests
    {
        [TestCase(GamePhase.Ready, GamePhase.Playing, true)]
        [TestCase(GamePhase.GameOver, GamePhase.Playing, true)]
        [TestCase(GamePhase.Victory, GamePhase.Playing, false)]
        [TestCase(GamePhase.Playing, GamePhase.Playing, false)]
        [TestCase(GamePhase.Playing, GamePhase.GameOver, false)]
        [TestCase(GamePhase.Playing, GamePhase.Ready, false)]
        public void ARunBegins_FromTheMenuOrAGameOver_NotWhenAVictoryPlaysOn(GamePhase before, GamePhase now, bool begins)
        {
            Assert.That(before.BeginsARun(now), Is.EqualTo(begins));
        }
    }
}
