using System;
using System.Globalization;
using BachAta.Simulation;

namespace BachAta.Presentation.Scores
{
    /// <summary>
    /// Puts each finished round on the <see cref="HighScores"/> board and sends its score online. One entry per run:
    /// a run that continued past a victory replaces its earlier one. A run that isn't <see cref="GameState.Ranked"/>
    /// (practice, or damage was off) leaves the board, the wins and the online leaderboards alone.
    /// </summary>
    internal sealed class RunRecorder
    {
        private readonly HighScores scores;
        private readonly Action<long> send;
        private HighScoreEntry entry;
        private bool recorded;
        private bool won;

        internal RunRecorder(HighScores scores, Action<long> send)
        {
            this.scores = scores;
            this.send = send;
        }

        /// <summary>The next round belongs to a new run.</summary>
        internal void BeginRun()
        {
            recorded = false;
            won = false;
        }

        /// <summary>Records a finished round; false when it doesn't count. <paramref name="rank"/> is its place on the board.</summary>
        internal bool TryRecord(in GameState round, out int rank)
        {
            rank = HighScores.NotRanked;
            if (!round.Ranked)
            {
                return false;
            }

            if (round.Phase == GamePhase.Victory)
            {
                scores.AddWin();
                won = true;
            }

            var date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var latest = new HighScoreEntry(round.Score, round.RoundsCleared, won, round.Kills, (int)round.ElapsedSeconds, date);
            rank = recorded ? scores.Replace(entry, latest) : scores.Record(latest);
            entry = latest;
            recorded = rank != HighScores.NotRanked;
            send(round.Score);
            return true;
        }
    }
}
