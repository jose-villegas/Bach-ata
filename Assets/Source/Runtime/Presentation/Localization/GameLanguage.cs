using Shared.Localization;
using UnityEngine;

namespace LunarDeploy.Presentation.Localization
{
    /// <summary>
    /// The game's language, set up once as the game scene starts (<c>GameLoader</c>), before the loading screen
    /// writes a word: the string tables, the player's language (their choice, else the device's), the script fonts,
    /// and the localizer on <see cref="LocalizerHost"/> for every label and for the code that writes text. Taken
    /// down again with the scene, which in the Editor puts TextMesh Pro's fallback lists back as they were.
    /// </summary>
    internal static class GameLanguage
    {
        /// <summary>The PlayerPrefs key the player's choice is kept under.</summary>
        internal const string StoreKey = "Language";

        private static Localizer localizer;
        private static Localizer withoutTables;
        private static ScriptFontFallback fonts;

        /// <summary>
        /// The game's localizer; before it is installed (a HUD opened without the game scene), one with no tables,
        /// which writes each key and logs it.
        /// </summary>
        internal static ILocalizer Current => localizer ?? (withoutTables ??= new Localizer(LanguageSet.Parse(System.Array.Empty<string>())));

        internal static ILanguageSelection Selection { get; private set; }

        /// <summary>The script fonts, for naming each language in its own; null before the language is installed.</summary>
        internal static IScriptFonts Fonts => fonts;

        internal static void Install(ILocalizationSettings settings)
        {
            if (localizer != null)
            {
                return;
            }

            if (settings == null)
            {
                Debug.LogError("[Localization] No localization settings; every label shows its key");
            }

            localizer = new Localizer(settings != null ? LanguageSet.Load(settings) : LanguageSet.Parse(System.Array.Empty<string>()));
            Selection = new LanguageSelection(localizer, new PlayerPrefsLanguageStore(StoreKey), DeviceLocale.Tag());
            if (settings != null)
            {
                fonts = new ScriptFontFallback(settings, localizer);
                fonts.Install();
            }

            LocalizerHost.Attach(localizer);
        }

        internal static void Uninstall()
        {
            fonts?.Dispose();
            fonts = null;
            localizer?.Dispose();
            localizer = null;
            Selection = null;
        }
    }
}
