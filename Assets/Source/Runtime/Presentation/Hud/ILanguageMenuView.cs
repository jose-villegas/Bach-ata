using System;
using System.Collections.Generic;
using Shared.Localization;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>The options pop-up's language row and its list, as <see cref="LanguageMenu"/> sees them.</summary>
    internal interface ILanguageMenuView
    {
        /// <summary>A row of the list was picked: 0 is AUTO, i + 1 the i-th language.</summary>
        event Action<int> Picked;

        /// <summary>
        /// Writes the row's choice (AUTO with the language it gives, when there is no choice) and the list: AUTO,
        /// then every language, the choice marked.
        /// </summary>
        void ShowLanguages(IReadOnlyList<Language> languages, Language choice, Language detected);

        /// <summary>Closes the list, if it is open.</summary>
        void CloseList();
    }
}
