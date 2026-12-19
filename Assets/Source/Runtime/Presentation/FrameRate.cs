using UnityEngine;

namespace LunarDeploy.Presentation
{
    /// <summary>
    /// On phones and tablets the game runs at the screen's refresh rate, up to 120: Android and iOS
    /// otherwise hold every app to 30 frames a second. Browsers and desktops pace themselves.
    /// </summary>
    internal static class FrameRate
    {
        private const int Fastest = 120;
        private const int Slowest = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer)
            {
                return;
            }

            var refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            Application.targetFrameRate = Mathf.Clamp(refresh, Slowest, Fastest);
        }
    }
}
