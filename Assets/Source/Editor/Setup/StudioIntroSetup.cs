using BachAta.Presentation.Loading;
using Shared.IntroVideo.Editor;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BachAta.Editor.Setup
{
    /// <summary>
    /// Builds the studio's logo (<see cref="StudioIntro"/>) into the Game scene with the package's
    /// <see cref="IntroVideoBuilder"/>, replacing any built before: over everything, the loading screen included,
    /// on the video's black. The scene holds no clip: the studio package bakes the video and adds it to player builds.
    /// </summary>
    internal static class StudioIntroSetup
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";

        [CliCommand("bachata_build_studio_intro", "Build the studio logo intro into the Game scene, replacing any built before, and save the scene.")]
        public static object BuildCommand()
        {
            return Build() ? "built" : "failed: see the Console";
        }

        [MenuItem("Tools/Bach-ata/Build Studio Intro")]
        internal static bool Build()
        {
            var layout = IntroVideoLayout.Default;
            layout.Name = "StudioIntro";
            // Over the loading screen's canvas (100) and the HUD's.
            layout.SortingOrder = 5000;
            layout.Background = Color.black;
            layout.Aspect = 16f / 9f;

            // BuildInto needs a clip, so the scene is opened and saved here.
            var scene = SceneManager.GetSceneByPath(ScenePath);
            var openedHere = !scene.isLoaded;
            if (openedHere)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            }

            try
            {
                IntroVideoBuilder.Build<StudioIntro>(scene, null, layout);
                EditorSceneManager.MarkSceneDirty(scene);
                return EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (openedHere)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
    }
}
