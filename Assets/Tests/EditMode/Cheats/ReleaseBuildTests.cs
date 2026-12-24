using System.Linq;
using BachAta.Editor.Setup;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;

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
        public void ChecksBuilds_LandApartFromPublicOnes()
        {
            Assert.That(BuildSetup.WebGLChecksOutput, Is.Not.EqualTo(BuildSetup.WebGLOutput));
            Assert.That(BuildSetup.WindowsChecksOutput, Is.Not.EqualTo(BuildSetup.WindowsOutput));
            Assert.That(BuildSetup.AndroidChecksOutput, Is.Not.EqualTo(BuildSetup.AndroidOutput));
        }
    }
}
