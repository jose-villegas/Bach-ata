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
            return Build(BuildTarget.Android, checks ? AndroidChecksOutput : AndroidOutput, BuildOptions.None, checks: checks);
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
                throw new InvalidOperationException("The Release build contains the cheat menu: " + cheats);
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

            var before = PlayerSettings.GetManagedCodeVariant(target);
            var wanted = checks ? ManagedCodeVariant.Checked : ManagedCodeVariant.Release;
            if (before == wanted)
            {
                // Setting even the same value writes it into ProjectSettings.asset.
                return BuildPipeline.BuildPlayer(options);
            }

            PlayerSettings.SetManagedCodeVariant(target, wanted);
            try
            {
                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.SetManagedCodeVariant(target, before);
            }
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
