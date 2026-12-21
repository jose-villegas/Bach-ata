using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using BachAta.Bosses;
using BachAta.Presentation.Localization;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using Shared.Localization;

namespace BachAta.Presentation.Hud
{
    /// <summary>What the HUD shows, copied out of the simulation once per frame.</summary>
    public readonly struct HudSnapshot
    {
        public readonly GameState State;
        public readonly int Health;
        public readonly int MaxHealth;

        /// <summary>Pre-formatted by the presenter, which only rebuilds it when the progress changes.</summary>
        public readonly string ObjectiveText;

        public HudSnapshot(in GameState state, int health, int maxHealth, string objectiveText)
        {
            State = state;
            Health = health;
            MaxHealth = maxHealth;
            ObjectiveText = objectiveText;
        }
    }

    /// <summary>One run of the high-score table, formatted for display.</summary>
    public readonly struct HighScoreRow
    {
        public readonly string Rank;
        public readonly string Score;
        public readonly string Detail;

        /// <summary>The expanded board's second line: kills, time and date, each when known; else empty.</summary>
        public readonly string More;

        public HighScoreRow(string rank, string score, string detail, string more = "")
        {
            Rank = rank;
            Score = score;
            Detail = detail;
            More = more;
        }
    }

    /// <summary>
    /// The HUD's state. Plain C# with the standard .NET change interface: no UI framework types, so
    /// it is unit-testable and survives a UI technology swap. Raises a change only when a value
    /// actually changes, so strings are formatted once per change, not once per frame. Its words come
    /// from the string tables in the player's language (<see cref="ILocalizer"/>), its numbers and dates in that
    /// language's culture; a change of language writes every line again.
    /// </summary>
    public sealed class HudModel : INotifyPropertyChanged, IDisposable
    {
        private readonly ILocalizer localizer;
        private readonly List<HighScoreRow> highScoreRows = new();
        private readonly List<HighScoreEntry> highScoreEntries = new();

        private bool hasSnapshot;
        private HudSnapshot current;
        private int storedBest;
        private int shownBest = -1;

        public event PropertyChangedEventHandler PropertyChanged;

        public string ScoreText { get; private set; } = "0";

        /// <summary>0 to 1.</summary>
        public float HealthFraction { get; private set; } = 1f;

        public int Lives { get; private set; }

        /// <summary>The life a heal past full health just added; notified once per new life.</summary>
        public int RestoredLife { get; private set; } = -1;

        public bool IsHealthLow { get; private set; }

        public string RoundText { get; private set; }

        public string ObjectiveText { get; private set; } = string.Empty;

        public GamePhase Phase { get; private set; }

        public string ResultTitle { get; private set; } = string.Empty;

        public string ResultDetail { get; private set; } = string.Empty;

        /// <summary>"HI" plus the higher of the saved best and the score being played.</summary>
        public string BestText { get; private set; } = string.Empty;

        public IReadOnlyList<HighScoreRow> HighScoreRows => highScoreRows;

        /// <summary>Row of the round that just ended, or <see cref="HighScores.NotRanked"/>.</summary>
        public int NewHighScoreRank { get; private set; } = HighScores.NotRanked;

        /// <summary>At or below this fraction of max health, the bar turns red and blinks.</summary>
        public float LowHealthFraction { get; set; } = 0.34f;

        private CultureInfo Culture => localizer.Language.Culture;

        public HudModel(ILocalizer localizer)
        {
            this.localizer = localizer;
            RoundText = localizer.Format(LocalizationKeys.Hud.Round, LocalizationArgs.Round, 1);
            this.localizer.LanguageChanged += OnLanguageChanged;
        }

        public void Dispose()
        {
            localizer.LanguageChanged -= OnLanguageChanged;
        }

        /// <summary>Returns true on the one snapshot where the round ends, to record its score once.</summary>
        public bool Apply(in HudSnapshot snapshot)
        {
            var first = !hasSnapshot;
            hasSnapshot = true;
            var state = snapshot.State;
            var previous = current.State;

            ApplyScore(state, first);
            ApplyLives(snapshot, first);

            if (first || state.RoundsCleared != previous.RoundsCleared)
            {
                WriteRound(state);
            }

            if (first || snapshot.ObjectiveText != current.ObjectiveText)
            {
                ObjectiveText = snapshot.ObjectiveText ?? string.Empty;
                Notify(nameof(ObjectiveText));
            }

            if (first || snapshot.Health != current.Health || snapshot.MaxHealth != current.MaxHealth)
            {
                ApplyHealth(snapshot.Health, snapshot.MaxHealth, first);
            }

            var roundEnded = false;
            if (first || state.Phase != previous.Phase)
            {
                roundEnded = state.Phase.IsRoundOver() && (first || !previous.Phase.IsRoundOver());
                ApplyPhase(state);
            }

            current = snapshot;
            return roundEnded;
        }

        /// <summary>Shows the saved board; <paramref name="newRank"/> marks the round that just made it.</summary>
        public void SetHighScores(IReadOnlyList<HighScoreEntry> entries, int newRank)
        {
            highScoreEntries.Clear();
            highScoreEntries.AddRange(entries);
            NewHighScoreRank = newRank;
            storedBest = entries.Count > 0 ? entries[0].Score : 0;
            WriteHighScores();
            RefreshBest(current.State);
        }

