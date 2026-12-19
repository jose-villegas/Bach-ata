using System;
using Shared.Leaderboards;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// Lunar Deploy's part of the shared leaderboards: which board a build sends to, the stand-in where there is no
    /// leaderboard with its made-up page, and where unsent scores are kept.
    /// </summary>
    internal static class LeaderboardSetup
    {
        /// <summary>The PlayerPrefs key unsent scores are kept under.</summary>
        internal const string UnsentKey = "LeaderboardUnsent";

        private const long SamplePlayerRank = 23;
        private const long SamplePlayerScore = 41_250;

        // A country's made-up page has fewer players than the world's, so a switch between them shows.
        private const int CountryPlayers = 4;

        // The made-up page's players, top first.
        private static readonly string[] SampleNames =
        {
            "Nova", "Orbit", "Kestrel", "Vega", "Juno", "Talon", "Rigel", "Comet", "Lyra", "Zenith",
        };

        /// <summary>The test board for a build with checks (its dev tools can inflate a score); the live one otherwise.</summary>
        internal static LeaderboardBoard Board
        {
            get
            {
#if UNITY_ENABLE_CHECKS
                return LeaderboardBoard.Test;
#else
                return LeaderboardBoard.Live;
#endif
            }
        }

        /// <summary>
        /// Where there is no leaderboard: in the Editor and a build with checks a board of made-up players, so the
        /// online tabs can be seen and tried without a device; a release build has none, and no tabs.
        /// </summary>
        internal static ILeaderboardService StandIn()
        {
#if UNITY_EDITOR || UNITY_ENABLE_CHECKS
            return new NoLeaderboardService(SamplePage);
#else
            return new NoLeaderboardService();
#endif
        }

        /// <summary>The stand-in's page for a board: a country's shorter than the world's, the same every time.</summary>
        internal static LeaderboardPage SamplePage(LeaderboardTarget target, LeaderboardSpan span, int count)
        {
            return SamplePage(target.IsWorld ? count : Math.Min(count, CountryPlayers));
        }

        /// <summary>The made-up page: its players best first, each some way behind the one above, and the player below them all.</summary>
        internal static LeaderboardPage SamplePage(int count)
        {
            var players = Math.Min(Math.Max(count, 0), SampleNames.Length);
            var rows = new LeaderboardRow[players];
            var score = 412_800L;
            for (var i = 0; i < players; i++)
            {
                rows[i] = new LeaderboardRow(i + 1, SampleNames[i], score, false);
                score -= 23_450L + (i * 3_170L);
            }

            return new LeaderboardPage(rows, true, new LeaderboardRow(SamplePlayerRank, "You", SamplePlayerScore, true));
        }
    }
}
