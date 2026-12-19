using System;
using System.Collections.Generic;
using System.Threading;
using LunarDeploy.Presentation.Hud;
using LunarDeploy.Tests.Localization;
using NUnit.Framework;
using Shared.Leaderboards;
using UnityEngine.TestTools;
using Board = LunarDeploy.Presentation.Hud.Scoreboard;

namespace LunarDeploy.Tests.Presentation
{
    internal class ScoreboardTests
    {
        private SynchronizationContext context;
        private FakeLeaderboardService service;
        private FakeView view;

        // Without Unity's context an await resumes as soon as its answer comes, inside the test.
        [SetUp]
        public void SetUp()
        {
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            service = new FakeLeaderboardService();
            view = new FakeView();
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        [Test]
        public void WithoutAnOnlineBoard_ThereAreNoTabs_AndTheLocalBoardShows()
        {
            service.Board = false;
            using var scoreboard = Create(string.Empty);

            view.Choose(BoardTab.World);

            Assert.That(view.Online, Is.False);
            Assert.That(view.Tab, Is.EqualTo(BoardTab.Local));
            Assert.That(service.Loaded, Is.Empty);
        }

        [Test]
        public void WithAnOnlineBoard_TheTabsShow_TheCountrysWhenItHasABoard_AndWorldIsShown()
        {
            using var scoreboard = Create("BR");

            Assert.That(view.Online, Is.True);
            Assert.That(view.Country, Is.EqualTo("BR"));
            Assert.That(view.Tab, Is.EqualTo(BoardTab.World));
        }

        [Test]
        public void WithAnOnlineBoard_TheSavedRunsCantBeChosen()
        {
            using var scoreboard = Create(string.Empty);

            view.Choose(BoardTab.Local);

            Assert.That(view.Tab, Is.EqualTo(BoardTab.World));
        }

        [Test]
        public void World_LoadsItsPageAtOnce_AndShowsItsRows_ThePlayerFoundBelowThem()
        {
            using var scoreboard = Create(string.Empty);

            Assert.That(service.Loaded, Is.EqualTo(new[] { LeaderboardTarget.World(LeaderboardBoard.Live) }));
            Assert.That(view.Heading, Is.EqualTo("WORLD"));
            Assert.That(view.Rows, Has.Count.EqualTo(11));
            Assert.That(view.Rows[0].Rank, Is.EqualTo("1"));
            Assert.That(view.Rows[0].Score, Is.EqualTo("412,800"));
            Assert.That(view.Rows[0].Detail, Is.EqualTo("NOVA"));
            Assert.That(view.PlayerRow, Is.EqualTo(10));
            Assert.That(view.Rows[10].Rank, Is.EqualTo("23"));
        }

        [Test]
        public void ThePlayerOnTheList_IsMarkedThere_AndNotAddedAgain()
        {
            service.Page = _ => new LeaderboardPage(new[] { new LeaderboardRow(1, "Nova", 900, false), new LeaderboardRow(2, "You", 800, true) }, true, new LeaderboardRow(2, "You", 800, true));
            using var scoreboard = Create(string.Empty);

            Assert.That(view.Rows, Has.Count.EqualTo(2));
            Assert.That(view.PlayerRow, Is.EqualTo(1));
        }

        [Test]
        public void TheCountry_LoadsItsBoard_UnderItsCode()
        {
            using var scoreboard = Create("BR");

            view.Choose(BoardTab.Country);

            Assert.That(service.Loaded[^1], Is.EqualTo(LeaderboardTarget.In(LeaderboardBoard.Live, "BR")));
            Assert.That(view.Heading, Is.EqualTo("BR"));
        }

        [Test]
        public void TheCountry_WithoutABoard_DoesNothing()
        {
            using var scoreboard = Create(string.Empty);

            view.Choose(BoardTab.Country);

            Assert.That(view.Tab, Is.EqualTo(BoardTab.World));
            Assert.That(service.Loaded, Has.Count.EqualTo(1));
        }

        [Test]
        public void WhileThePageLoads_TheLoadingLineShows()
        {
            service.HoldLoads = true;
            using var scoreboard = Create(string.Empty);

            Assert.That(view.Line, Is.EqualTo("LOADING..."));
        }

        [Test]
        public void AnAnswerForATabNoLongerShown_IsDropped()
        {
            service.HoldLoads = true;
            using var scoreboard = Create("BR");

            view.Choose(BoardTab.Country);
            service.PendingLoads.Dequeue().SetResult(LeaderboardSetup.SamplePage(20));

            Assert.That(view.Tab, Is.EqualTo(BoardTab.Country));
            Assert.That(view.Line, Is.EqualTo("LOADING..."), "the world's late page was shown");
            Assert.That(view.Heading, Is.EqualTo("BR"));
        }

        [Test]
        public void SignedOut_OffersSignIn_AndSigningInLoadsTheTabAgain()
        {
            var signedIn = false;
            service.Page = _ => signedIn ? LeaderboardSetup.SamplePage(20) : LeaderboardPage.Without(LeaderboardStatus.SignedOut);
            service.SignInSucceeds = true;
            using var scoreboard = Create(string.Empty);
            Assert.That(view.Line, Is.EqualTo("SIGN IN TO SEE THIS BOARD"));
            Assert.That(view.OfferSignIn, Is.True);

            signedIn = true;
            view.PressSignIn();

            Assert.That(service.SignIns, Is.EqualTo(1));
            Assert.That(view.Rows, Is.Not.Empty);
            Assert.That(view.OfferSignIn, Is.False);
        }

        [TestCase(LeaderboardStatus.Failed, "NO CONNECTION")]
        [TestCase(LeaderboardStatus.Unavailable, "NO BOARD HERE")]
        public void APageThatDidntLoad_SaysWhy_WithoutTheSignIn(LeaderboardStatus status, string line)
        {
            service.Page = _ => LeaderboardPage.Without(status);
            using var scoreboard = Create(string.Empty);

            Assert.That(view.Line, Is.EqualTo(line));
            Assert.That(view.OfferSignIn, Is.False);
        }

        [Test]
        public void AServiceThatThrows_ShowsTheNoConnectionLine()
        {
            service.Page = _ => throw new InvalidOperationException("boom");
            using var scoreboard = Create(string.Empty);
            LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("couldn't load"));

            Assert.That(view.Line, Is.EqualTo("NO CONNECTION"));
        }

