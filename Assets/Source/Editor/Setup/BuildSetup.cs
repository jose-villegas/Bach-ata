using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// Player builds from code. Switch the active target first, then run detached (builds take
    /// minutes): <c>unity command lunardeploy_build_webgl --detach</c>, then <c>unity job wait &lt;id&gt;</c>.
    /// Addressables content is built with the player (see <see cref="AddressablesSetup"/>).
    /// </summary>
    internal static class BuildSetup
    {
        internal const string WebGLOutput = "Builds/WebGL";
        internal const string WindowsOutput = "Builds/Windows/" + ProjectSetup.PublicName + ".exe";
        internal const string AndroidOutput = "Builds/Android/LunarDeploy.apk";

        [CliCommand("lunardeploy_build_webgl",
            "Apply project settings, then build the WebGL (wasm32) release player into Builds/WebGL. Takes minutes; run with --detach.")]
        public static object BuildWebGLCommand()
        {
            return Build(BuildTarget.WebGL, WebGLOutput, BuildOptions.None);
        }

        [CliCommand("lunardeploy_build_windows",
            "Build the Windows x64 player into Builds/Windows, for Tools/benchmark-windows.sh. Takes minutes; run with --detach.")]
        public static object BuildWindowsCommand()
        {
            return Build(BuildTarget.StandaloneWindows64, WindowsOutput, BuildOptions.None);
        }

        [CliCommand("lunardeploy_build_android",
            "Build the Android (ARM64, debug-signed) release APK into Builds/Android. Takes minutes; run with --detach.")]
        public static object BuildAndroidCommand()
        {
            return Build(BuildTarget.Android, AndroidOutput, BuildOptions.None);
        }

        /// <summary>Builds the player; <paramref name="setup"/> applies <see cref="ProjectSetup"/> first, which a caller that has set its own player settings skips.</summary>
        internal static object Build(BuildTarget target, string output, BuildOptions buildOptions, bool setup = true)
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

            var summary = BuildPipeline.BuildPlayer(options).summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"{target} build {summary.result}: {summary.totalErrors} error(s), see the Console.");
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
