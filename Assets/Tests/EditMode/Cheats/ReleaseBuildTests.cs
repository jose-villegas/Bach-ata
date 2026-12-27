using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BachAta.Editor.Setup;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.TestTools;

namespace BachAta.Tests.Cheats
{
    /// <summary>What keeps the cheat menu out of public builds.</summary>
    internal class ReleaseBuildTests
    {
        [Test]
        public void ReleasePlayer_HasNoCheatAssembly()
        {
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            if (assemblies.Any(assembly => assembly.defines.Contains("UNITY_ENABLE_CHECKS")))
            {
                Assert.Ignore("The project is set to build with checks.");
            }

            Assert.That(assemblies.Select(assembly => assembly.name), Has.None.StartsWith("Shared.Cheats"));
        }

        // The HUD is an Addressables bundle, which a build's own report doesn't list.
        [Test]
        public void Hud_DoesNotCarryTheMenu()
        {
            Assert.That(AssetDatabase.GetDependencies("Assets/UI/Hud/Hud.prefab"), Has.None.Matches<string>(BuildSetup.IsCheat));
        }

        [Test]
        public void ProjectDefines_NeverAllowCheats()
        {
            foreach (var target in new[] { NamedBuildTarget.Android, NamedBuildTarget.WebGL, NamedBuildTarget.Standalone })
            {
                Assert.That(BuildSetup.AllowsCheats(PlayerSettings.GetScriptingDefineSymbols(target)), Is.False, target.TargetName);
            }
        }

        [TestCase("", false)]
        [TestCase("SOMETHING;CHEATS_IN_RELEASE", true)]
        [TestCase("NO_CHEATS_IN_RELEASE", false)]
        public void AllowsCheats_ReadsWholeDefines(string defines, bool allows)
        {
            Assert.That(BuildSetup.AllowsCheats(defines), Is.EqualTo(allows));
        }

        [TestCase("Packages/com.sharedkit.cheats/Look/Default.asset", true)]
        [TestCase("Assets/UI/Hud/Hud.prefab", false)]
        [TestCase(null, false)]
        public void IsCheat_KnowsThePackagesAssets(string path, bool cheat)
        {
            Assert.That(BuildSetup.IsCheat(path), Is.EqualTo(cheat));
        }

        [Test]
        public void WithVariant_LeavesTheProjectSettingsAsTheyWere()
        {
            // Not the active platform, whose variant would compile the scripts again.
            var target = EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL ? NamedBuildTarget.Android : NamedBuildTarget.WebGL;
            var before = PlayerSettings.GetManagedCodeVariant(target);
            var named = BuildSetup.HasVariant(target);

            var (during, namedDuring) = BuildSetup.WithVariant(target, ManagedCodeVariant.Checked,
                () => (PlayerSettings.GetManagedCodeVariant(target), BuildSetup.HasVariant(target)));

            Assert.That(during, Is.EqualTo(ManagedCodeVariant.Checked));
            Assert.That(namedDuring, Is.True, "the entry it takes out again was never found");
            Assert.That(PlayerSettings.GetManagedCodeVariant(target), Is.EqualTo(before));
            Assert.That(BuildSetup.HasVariant(target), Is.EqualTo(named));
        }

        [TestCase(BuildTarget.StandaloneWindows64, "Windows/Game.exe", "Windows/Game_Data/level0")]
        [TestCase(BuildTarget.WebGL, "WebGL", "WebGL/index.html")]
        [TestCase(BuildTarget.Android, "Android/Game.apk", "Android/Game.apk")]
        public void Discard_LeavesNothingToPublish(BuildTarget target, string output, string inside)
        {
            var folder = Path.Combine(Path.GetTempPath(), "BachAta-" + Guid.NewGuid().ToString("N"));
            try
            {
                var other = Path.Combine(folder, "Android", "Other.apk");
                foreach (var file in new[] { Path.Combine(folder, inside), other })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file, "x");
                }

                Assert.That(BuildSetup.Discard(target, Path.Combine(folder, output)), Is.True);

                Assert.That(File.Exists(Path.Combine(folder, inside)), Is.False);
                Assert.That(File.Exists(other), Is.True, "another build beside it stays");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void Discard_FileInUse_SaysItIsStillThere()
        {
            var file = Path.Combine(Path.GetTempPath(), "BachAta-" + Guid.NewGuid().ToString("N") + ".apk");
            try
            {
                using (File.Open(file, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    LogAssert.Expect(LogType.Warning, new Regex("BuildSetup"));
                    Assert.That(BuildSetup.Discard(BuildTarget.Android, file), Is.False);
                }
            }
            finally
            {
                File.Delete(file);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Keeping_PutsTheFileBack(bool fails)
        {
            Assert.That(BuildSetup.ResolverFile, Does.Exist, "the file the Android build keeps");
            var file = Path.Combine(Path.GetTempPath(), "BachAta-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, "game");
                Func<string> build = () =>
                {
                    File.WriteAllText(file, "cheats");
                    return fails ? throw new InvalidOperationException() : File.ReadAllText(file);
                };

                if (fails)
                {
                    Assert.Throws<InvalidOperationException>(() => BuildSetup.Keeping(file, build));
                }
                else
                {
                    Assert.That(BuildSetup.Keeping(file, build), Is.EqualTo("cheats"));
                }

                Assert.That(File.ReadAllText(file), Is.EqualTo("game"));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void ChecksBuilds_LandApartFromPublicOnes()
        {
            Assert.That(BuildSetup.WebGLChecksOutput, Is.Not.EqualTo(BuildSetup.WebGLOutput));
            Assert.That(BuildSetup.WindowsChecksOutput, Is.Not.EqualTo(BuildSetup.WindowsOutput));
            Assert.That(BuildSetup.AndroidChecksOutput, Is.Not.EqualTo(BuildSetup.AndroidOutput));
            Assert.That(BuildSetup.AndroidChecksId, Is.Not.EqualTo(ProjectSetup.AndroidId), "it would replace the installed game");
        }
    }
}