        /// <summary>A time of play as minutes and seconds (<c>2:05</c>), the same in every language.</summary>
        internal static string FormatTime(float seconds)
        {
            var whole = (int)seconds;
            return (whole / 60).ToString(CultureInfo.InvariantCulture) + ":" + (whole % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>A date kept as <c>yyyy-MM-dd</c>, written in the table's format; as kept if it doesn't read as one.</summary>
        internal static string FormatDate(ILocalizer localizer, string date)
        {
            return DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? localizer.Format(LocalizationKeys.Board.Date, LocalizationArgs.Date, day)
                : date;
        }

        private void WriteHighScores()
        {
            highScoreRows.Clear();
            for (var i = 0; i < highScoreEntries.Count; i++)
            {
                var entry = highScoreEntries[i];
                highScoreRows.Add(new HighScoreRow(
                    (i + 1).ToString(Culture),
                    entry.Score.ToString("N0", Culture),
                    entry.Victory
                        ? localizer.Get(LocalizationKeys.Board.Victory)
                        : localizer.Format(LocalizationKeys.Board.Rounds, LocalizationArgs.Rounds, entry.Rounds),
                    FormatMore(entry)));
            }

            Notify(nameof(HighScoreRows));
        }

        // Entries saved before kills, time and date were kept have none of them: leave each out, not "0".
        private string FormatMore(in HighScoreEntry entry)
        {
            var parts = new List<string>(3);
            if (entry.Kills > 0)
            {
                parts.Add(localizer.Format(LocalizationKeys.Board.Kills, LocalizationArgs.Kills, entry.Kills));
            }

            if (entry.Seconds > 0)
            {
                parts.Add(localizer.Format(LocalizationKeys.Board.Time, LocalizationArgs.Time, FormatTime(entry.Seconds)));
            }

            if (entry.Date.Length > 0)
            {
                parts.Add(FormatDate(localizer, entry.Date));
            }

            return string.Join("  ", parts);
        }

        private void ApplyScore(in GameState state, bool first)
        {
            if (first || state.Score != current.State.Score)
            {
                ScoreText = state.Score.ToString("N0", Culture);
                Notify(nameof(ScoreText));
            }

            if (state.Practice != BossGoal.None && NewHighScoreRank != HighScores.NotRanked)
            {
                NewHighScoreRank = HighScores.NotRanked;
                Notify(nameof(HighScoreRows));
            }

            RefreshBest(state);
        }

        private void ApplyLives(in HudSnapshot snapshot, bool first)
        {
            var state = snapshot.State;
            if (first || state.Lives != current.State.Lives)
            {
                // Mid-round, lives only rise when a heal past full health starts a new one (a restart changes the phase too).
                var restored = !first && state.Lives > current.State.Lives && state.IsPlaying && current.State.IsPlaying;
                Lives = state.Lives;
                Notify(nameof(Lives));
                if (restored)
                {
                    RestoredLife = state.Lives - 1;
                    Notify(nameof(RestoredLife));
                }
            }
        }

        private void ApplyHealth(int health, int maxHealth, bool first)
        {
            HealthFraction = maxHealth > 0 ? Math.Clamp((float)health / maxHealth, 0f, 1f) : 0f;
            Notify(nameof(HealthFraction));

            // Zero health is the respawn frame, not a warning state; the bar is simply empty.
            var low = health > 0 && HealthFraction <= LowHealthFraction;
            if (first || low != IsHealthLow)
            {
                IsHealthLow = low;
                Notify(nameof(IsHealthLow));
            }
        }

        private void ApplyPhase(in GameState state)
        {
            Phase = state.Phase;
            WriteResult(state);
            Notify(nameof(Phase));
        }

        // The result text is built once, when the round ends, from the final stats.
        private void WriteResult(in GameState state)
        {
            ResultTitle = state.Phase == GamePhase.Victory ? localizer.Get(LocalizationKeys.Result.Victory)
                : state.Phase == GamePhase.GameOver ? localizer.Get(LocalizationKeys.Result.GameOver)
                : string.Empty;
            ResultDetail = !state.Phase.IsRoundOver()
                ? string.Empty
                : localizer.Format(LocalizationKeys.Result.ScoreTime, LocalizationArgs.Score, state.Score,
                      LocalizationArgs.Time, FormatTime(state.ElapsedSeconds))
                  + "\n" + localizer.Format(LocalizationKeys.Result.KillsRounds, LocalizationArgs.Kills, state.Kills,
                      LocalizationArgs.Rounds, state.RoundsCleared);

            Notify(nameof(ResultTitle));
            Notify(nameof(ResultDetail));
        }

        private void WriteRound(in GameState state)
        {
            RoundText = localizer.Format(LocalizationKeys.Hud.Round, LocalizationArgs.Round, state.RoundsCleared + 1);
            Notify(nameof(RoundText));
        }

        private void RefreshBest(in GameState state)
        {
            var best = state.Practice == BossGoal.None && state.Phase != GamePhase.Ready
                ? Math.Max(storedBest, state.Score) : storedBest;
            if (best == shownBest)
            {
                return;
            }

            shownBest = best;
            WriteBest();
        }

        private void WriteBest()
        {
            BestText = localizer.Format(LocalizationKeys.Hud.Best, LocalizationArgs.Score, shownBest);
            Notify(nameof(BestText));
        }

        // Every line from the tables is written again in the new language, its numbers in its culture.
        private void OnLanguageChanged(Language language)
        {
            WriteHighScores();
            if (shownBest >= 0)
            {
                WriteBest();
            }

            if (!hasSnapshot)
            {
                RoundText = localizer.Format(LocalizationKeys.Hud.Round, LocalizationArgs.Round, 1);
                Notify(nameof(RoundText));
                return;
            }

            ScoreText = current.State.Score.ToString("N0", Culture);
            Notify(nameof(ScoreText));
            WriteRound(current.State);
            WriteResult(current.State);
        }

        private void Notify(string property)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }
}
