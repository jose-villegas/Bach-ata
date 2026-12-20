using UnityEngine;

namespace BachAta.Presentation
{
    /// <summary>
    /// Keeps the camera at a fixed portrait aspect (1942-style 9:16) on any window shape,
    /// pillarboxing wide screens and letterboxing tall ones.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public class PortraitViewport : MonoBehaviour
    {
        [SerializeField] private float targetAspect = 9f / 16f;

        [Tooltip("Clears the bars around the portrait view; off when the view fills the window.")]
        [SerializeField] private Camera backdrop;

        private Camera targetCamera;
        private Vector2Int lastScreenSize;

        private void OnEnable()
        {
            targetCamera = GetComponent<Camera>();
            lastScreenSize = Vector2Int.zero;
        }

        private void Update()
        {
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize == lastScreenSize || screenSize.y == 0)
            {
                return;
            }

            lastScreenSize = screenSize;
            var rect = ViewportFor((float)screenSize.x / screenSize.y, targetAspect);
            targetCamera.rect = rect;
            // Play mode only: toggling it in the editor would mark the scene modified.
            if (backdrop != null && Application.isPlaying)
            {
                // A full-screen view hides the backdrop entirely: skip its whole HDR frame.
                backdrop.enabled = rect.width * screenSize.x < screenSize.x - 0.5f || rect.height * screenSize.y < screenSize.y - 0.5f;
            }
        }

        internal static Rect ViewportFor(float screenAspect, float targetAspect)
        {
            if (screenAspect > targetAspect)
            {
                var width = targetAspect / screenAspect;
                return new Rect((1f - width) * 0.5f, 0f, width, 1f);
            }

            var height = screenAspect / targetAspect;
            return new Rect(0f, (1f - height) * 0.5f, 1f, height);
        }
    }
}
