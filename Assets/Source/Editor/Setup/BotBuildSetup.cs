using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Build;

namespace BachAta.Editor.Setup
{
    /// <summary>
    /// Copies of the Android game for bot runs on one device (Tools/bots/device_bots.py): copy n is
    /// the app com.bachata.bot.n&lt;n&gt; in Builds/Android/bot-n&lt;n&gt;.apk, named "Bach-ata bot.n&lt;n&gt;",
    /// so several install side by side, and keeps playing while another window has the focus. The
    /// bot itself is chosen at launch, so every copy is the same game. Every setting a copy changes
    /// is put back after the builds. Switch to Android first, then
    /// <c>unity command bachata_build_android_bots --copies 6 --detach</c> and <c>unity job wait &lt;id&gt;</c>.
    /// </summary>
    internal static class BotBuildSetup
    {
        internal const string BotId = "com.bachata.bot.n";

        [CliCommand("bachata_build_android_bots",
            "Build Android copies for bot runs on one device: com.bachata.bot.n1..nN into Builds/Android/bot-n1..nN.apk. Takes minutes each; run with --detach.")]
        public static object BuildCommand([CliArg("copies", "How many copies (default 6).")] int copies = 6)
        {
            ProjectSetup.Run();
            var target = NamedBuildTarget.Android;
            var id = PlayerSettings.GetApplicationIdentifier(target);
            var product = PlayerSettings.productName;
            var resizeable = PlayerSettings.Android.resizeableActivity;
            var withoutFocus = PlayerSettings.Android.runWithoutFocus;
            var built = new List<object>();
            try
            {
                for (var n = 1; n <= copies; n++)
                {
                    PlayerSettings.SetApplicationIdentifier(target, BotId + n);
                    PlayerSettings.productName = ProjectSetup.PublicName + " bot.n" + n;

                    // Copies stand side by side in freeform windows; each would pause whenever another took the focus.
                    PlayerSettings.Android.resizeableActivity = true;
                    PlayerSettings.Android.runWithoutFocus = true;
                    var output = $"Builds/Android/bot-n{n}.apk";
                    try
                    {
                        built.Add(BuildSetup.Build(BuildTarget.Android, output, BuildOptions.None, false));
                    }
                    catch (MissingEntityScenesException)
                    {
                        built.Add(BuildSetup.Build(BuildTarget.Android, output, BuildOptions.None, false));
                    }
                }
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(target, id);
                PlayerSettings.productName = product;
                PlayerSettings.Android.resizeableActivity = resizeable;
                PlayerSettings.Android.runWithoutFocus = withoutFocus;
                AssetDatabase.SaveAssets();
            }

            return built;
        }
    }
}
