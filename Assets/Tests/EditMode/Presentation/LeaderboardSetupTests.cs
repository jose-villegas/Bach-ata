using LunarDeploy.Presentation.Hud;
using NUnit.Framework;
using Shared.Leaderboards;

namespace LunarDeploy.Tests.Presentation
{
    internal class LeaderboardSetupTests
    {
        [Test]
        public void TheSamplePage_RanksItsPlayersBestFirst_WithThePlayerBelowThem()
        {
            var page = LeaderboardSetup.SamplePage(20);

            Assert.That(page.Rows.Count, Is.EqualTo(10));
            for (var i = 1; i < page.Rows.Count; i++)
            {
                Assert.That(page.Rows[i].Value, Is.LessThan(page.Rows[i - 1].Value));
                Assert.That(page.Rows[i].Rank, Is.EqualTo(i + 1));
            }

            Assert.That(page.HasPlayer, Is.True);
            Assert.That(page.Player.Rank, Is.GreaterThan(page.Rows.Count));
        }

        [Test]
        public void ACountrysSamplePage_IsShorterThanTheWorlds()
        {
            var world = LeaderboardSetup.SamplePage(LeaderboardTarget.World(LeaderboardBoard.Test), LeaderboardSpan.AllTime, 20);
            var country = LeaderboardSetup.SamplePage(LeaderboardTarget.In(LeaderboardBoard.Test, "BR"), LeaderboardSpan.AllTime, 20);

            Assert.That(country.Rows.Count, Is.LessThan(world.Rows.Count));
        }

        [Test]
        public void InTheEditor_TheStandInHasABoard_SoTheOnlineTabsCanBeTried()
        {
            var service = LeaderboardSetup.StandIn();

            Assert.That(service.HasBoard, Is.True);
            Assert.That(service.SignedIn, Is.False);
        }

        [Test]
        public void ABuildWithChecks_SendsToTheTestBoard()
        {
            Assert.That(LeaderboardSetup.Board, Is.EqualTo(LeaderboardBoard.Test), "the Editor compiles with checks");
        }
    }
}
