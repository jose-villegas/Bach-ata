using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace BachAta.Editor.Setup
{
    /// <summary>
    /// Player builds from code. Switch the active target first, then run detached (builds take
    /// minutes): <c>unity command bachata_build_webgl --detach</c>, then <c>unity job wait &lt;id&gt;</c>.
    /// Addressables content is built with the player (see <see cref="AddressablesSetup"/>).
    /// </summary>
    internal static class BuildSetup
    {
        internal const string WebGLOutput = "Builds/WebGL";
        internal const string WindowsOutput = "Builds/Windows/" + ProjectSetup.PublicName + ".exe";
        internal const string AndroidOutput = "Builds/Android/" + ProjectSetup.PublicName + ".apk";

        // Builds with checks have the cheat menu, so they never land where a public build is taken from.
        internal const string WebGLChecksOutput = "Builds/WebGL-checks";
        internal const string WindowsChecksOutput = "Builds/Windows-checks/" + ProjectSetup.PublicName + ".exe";
        internal const string AndroidChecksOutput = "Builds/Android/" + ProjectSetup.PublicName + "-checks.apk";

        internal const string AndroidChecksId = ProjectSetup.AndroidId + ".cheats";

        // The Android resolver writes the app id of every build into it.
        internal const string ResolverFile = "ProjectSettings/AndroidResolverDependencies.xml";

        private const string CheatsPackage = "Packages/com.sharedkit.cheats/";
        private const string CheatsDefine = "CHEATS_IN_RELEASE";
        private const string ChecksHelp = "Build with checks and the cheat menu, for testing, into a place of its own (default false).";

        [CliCommand("bachata_build_webgl",
            "Apply project settings, then build the WebGL (wasm32) release player into Builds/WebGL. Takes minutes; run with --detach.")]
        public static object BuildWebGLCommand([CliArg("checks", ChecksHelp)] bool checks = false)
        {
            return Build(BuildTarget.WebGL, checks ? WebGLChecksOutput : WebGLOutput, BuildOptions.None, checks: checks);
        }

        [CliCommand("bachata_build_windows",
            "Build the Windows x64 player into Builds/Windows, for Tools/benchmark-windows.sh. Takes minutes; run with --detach.")]
        public static object BuildWindowsCommand([CliArg("checks", ChecksHelp)] bool checks = false)
        {
            return Build(BuildTarget.StandaloneWindows64, checks ? WindowsChecksOutput : WindowsOutput, BuildOptions.None, checks: checks);
        }

        [CliCommand("bachata_build_android",
            "Build the Android (ARM64, debug-signed) release APK into Builds/Android. Takes minutes; run with --detach.")]
        public static object BuildAndroidCommand([CliArg("checks", ChecksHelp)] bool checks = false)
        {
            return checks ? Keeping(ResolverFile, BuildAndroidChecks) : Build(BuildTarget.Android, AndroidOutput, BuildOptions.None);
        }

        /// <summary>Builds the player; <paramref name="setup"/> applies <see cref="ProjectSetup"/> first, which a caller that has set its own player settings skips. Release unless <paramref name="checks"/>.</summary>
        internal static object Build(BuildTarget target, string output, BuildOptions buildOptions, bool setup = true, bool checks = false)
        {
            // Addressables builds its bundles for the ACTIVE target, not the player's: building WebGL
            // from a Windows editor ships Windows bundles the browser can't load (no HUD).
            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                throw new InvalidOperationException(
                    "Active build target is " + EditorUserBuildSettings.activeBuildTarget + ". Switch first: unity command switch_build_target --target " + target + " --confirm true, then poll switch_build_target_status.");
            }

            if (setup)
            {
                ProjectSetup.Run();
            }

            AddressablesSetup.SkipFirstBuildDialog();

            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = output,
                target = target,
                options = buildOptions,
            };

            var report = BuildVariant(options, checks);
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"{target} build {summary.result}: {summary.totalErrors} error(s), see the Console.");
            }

            var cheats = report.packedAssets.SelectMany(file => file.contents).Select(asset => asset.sourceAssetPath).FirstOrDefault(IsCheat);
            if (!checks && cheats != null)
            {
                var fate = Discard(target, output) ? "It was deleted. " : "IT COULD NOT BE DELETED, don't publish " + output + ". ";
                throw new InvalidOperationException("The Release build contained the cheat menu: " + cheats + ". " + fate);
            }

            if (target == BuildTarget.Android && !HasEntityScenes(output))
            {
                throw new MissingEntityScenesException(output);
            }

            return new
            {
                output,
                sizeMegabytes = Math.Round(summary.totalSize / (1024.0 * 1024.0), 1),
                seconds = Math.Round(summary.totalTime.TotalSeconds),
            };
        }

        /// <summary>Deletes a player, so nothing can publish it; false if any of it is left. The Windows one is the whole folder around its exe.</summary>
        internal static bool Discard(BuildTarget target, string output)
        {
            var path = target == BuildTarget.StandaloneWindows64 ? Path.GetDirectoryName(output) : output;
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }

                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("[BuildSetup] " + exception.Message);
            }

            return !Directory.Exists(path) && !File.Exists(path);
        }

        /// <summary>Runs something that rewrites a file, then puts the file back as it was, also after a failure.</summary>
        internal static T Keeping<T>(string path, Func<T> run)
        {
            var before = File.ReadAllBytes(path);
            try
            {
                return run();
            }
            finally
            {
                File.WriteAllBytes(path, before);
            }
        }

        /// <summary>Whether the project settings name a code variant for this platform, rather than leave it at the default.</summary>
        internal static bool HasVariant(NamedBuildTarget target)
        {
            return VariantIndex(Variants(), target) >= 0;
        }

        /// <summary>Runs with a code variant and leaves the project settings as they were, without even an entry for the default.</summary>
        internal static T WithVariant<T>(NamedBuildTarget target, ManagedCodeVariant wanted, Func<T> run)
        {
            var before = PlayerSettings.GetManagedCodeVariant(target);
            if (before == wanted)
            {
                return run();
            }

            var named = HasVariant(target);
            PlayerSettings.SetManagedCodeVariant(target, wanted);
            try
            {
                return run();
            }
            finally
            {
                PlayerSettings.SetManagedCodeVariant(target, before);
                var variants = Variants();
                var index = VariantIndex(variants, target);
                if (!named && index >= 0)
                {
                    variants.DeleteArrayElementAtIndex(index);
                    variants.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        internal static bool IsCheat(string assetPath)
        {
            return assetPath != null && assetPath.StartsWith(CheatsPackage, StringComparison.Ordinal);
        }

        /// <summary>Whether these scripting defines would put the cheat menu into a Release build.</summary>
        internal static bool AllowsCheats(string defines)
        {
            return defines.Split(';').Any(define => define.Trim() == CheatsDefine);
        }

        // The code variant decides whether checks and the cheat menu exist, so it is never left to chance.
        private static BuildReport BuildVariant(BuildPlayerOptions options, bool checks)
        {
            var target = NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(options.target));
            if (!checks && AllowsCheats(PlayerSettings.GetScriptingDefineSymbols(target)))
            {
                throw new InvalidOperationException(CheatsDefine + " is set: a Release build would contain the cheat menu.");
            }

            try
            {
                return WithVariant(target, checks ? ManagedCodeVariant.Checked : ManagedCodeVariant.Release, () => BuildPipeline.BuildPlayer(options));
            }
            finally
            {
                AssetDatabase.SaveAssets();
            }
        }

        // An app of its own, so it installs beside the game and never touches the game's scores.
        private static object BuildAndroidChecks()
        {
            ProjectSetup.Run();
            var android = NamedBuildTarget.Android;
            var id = PlayerSettings.GetApplicationIdentifier(android);
            var product = PlayerSettings.productName;
            try
            {
                PlayerSettings.SetApplicationIdentifier(android, AndroidChecksId);
                PlayerSettings.productName = ProjectSetup.PublicName + " Cheats";
                return Build(BuildTarget.Android, AndroidChecksOutput, BuildOptions.None, setup: false, checks: true);
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(android, id);
                PlayerSettings.productName = product;
                AssetDatabase.SaveAssets();
            }
        }

        // No public API takes a platform's variant out again; this is the list the inspector writes.
        private static SerializedProperty Variants()
        {
            return new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings")).FindProperty("managedCodeVariant");
        }

        private static int VariantIndex(SerializedProperty variants, NamedBuildTarget target)
        {
            for (var i = 0; i < variants.arraySize; i++)
            {
                if (variants.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == target.TargetName)
                {
                    return i;
                }
            }

            return -1;
        }

        // The first build after a code change can come out without the baked gameplay scene: the
        // APK installs and shows the menu, but nothing plays.
        private static bool HasEntityScenes(string apk)
        {
            using var archive = new ZipArchive(File.OpenRead(apk), ZipArchiveMode.Read);
            return archive.Entries.Any(entry => entry.FullName.StartsWith("assets/EntityScenes/") && entry.FullName.EndsWith(".entities"));
        }
    }

    /// <summary>A player build that came out without its baked entity scenes; building again puts them in.</summary>
    internal sealed class MissingEntityScenesException : InvalidOperationException
    {
        internal MissingEntityScenesException(string output)
            : base(output + " has no baked entity scenes: build it again.")
        {
        }
    }
}
