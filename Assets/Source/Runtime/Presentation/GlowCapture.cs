using BachAta.Effects;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BachAta.Presentation
{
    /// <summary>
    /// Renders every sprite (not the grid, not the UI) into a small HDR texture with mipmaps and
    /// publishes it as <c>_GlowCaptureTex</c>, with the world rectangle it covers as
    /// <c>_GlowCaptureRect</c>. The grid shader samples it, so ships, bullets and sparks tint the
    /// lines around them; a blurrier mip is a wider glow. Cost: one tiny extra render per frame,
    /// whatever the bullet count.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GlowCapture : MonoBehaviour
    {
        private const int UiLayer = 5;

        private static readonly int TextureId = Shader.PropertyToID("_GlowCaptureTex");
        private static readonly int RectId = Shader.PropertyToID("_GlowCaptureRect");

        [Tooltip("Capture resolution is the camera's divided by this.")]
        [SerializeField, Range(2, 16)] private int downscale = 8;

        private Camera source;
        private Camera capture;
        private RenderTexture target;

        private void Awake()
        {
            source = GetComponent<Camera>();
            var child = new GameObject("GlowCapture");
            child.transform.SetParent(transform, false);
            capture = child.AddComponent<Camera>();
            capture.CopyFrom(source);
            capture.depth = source.depth - 1;
            capture.rect = new Rect(0f, 0f, 1f, 1f);
            capture.cullingMask = source.cullingMask & ~(1 << GridRenderSystem.Layer) & ~(1 << UiLayer);
            capture.clearFlags = CameraClearFlags.SolidColor;
            capture.backgroundColor = Color.clear;

            // Off until its texture exists, or URP renders into an uninitialized surface.
            capture.enabled = false;

            var data = capture.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
            data.antialiasing = AntialiasingMode.None;
        }

        // Follows the main camera's viewport (portrait rect, zoom); the transform follows as a child.
        private void LateUpdate()
        {
            EnsureTarget();
            capture.orthographicSize = source.orthographicSize;
            capture.aspect = source.aspect;
            Shader.SetGlobalVector(RectId, WorldRect(capture.transform.position, capture.orthographicSize, capture.aspect));

            // Sprites draw additively, so a missed clear would pile every frame on top of the last.
            var active = RenderTexture.active;
            RenderTexture.active = target;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = active;
        }

        private void OnDestroy()
        {
            if (target != null)
            {
                target.Release();
                Destroy(target);
            }
        }

        /// <summary>The world area an orthographic camera sees: (min x, min y, width, height).</summary>
        internal static Vector4 WorldRect(Vector3 position, float orthographicSize, float aspect)
        {
            var halfWidth = orthographicSize * aspect;
            return new Vector4(position.x - halfWidth, position.y - orthographicSize, halfWidth * 2f, orthographicSize * 2f);
        }

        private void EnsureTarget()
        {
            var width = Mathf.Max(8, source.pixelWidth / downscale);
            var height = Mathf.Max(8, source.pixelHeight / downscale);
            if (target != null && target.width == width && target.height == height)
            {
                return;
            }

            if (target != null)
            {
                target.Release();
                Destroy(target);
            }

            // HDR keeps additive sprites' brightness; WebGL devices without float targets fall back to 8-bit.
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            // A depth buffer too: URP's draw passes fail on a colour-only target ("fake surface").
            target = new RenderTexture(width, height, 16, format)
            {
                name = "GlowCapture",
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            capture.targetTexture = target;
            capture.enabled = true;
            Shader.SetGlobalTexture(TextureId, target);
        }
    }
}