        [Test]
        public void ABoardWithNoScores_SaysSo()
        {
            service.Page = _ => new LeaderboardPage(Array.Empty<LeaderboardRow>(), false, default);
            using var scoreboard = Create(string.Empty);

            Assert.That(view.Line, Is.EqualTo("NO SCORES YET"));
        }

        [Test]
        public void AScoreReachingTheBoardShown_LoadsItAgain()
        {
            var unsent = new MemoryUnsentScoreStore();
            var targets = new LeaderboardTargets(LeaderboardBoard.Live, string.Empty);
            using var submitter = new LeaderboardSubmitter(service, unsent, targets);
            using var scoreboard = new Board(ShippedLanguages.English(), view, service, targets, submitter);

            submitter.Submit(5000);

            Assert.That(service.Loaded, Has.Count.EqualTo(2));
        }

        private Board Create(string country)
        {
            return new Board(ShippedLanguages.English(), view, service, new LeaderboardTargets(LeaderboardBoard.Live, country), null);
        }

        private sealed class FakeView : IScoreboardView
        {
            public bool Online;
            public string Country;
            public BoardTab Tab;
            public string Heading;
            public string Line;
            public bool OfferSignIn;
            public IReadOnlyList<HighScoreRow> Rows;
            public int PlayerRow;

            public event Action<BoardTab> TabChosen;

            public event Action SignInPressed;

            public void Choose(BoardTab tab)
            {
                TabChosen?.Invoke(tab);
            }

            public void PressSignIn()
            {
                SignInPressed?.Invoke();
            }

            public void ShowTabs(bool online, string country)
            {
                Online = online;
                Country = country;
            }

            public void SelectTab(BoardTab tab)
            {
                Tab = tab;
                Rows = null;
                Line = null;
            }

            public void ShowOnlineRows(string heading, IReadOnlyList<HighScoreRow> rows, int playerRow)
            {
                Heading = heading;
                Rows = new List<HighScoreRow>(rows);
                PlayerRow = playerRow;
                Line = null;
                OfferSignIn = false;
            }

            public void ShowOnlineLine(string heading, string line, bool offerSignIn)
            {
                Heading = heading;
                Line = line;
                OfferSignIn = offerSignIn;
                Rows = null;
            }
        }
    }
}
