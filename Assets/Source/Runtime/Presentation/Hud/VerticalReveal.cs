using System;
using UnityEngine;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// Opens a UI element as a CRT screen powers on: first a thin horizontal line across its whole width, then that
    /// line growing to the element's full height; closing runs it back, collapsing to the line before it goes. It
    /// scales the height only, from the pivot, on unscaled time so it moves in the pause too, and a turn midway goes
    /// back from where it is. The layout keeps the element's full size throughout, so nothing around it moves. With a
    /// CanvasGroup given, the element takes presses only while open.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VerticalReveal : MonoBehaviour
    {
        [Tooltip("How long the element shows as the line before it grows.")]
        [SerializeField, Min(0f)] private float lineSeconds = 0.06f;
        [SerializeField, Min(0.01f)] private float growSeconds = 0.15f;
        [Tooltip("The line's thickness, in the canvas's units.")]
        [SerializeField, Min(0f)] private float lineThickness = 2f;
        [Tooltip("Optional: takes presses while open, none while closing or closed.")]
        [SerializeField] private CanvasGroup group;

        private float progress;
        private bool open;
        private bool closing;

        /// <summary>Raised when a close has run its course, the element at no height.</summary>
        internal event Action Closed;

        internal bool IsOpen => open;

        private float Seconds => lineSeconds + growSeconds;

        private void Awake()
        {
            Apply();
        }

        private void Update()
        {
            Advance(Time.unscaledDeltaTime);
        }

        internal void Show()
        {
            open = true;
            closing = false;
            SetPressable(true);
            enabled = true;
        }

        internal void Hide()
        {
            open = false;
            closing = true;
            SetPressable(false);
            enabled = true;
        }

        /// <summary>Moves the reveal on by <paramref name="deltaTime"/> seconds; Update calls it each frame while it moves.</summary>
        internal void Advance(float deltaTime)
        {
            var target = open ? 1f : 0f;
            progress = Mathf.MoveTowards(progress, target, deltaTime / Seconds);
            Apply();
            if (progress < target || progress > target)
            {
                return;
            }

            enabled = false;
            if (closing)
            {
                closing = false;
                Closed?.Invoke();
            }
        }

        /// <summary>
        /// The height at a point of the reveal, as a share of the full height: nothing at 0, the line's share
        /// (<paramref name="line"/>) through the first <paramref name="lineShare"/> of it, then growing from the line
        /// to 1 with a cubic ease-out, fast and settling; run backwards as it closes, it starts slow and snaps to the
        /// line.
        /// </summary>
        internal static float Height(float progress, float line, float lineShare)
        {
            if (progress <= 0f)
            {
                return 0f;
            }

            if (progress <= lineShare)
            {
                return line;
            }

            var grown = Mathf.Clamp01((progress - lineShare) / (1f - lineShare));
            var left = 1f - grown;
            return Mathf.Lerp(line, 1f, 1f - left * left * left);
        }

        private void Apply()
        {
            // No height yet (laid out on a later frame): no line either, rather than the whole element at once.
            var height = ((RectTransform)transform).rect.height;
            var line = height > 0f ? Mathf.Min(1f, lineThickness / height) : 0f;
            var scale = transform.localScale;
            scale.y = Height(progress, line, lineSeconds / Seconds);
            transform.localScale = scale;
        }

        private void SetPressable(bool pressable)
        {
            if (group != null)
            {
                group.interactable = pressable;
                group.blocksRaycasts = pressable;
            }
        }
    }
}
