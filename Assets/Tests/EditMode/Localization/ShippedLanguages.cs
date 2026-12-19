using Shared.Localization;
using UnityEditor;

namespace LunarDeploy.Tests.Localization
{
    /// <summary>The shipped localization settings, and a localizer over their tables, reading English.</summary>
    internal static class ShippedLanguages
    {
        internal const string SettingsPath = "Assets/Settings/LocalizationSettings.asset";
        internal const string TablesFolder = "Assets/Settings/Localization";

        internal static LocalizationSettings Settings => AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsPath);

        /// <summary>A localizer over the shipped tables, in English, the source, whatever the machine's language.</summary>
        internal static Localizer English()
        {
            return new Localizer(LanguageSet.Load(Settings));
        }
    }
}
