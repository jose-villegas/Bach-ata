using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// Idempotent project configuration, kept in code instead of hand-edited ProjectSettings YAML
    /// so it is reviewable and reproducible: <c>unity run --command lunardeploy_project_setup</c>
    /// </summary>
    internal static class ProjectSetup
    {
        private const string RendererDataPath = "Assets/Settings/Rendering/UniversalRenderer.asset";
        private const string PipelineAssetPath = "Assets/Settings/Rendering/UniversalRP.asset";

        // The title the window, the web page and the Pages repo show.
        internal const string PublicName = "Lunar Deploy";
        private const string PackageName = "LunarDeploy";
        internal const string AndroidId = "com.DefaultCompany.LunarDeploy";

        private const int PortraitWidth = 540;
        private const int PortraitHeight = 960;
        private const string WebTemplate = "PROJECT:Portrait";

        // PlayerSettings.activeInputHandler: 0 = Input Manager, 1 = Input System, 2 = both.
        private const int InputSystemOnly = 1;

        [CliCommand("lunardeploy_project_setup",
            "Apply project settings: Input System only, URP on Forward, 9:16 portrait window and web template, Gzip web build, portrait 64-bit Android. Idempotent. Not undoable via Ctrl+Z.")]
        public static object RunCommand()
        {
            Run();
            return new
            {
                inputHandler = "InputSystem",
                renderPipeline = PipelineAssetPath,
                resolution = $"{PortraitWidth}x{PortraitHeight}",
                webTemplate = WebTemplate,
            };
        }

        [MenuItem("Tools/Lunar Deploy/Run Project Setup")]
        internal static void Run()
        {
            ConfigureInput();
            ConfigureRenderPipeline();
            ConfigurePlayer();
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectSetup] Done");
        }

        // No public API exists for this setting; this is the same property the
        // Player Settings inspector writes.
        private static void ConfigureInput()
        {
            var playerSettings = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
            var serialized = new SerializedObject(playerSettings);
            var handler = serialized.FindProperty("activeInputHandler");
            if (handler == null)
            {
                Debug.LogError("[ProjectSetup] PlayerSettings.activeInputHandler not found");
                return;
            }

            handler.intValue = InputSystemOnly;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Sprites are unlit instanced quads drawn by InstancedSpriteRenderSystem, so plain Forward
        // is enough, and it is the path every WebGL 2 device supports.
        private static void ConfigureRenderPipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererDataPath);
            rendererData.renderingMode = RenderingMode.Forward;
            EditorUtility.SetDirty(rendererData);

            // Flat unlit quads gain nothing from MSAA.
            pipeline.msaaSampleCount = 1;
            EditorUtility.SetDirty(pipeline);

            // Quality levels carry no pipeline override, so the default applies to all of them.
            GraphicsSettings.defaultRenderPipeline = pipeline;
        }

        // 9:16 portrait everywhere: a fixed desktop window, and a web template that keeps the
        // canvas at that aspect. PortraitViewport handles any other window shape.
        private static void ConfigurePlayer()
        {
            // A 2D project: textures import as sprites and the Scene view opens in 2D.
            EditorSettings.defaultBehaviorMode = EditorBehaviorMode.Mode2D;

            PlayerSettings.productName = PublicName;
            PlayerSettings.WSA.packageName = PackageName;
            PlayerSettings.WSA.applicationDescription = PublicName;

            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = PortraitWidth;
            PlayerSettings.defaultScreenHeight = PortraitHeight;
            PlayerSettings.resizableWindow = false;

            PlayerSettings.defaultWebScreenWidth = PortraitWidth;
            PlayerSettings.defaultWebScreenHeight = PortraitHeight;
            PlayerSettings.WebGL.template = WebTemplate;

            // GitHub Pages can't send Content-Encoding headers for Unity's pre-compressed files;
            // the fallback lets the loader decompress Gzip in JavaScript instead.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            // Android: held upright like the web page, 64-bit only (Google Play requires it, and
            // IL2CPP is the only backend that builds it), Android 8 and later.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        }
    }
}
