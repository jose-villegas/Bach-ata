using System;
using Shared.Localization;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// The language row in OPTIONS: shows the player's choice as the pop-up opens, switches the language at once on a
    /// pick from the list, so every label writes itself again in it, and keeps the choice on the device as the pop-up
    /// closes.
    /// </summary>
    internal sealed class LanguageMenu : IDisposable
    {
        private readonly ILanguageSelection selection;
        private readonly ILanguageMenuView view;

        internal LanguageMenu(ILanguageSelection selection, ILanguageMenuView view)
        {
            this.selection = selection;
            this.view = view;
            view.Picked += Pick;
        }

        public void Dispose()
        {
            view.Picked -= Pick;
        }

        internal void Open()
        {
            Show();
        }

        internal void Close()
        {
            view.CloseList();
            selection.Save();
        }

        private void Pick(int row)
        {
            var languages = selection.Languages;
            if (row < 0 || row > languages.Count)
            {
                return;
            }

            selection.Choose(row == 0 ? null : languages[row - 1]);
            Show();
        }

        private void Show()
        {
            view.ShowLanguages(selection.Languages, selection.Choice, selection.Detected);
        }
    }
}
