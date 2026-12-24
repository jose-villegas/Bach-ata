using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BachAta.Presentation.Scores
{
    /// <summary>
    /// One finished run on the board. Kills, time and date came later: an entry saved before them
    /// loads with 0, 0 and no date.
    /// </summary>
    [Serializable]
    public struct HighScoreEntry
    {
        [SerializeField] private int score;
        [SerializeField] private int rounds;
        [SerializeField] private bool victory;
        [SerializeField] private int kills;
        [SerializeField] private int seconds;
        [SerializeField] private string date;

        public int Score => score;

        /// <summary>Rounds cleared.</summary>
        public int Rounds => rounds;

        public bool Victory => victory;

        public int Kills => kills;

        /// <summary>Seconds the run lasted.</summary>
        public int Seconds => seconds;

        /// <summary>The day the run ended, yyyy-MM-dd, or empty.</summary>
        public string Date => date ?? string.Empty;

        public HighScoreEntry(int score, int rounds, bool victory, int kills = 0, int seconds = 0, string date = null)
        {
            this.score = score;
            this.rounds = rounds;
            this.victory = victory;
            this.kills = kills;
            this.seconds = seconds;
            this.date = date;
        }
    }

    /// <summary>
    /// The top scores, highest first, saved as JSON in PlayerPrefs: the registry on Windows,
    /// IndexedDB on WebGL, with no manual filesystem sync. Plain C#, so the ranking and
    /// persistence rules are unit-tested (under their own key) without a player or a UI.
    /// </summary>
    public sealed class HighScores
    {
        public const int NotRanked = -1;
        public const int Capacity = 20;
        public const string PlayerPrefsKey = "HighScores";

        private readonly string key;
        private readonly List<HighScoreEntry> entries = new();

        public IReadOnlyList<HighScoreEntry> Entries => entries;

        /// <summary>Levels won so far; each win raises the next round's targets.</summary>
        public int Wins { get; private set; }

        public HighScores(string playerPrefsKey)
        {
            key = playerPrefsKey;
            Load();
        }

        /// <summary>
        /// Adds a finished round if it makes the board and saves. Returns its rank (0 = best), or
        /// <see cref="NotRanked"/>. A tie ranks below the score already there: first to reach it keeps it.
        /// </summary>
        public int Record(in HighScoreEntry entry)
        {
            if (entry.Score <= 0)
            {
                return NotRanked;
            }

            var score = entry.Score;
            var rank = entries.FindIndex(existing => score > existing.Score);
            if (rank < 0)
            {
                rank = entries.Count;
            }

            if (rank >= Capacity)
            {
                return NotRanked;
            }

            entries.Insert(rank, entry);
            if (entries.Count > Capacity)
            {
                entries.RemoveAt(entries.Count - 1);
            }

            Save();
            return rank;
        }

        /// <summary>
        /// A run that continued after a victory: drops its earlier entry (if still on the board),
        /// then records the new one, so one run never takes two rows.
        /// </summary>
        public int Replace(in HighScoreEntry previous, in HighScoreEntry entry)
        {
            var old = previous;
            var index = entries.FindLastIndex(existing => existing.Score == old.Score && existing.Rounds == old.Rounds &&
                existing.Victory == old.Victory && existing.Kills == old.Kills && existing.Seconds == old.Seconds && existing.Date == old.Date);
            if (index >= 0)
            {
                entries.RemoveAt(index);
            }

            return Record(entry);
        }

        public void AddWin()
        {
            Wins++;
            Save();
        }

        /// <summary>Reads the saved board again, after something else wrote it.</summary>
        internal void Reload()
        {
            entries.Clear();
            Wins = 0;
            Load();
        }

        private void Save()
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(new Board { entries = entries.ToArray(), wins = Wins }));
            PlayerPrefs.Save();
        }

        // Missing or corrupt data starts an empty board rather than breaking the game.
        private void Load()
        {
            Board board = null;
            try
            {
                var json = PlayerPrefs.GetString(key, string.Empty);
                board = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Board>(json);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning("[HighScores] Ignoring unreadable board: " + exception.Message);
            }

            if (board?.entries == null)
            {
                return;
            }

            Wins = Mathf.Max(0, board.wins);
            // Stable ordering keeps the first run to reach a tied score ahead after reload.
            entries.AddRange(board.entries.OrderByDescending(entry => entry.Score).Take(Capacity));
        }

        // JsonUtility cannot serialize a bare array or list; it needs a wrapper object.
        [Serializable]
        private sealed class Board
        {
            public HighScoreEntry[] entries;
            public int wins;
        }
    }
}
