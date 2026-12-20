using System.Reflection;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace BachAta.Editor.Setup
{
    /// <summary>
    /// Build-time Addressables fix. The groups themselves (a local "UI" group with the HUD at
    /// "UI/Hud", LZ4 because LZMA can't be decompressed on WebGL, built with every player) are
    /// ordinary assets in Assets/AddressableAssetsData, edited in the Groups window.
    /// </summary>
    internal static class AddressablesSetup
    {
        /// <summary>
        /// The first content build in a project opens a modal "Addressables Build Report" dialog,
        /// which freezes an editor driven from the CLI until someone clicks it. Its "already asked"
        /// flag is internal, so it is set through reflection; if a package update renames it, the
        /// build still works and only the dialog comes back.
        /// </summary>
        internal static void SkipFirstBuildDialog()
        {
            var flag = typeof(ProjectConfigData).GetProperty("UserHasBeenInformedAboutBuildReportSettingPreBuild", BindingFlags.NonPublic | BindingFlags.Static);
            if (flag == null)
            {
                Debug.LogWarning("[AddressablesSetup] Build-report prompt flag not found; the first build may show a dialog.");
                return;
            }

            flag.SetValue(null, true);
        }
    }
}
