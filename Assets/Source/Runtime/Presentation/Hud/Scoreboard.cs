using System;
using System.Collections.Generic;
using LunarDeploy.Presentation.Localization;
using LunarDeploy.Presentation.Scores;
using Shared.Leaderboards;
using Shared.Localization;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// What the scoreboard panel shows. With an online board it has two tabs, WORLD and the player's country (its
    /// flag and code, when it has a board, <see cref="LeaderboardTargets"/>), and opens on WORLD; the package's
    /// <see cref="LeaderboardBrowser"/> loads each tab's page, and this writes what it shows: a loading line, the
    /// rows (rank, score and name, the player's own marked, and found below the list when they stand lower), or one
    /// line in their place: not signed in, with SIGN IN; no connection; no board here; or no scores yet. Without an
    /// online board (web, Windows) there are no tabs, and the panel shows the runs saved on this device. The tab
    /// shown loads again when the player signs in and when a score reaches it. Its lines are in the player's
    /// language, and a change of language loads the online tab shown again, to write it anew.
    /// </summary>
    public sealed class Scoreboard : IDisposable
    {
        private readonly ILocalizer localizer;
        private readonly IScoreboardView view;
        private readonly ILeaderboardService service;
        private readonly LeaderboardTargets targets;
        private readonly LeaderboardBrowser browser;

        private BoardTab tab = BoardTab.Local;

        internal BoardTab Tab => tab;

        public Scoreboard(ILocalizer localizer, IScoreboardView view, ILeaderboardService service, LeaderboardTargets targets,
            LeaderboardSubmitter submitter)
        {
            this.localizer = localizer;
            this.view = view;
            this.service = service;
            this.targets = targets;
            browser = new LeaderboardBrowser(service, targets, HighScores.Capacity, submitter);
            browser.Shown += Write;
            view.TabChosen += Choose;
            view.SignInPressed += browser.SignIn;
            localizer.LanguageChanged += OnLanguageChanged;

            view.ShowTabs(service.HasBoard, targets.HasCountry ? targets.Country.Country : string.Empty);
            if (service.HasBoard)
            {
                tab = BoardTab.World;
                view.SelectTab(tab);
                browser.Open();
            }
            else
            {
                view.SelectTab(BoardTab.Local);
            }
        }

        public void Dispose()
        {
            view.TabChosen -= Choose;
            view.SignInPressed -= browser.SignIn;
            localizer.LanguageChanged -= OnLanguageChanged;
            browser.Shown -= Write;
            browser.Dispose();
        }

        private void Choose(BoardTab chosen)
        {
            // The saved runs are the board only where there is no online one.
            if (!service.HasBoard || chosen == BoardTab.Local || (chosen == BoardTab.Country && !targets.HasCountry))
            {
                return;
            }

            tab = chosen;
            view.SelectTab(tab);
            browser.Choose(tab == BoardTab.Country ? LeaderboardRegion.Country : LeaderboardRegion.World);
        }

        private void Write(LeaderboardShown shown)
        {
            var heading = shown.Region == LeaderboardRegion.Country ? shown.Target.Country : localizer.Get(LocalizationKeys.Board.World);
            switch (shown.Showing)
            {
                case LeaderboardShowing.Loading:
                    view.ShowOnlineLine(heading, localizer.Get(LocalizationKeys.Board.Loading), false);
                    return;
                case LeaderboardShowing.SignedOut:
                    view.ShowOnlineLine(heading, localizer.Get(LocalizationKeys.Board.SignedOut), true);
                    return;
                case LeaderboardShowing.Offline:
                    view.ShowOnlineLine(heading, localizer.Get(LocalizationKeys.Board.Offline), false);
                    return;
                case LeaderboardShowing.Unavailable:
                    view.ShowOnlineLine(heading, localizer.Get(LocalizationKeys.Board.Unavailable), false);
                    return;
                case LeaderboardShowing.Empty:
                    view.ShowOnlineLine(heading, localizer.Get(LocalizationKeys.Board.Empty), false);
                    return;
            }

            var rows = new List<HighScoreRow>(shown.Rows.Count + 1);
            foreach (var row in shown.Rows)
            {
                rows.Add(Written(row));
            }

            var playerRow = shown.PlayerIndex;
            if (shown.HasPinned)
            {
                playerRow = rows.Count;
                rows.Add(Written(shown.Pinned));
            }

            view.ShowOnlineRows(heading, rows, playerRow);
        }

        // A player's name is theirs, written as the board gives it, in capitals as the rest of the board.
        private HighScoreRow Written(in LeaderboardRow row)
        {
            var culture = localizer.Language.Culture;
            return new HighScoreRow(row.Rank.ToString(culture), row.Value.ToString("N0", culture), row.Name.ToUpperInvariant());
        }

        private void OnLanguageChanged(Language language)
        {
            browser.Reload();
        }
    }
}
