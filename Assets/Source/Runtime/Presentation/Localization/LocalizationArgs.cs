namespace LunarDeploy.Presentation.Localization
{
    /// <summary>
    /// The names the tables' templates fill (<c>{round}</c>), so each language puts each value where its grammar
    /// wants it. A translation uses the same names as English; the tests check it.
    /// </summary>
    internal static class LocalizationArgs
    {
        internal const string Score = "score";
        internal const string Round = "round";
        internal const string Rounds = "rounds";
        internal const string Kills = "kills";

        /// <summary>A time of play, written as numbers (<c>2:05</c>), the same in every language.</summary>
        internal const string Time = "time";

        internal const string Progress = "progress";
        internal const string Target = "target";

        /// <summary>A pickup's level on a pop-up.</summary>
        internal const string Value = "value";

        internal const string Date = "date";
        internal const string Percent = "percent";

        /// <summary>A language's name in its own words, its table's <c>@name</c>.</summary>
        internal const string Language = "language";
    }
}
