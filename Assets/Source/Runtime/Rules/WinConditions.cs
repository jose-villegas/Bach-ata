using System;
using LunarDeploy.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace LunarDeploy.Rules
{
    public enum WinConditionKind : byte
    {
        SurviveSeconds,
        ReachScore,
        DestroyEnemies,
        ClearRounds,
    }

    public enum WinMode : byte
    {
        /// <summary>Win when any one condition is met.</summary>
        Any,

        /// <summary>Win only when every condition is met.</summary>
        All,
    }

    /// <summary>
    /// Singleton: how the <see cref="WinConditionElement"/> buffer on the same entity combines, how
    /// kills score, and how often power can drop.
    /// </summary>
    public struct WinRules : IComponentData
    {
        public WinMode Mode;

        /// <summary>Each round cleared adds this fraction to every kill's score (0.25 = +25% per round).</summary>
        public float ScoreBonusPerRound;

        /// <summary>Kill scores round to a multiple of this (50: 215 → 200, 225 → 250).</summary>
        public int ScoreStep;

        /// <summary>After a power pickup drops, no other can for this many seconds of play.</summary>
        public float PowerDropCooldown;

        /// <summary>No pickup of any kind drops while this many are on the board; 0 = no cap.</summary>
        public int MaxPickups;

        /// <summary>Health chances rise by up to this fraction of themselves as the player's health runs out (see <c>DropPity</c>).</summary>
        public float HealthPity;

        /// <summary>Power chances rise by up to this fraction of themselves as the gun trails the rounds' pace.</summary>
        public float PowerPity;

        /// <summary>Rounds cleared by which the pace expects max power.</summary>
        public int PowerPaceRounds;

        /// <summary>The most of a chance that leans to the other pickup while one is held full (see <c>DropPity.FullShare</c>).</summary>
        public float FullPity;

        /// <summary>Seconds held full before that lean is at its most.</summary>
        public float FullPitySeconds;
    }

    /// <summary>
    /// One win condition: reach <see cref="Target"/> in the stat <see cref="Kind"/> measures, plus
    /// <see cref="GrowthPerWin"/> for every level already won. Serializable, so
    /// <see cref="LevelRules"/> stores it as-is and the baker copies it.
    /// </summary>
    [Serializable]
    [InternalBufferCapacity(4)]
    public struct WinConditionElement : IBufferElementData
    {
        public WinConditionKind Kind;
        public float Target;
        public float GrowthPerWin;
    }

    /// <summary>Burst-compatible win evaluation, kept pure so it is unit-testable.</summary>
    public static class WinConditions
    {
        /// <summary>Progress since the level began: continuing after a victory starts every objective over.</summary>
        public static float Progress(WinConditionKind kind, in GameState state)
        {
            switch (kind)
            {
                case WinConditionKind.SurviveSeconds:
                    return state.ElapsedSeconds - state.LevelStartSeconds;
                case WinConditionKind.ReachScore:
                    return state.Score - state.LevelStartScore;
                case WinConditionKind.DestroyEnemies:
                    return state.Kills - state.LevelStartKills;
                default:
                    return state.RoundsCleared - state.LevelStartRounds;
            }
        }

        /// <summary>The target after <paramref name="wins"/> wins: linear, since later rounds are already harder.</summary>
        public static float TargetFor(in WinConditionElement condition, int wins)
        {
            return condition.Target + condition.GrowthPerWin * wins;
        }

        public static bool IsMet(in WinConditionElement condition, in GameState state)
        {
            return Progress(condition.Kind, state) >= TargetFor(condition, state.Wins);
        }

        /// <summary>
        /// A kill's score after <paramref name="roundsCleared"/> rounds: deeper rounds pay more.
        /// Rounded to the nearest <paramref name="step"/>, halves up, so scores stay tidy (215 → 200, 225 → 250).
        /// </summary>
        public static int KillScore(int baseScore, int roundsCleared, float bonusPerRound, int step)
        {
            var score = baseScore * (1f + roundsCleared * bonusPerRound);
            return step > 1 ? (int)math.floor(score / step + 0.5f) * step : (int)math.round(score);
        }

        /// <summary>No conditions means the level has no win state (endless), never an instant win.</summary>
        public static bool AreMet(WinMode mode, DynamicBuffer<WinConditionElement> conditions, in GameState state)
        {
            if (conditions.Length == 0)
            {
                return false;
            }

            for (var i = 0; i < conditions.Length; i++)
            {
                var met = IsMet(conditions[i], state);
                if (mode == WinMode.Any && met)
                {
                    return true;
                }

                if (mode == WinMode.All && !met)
                {
                    return false;
                }
            }

            return mode == WinMode.All;
        }
    }
}
