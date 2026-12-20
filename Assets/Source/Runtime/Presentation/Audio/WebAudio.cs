#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace BachAta.Presentation.Audio
{
    /// <summary>
    /// The browser's audio lock (WebAudioUnlock.jslib). Everywhere but a WebGL player,
    /// <see cref="Install"/> does nothing.
    /// </summary>
    internal static class WebAudio
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        /// <summary>Resumes audio on the next tap, click or key press: the events browsers accept as a user activation.</summary>
        internal static void Install()
        {
            WebAudioUnlock_Install();
        }

        [DllImport("__Internal")]
        private static extern void WebAudioUnlock_Install();
#else
        internal static void Install()
        {
        }
#endif
    }
}
