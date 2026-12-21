namespace BachAta.Presentation.Localization
{
    /// <summary>
    /// The catalogue of string-table keys (<c>Assets/Settings/Localization</c>): one nested class per screen, each
    /// key <c>screen.thing</c> in lower snake case. Code names a key from here, never as a literal; a fixed label
    /// names its key on its <see cref="Shared.Localization.LocalizedText"/>. The EditMode tests check that every key
    /// here and on a label is in the English table, and that every key in it is named by one of them.
    /// </summary>
    internal static class LocalizationKeys
    {
        internal static class Game
        {
            internal const string Title = "game.title";
        }

        /// <summary>The top bar (<c>HudModel</c>).</summary>
        internal static class Hud
        {
            /// <summary>The best score so far, as <see cref="LocalizationArgs.Score"/>.</summary>
            internal const string Best = "hud.best";

            /// <summary>The round being played, as <see cref="LocalizationArgs.Round"/>.</summary>
            internal const string Round = "hud.round";
        }

        /// <summary>
        /// The objective line (<c>ObjectiveFormatter</c>): each goal's <see cref="LocalizationArgs.Progress"/> against
        /// its <see cref="LocalizationArgs.Target"/>, joined by <see cref="Any"/> or <see cref="All"/>.
        /// </summary>
        internal static class Objective
        {
            internal const string Survive = "objective.survive";
            internal const string Score = "objective.score";
            internal const string Kills = "objective.kills";
            internal const string Core = "objective.core";
            internal const string Parts = "objective.parts";
            internal const string Incoming = "objective.incoming";
            internal const string MajorIncoming = "objective.major_incoming";
            internal const string BossCore = "objective.boss_core";
            internal const string BossParts = "objective.boss_parts";
            internal const string Rounds = "objective.rounds";
            internal const string Any = "objective.any";
            internal const string All = "objective.all";
        }

        /// <summary>The labels that float up from a pickup (<c>ScorePopups</c>), the level as <see cref="LocalizationArgs.Value"/>.</summary>
        internal static class Popup
        {
            internal const string Power = "popup.power";
            internal const string MaxPower = "popup.max_power";
            internal const string Shield = "popup.shield";
            internal const string MaxShield = "popup.max_shield";
        }

        /// <summary>The big button under the scoreboard, and the keyboard hint below it (<c>HudView</c>).</summary>
        internal static class Menu
        {
            internal const string Start = "menu.start";
            internal const string PlayAgain = "menu.play_again";
            internal const string Continue = "menu.continue";
            internal const string Hint = "menu.hint";
        }

        /// <summary>The result screen's title and its two lines of stats (<c>HudModel</c>).</summary>
        internal static class Result
        {
            internal const string Victory = "result.victory";
            internal const string GameOver = "result.game_over";
            internal const string ScoreTime = "result.score_time";
            internal const string KillsRounds = "result.kills_rounds";
        }

        /// <summary>The scoreboard (<c>HudModel</c>, <c>HudView</c>, <c>Scoreboard</c>).</summary>
        internal static class Board
        {
            internal const string Title = "board.title";
            internal const string NewHighScore = "board.new_high_score";
            internal const string NoSavedScores = "board.no_saved_scores";
            internal const string Victory = "board.victory";
            internal const string Rounds = "board.rounds";
            internal const string Kills = "board.kills";
            internal const string Time = "board.time";

            /// <summary>A run's date, as <see cref="LocalizationArgs.Date"/>; the format is the table's.</summary>
            internal const string Date = "board.date";

            internal const string More = "board.more";
            internal const string Less = "board.less";
            internal const string World = "board.world";
            internal const string SignIn = "board.sign_in";
            internal const string Loading = "board.loading";
            internal const string SignedOut = "board.signed_out";
            internal const string Offline = "board.offline";
            internal const string Unavailable = "board.unavailable";
            internal const string Empty = "board.empty";
        }

        /// <summary>The options pop-up, which is the pause during a round (<c>HudView</c>).</summary>
        internal static class Options
        {
            internal const string Title = "options.title";
            internal const string Paused = "options.paused";
            internal const string Music = "options.music";
            internal const string Effects = "options.effects";
            internal const string Vibration = "options.vibration";
            internal const string Done = "options.done";
            internal const string Resume = "options.resume";
            internal const string Quit = "options.quit";
            internal const string Language = "options.language";
            internal const string LanguageAuto = "options.language_auto";
        }

        /// <summary>The loading screen (<c>LoadingScreen</c>).</summary>
        internal static class Loading
        {
            internal const string Progress = "loading.progress";
            internal const string Failed = "loading.failed";
        }
    }
}
