using System.Collections.Generic;
using System.Text;
using BachAta.Bosses;
using BachAta.Presentation.Localization;
using BachAta.Rules;
using BachAta.Simulation;
using Shared.Localization;
using Unity.Entities;

namespace BachAta.Presentation.Hud
{
    /// <summary>
    /// Turns the baked win conditions into the HUD objective line, e.g. "ROUNDS 2/5  or  SCORE 1,200/25,000",
    /// each goal from its template in the player's language. Rebuilds only when the whole-number progress or the
    /// language changes, so it allocates at most once per second for a timer and otherwise only on real progress.
    /// </summary>
    public sealed class ObjectiveFormatter
    {
        private readonly ILocalizer localizer;
        private readonly StringBuilder builder = new();
        private readonly List<int> lastProgress = new();
        private WinMode lastMode;
        private BossGoal lastPractice;
        private int lastRemaining;
        private int lastWins;
        private Language lastLanguage;
        private string text;

        public ObjectiveFormatter(ILocalizer localizer)
        {
            this.localizer = localizer;
        }

        public string Format(WinMode mode, DynamicBuffer<WinConditionElement> conditions, in GameState state)
        {
            if (text != null && !Changed(mode, conditions, state))
            {
                return text;
            }

            lastMode = mode;
            lastWins = state.Wins;
            lastLanguage = localizer.Language;
            lastPractice = state.Practice;
            lastRemaining = state.BossRemaining;
            if (lastPractice != BossGoal.None)
            {
                var key = lastPractice == BossGoal.Core ? LocalizationKeys.Objective.Core : LocalizationKeys.Objective.Parts;
                text = localizer.Format(key, LocalizationArgs.Value, lastRemaining);
                return text;
            }

            lastProgress.Clear();
            for (var i = 0; i < conditions.Length; i++)
            {
                lastProgress.Add((int)WinConditions.Progress(conditions[i].Kind, state));
            }

            // The table trims a value's ends, so the gap around the joiner is the code's.
            var joiner = "  " + localizer.Get(mode == WinMode.Any ? LocalizationKeys.Objective.Any : LocalizationKeys.Objective.All) + "  ";
            builder.Clear();
            for (var i = 0; i < conditions.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(joiner);
                }

                builder.Append(Goal(conditions[i], state));
            }

            text = builder.ToString();
            return text;
        }

        // Exact comparison of the displayed (whole-number) progress; no hashing.
        private bool Changed(WinMode mode, DynamicBuffer<WinConditionElement> conditions, in GameState state)
        {
            if (localizer.Language != lastLanguage || lastPractice != state.Practice)
            {
                return true;
            }

            if (lastPractice != BossGoal.None)
            {
                return lastRemaining != state.BossRemaining;
            }

            if (mode != lastMode || conditions.Length != lastProgress.Count || state.Wins != lastWins)
            {
                return true;
            }

            for (var i = 0; i < conditions.Length; i++)
            {
                if ((int)WinConditions.Progress(conditions[i].Kind, state) != lastProgress[i])
                {
                    return true;
                }
            }

            return false;
        }

        private string Goal(in WinConditionElement condition, in GameState state)
        {
            var progress = (int)WinConditions.Progress(condition.Kind, state);
            var target = (int)WinConditions.TargetFor(condition, state.Wins);
            switch (condition.Kind)
            {
                case WinConditionKind.SurviveSeconds:
                    return localizer.Format(LocalizationKeys.Objective.Survive, LocalizationArgs.Progress, HudModel.FormatTime(progress),
                        LocalizationArgs.Target, HudModel.FormatTime(target));
                case WinConditionKind.ReachScore:
                    return localizer.Format(LocalizationKeys.Objective.Score, LocalizationArgs.Progress, progress, LocalizationArgs.Target, target);
                case WinConditionKind.DestroyEnemies:
                    return localizer.Format(LocalizationKeys.Objective.Kills, LocalizationArgs.Progress, progress, LocalizationArgs.Target, target);
                default:
                    return localizer.Format(LocalizationKeys.Objective.Rounds, LocalizationArgs.Progress, progress, LocalizationArgs.Target, target);
            }
        }
    }
}
