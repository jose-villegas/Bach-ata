using System;
using System.Collections.Generic;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>What the scoreboard panel shows: the runs saved on this device (where there is no online board, and no tab), the world's board or the player's country's.</summary>
    public enum BoardTab
    {
        Local,
        World,
        Country,
    }

    /// <summary>The scoreboard panel as <see cref="Scoreboard"/> sees it.</summary>
    public interface IScoreboardView
    {
        /// <summary>A tab was pressed.</summary>
        event Action<BoardTab> TabChosen;

        /// <summary>SIGN IN was pressed, where the panel offers it.</summary>
        event Action SignInPressed;

        /// <summary>
        /// Shows the tabs when there is an online board, WORLD and beside it the country's (its flag and code) when
        /// <paramref name="country"/> isn't empty; with no online board, none at all.
        /// </summary>
        void ShowTabs(bool online, string country);

        /// <summary>Marks the tab and shows its board: the saved runs for <see cref="BoardTab.Local"/>, which has no tab.</summary>
        void SelectTab(BoardTab tab);

        /// <summary>An online board's rows under its heading, the player's own marked (-1 when not among them).</summary>
        void ShowOnlineRows(string heading, IReadOnlyList<HighScoreRow> rows, int playerRow);

        /// <summary>One line under an online board's heading in place of its rows, with SIGN IN under it when <paramref name="offerSignIn"/>.</summary>
        void ShowOnlineLine(string heading, string line, bool offerSignIn);
    }
}
