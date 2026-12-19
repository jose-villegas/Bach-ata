using LunarDeploy.Presentation.Loading;
using Shared.IntroVideo.Editor;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// Builds the studio's logo (<see cref="StudioIntro"/>) into the Game scene with the package's
    /// <see cref="IntroVideoBuilder"/>, replacing any built before: over everything, the loading screen included,
    /// on the video's black. The clip is Balloon Party's, the two games' shared opening.
    /// </summary>
    internal static class StudioIntroSetup
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";
        private const string ClipPath = "Assets/Art/StudioLogo/StudioLogo.mp4";

        [CliCommand("lunardeploy_build_studio_intro", "Build the studio logo intro into the Game scene, replacing any built before, and save the scene.")]
        public static object BuildCommand()
        {
            return Build() ? "built" : "failed: see the Console";
        }

        [MenuItem("Tools/Lunar Deploy/Build Studio Intro")]
        internal static bool Build()
        {
            var layout = IntroVideoLayout.Default;
            layout.Name = "StudioIntro";
            // Over the loading screen's canvas (100) and the HUD's.
            layout.SortingOrder = 5000;
            layout.Background = Color.black;
            return IntroVideoBuilder.BuildInto<StudioIntro>(ScenePath, AssetDatabase.LoadAssetAtPath<VideoClip>(ClipPath), layout);
        }
    }
}
