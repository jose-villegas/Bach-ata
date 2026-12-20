using BachAta.Presentation.Audio;
using Shared.Baiyuandian;

namespace BachAta.Presentation.Loading
{
    /// <summary>
    /// The studio's logo, played once as the app opens over the loading screen while the game loads behind it (the
    /// package's <see cref="BaiyuandianIntro"/>, which bakes the video and adds it to each player build), at the player's
    /// effects volume. Not when the game plays itself: the benchmark, the showcase, a bot. Built into the scene by
    /// StudioIntroSetup.
    /// </summary>
    public sealed class StudioIntro : BaiyuandianIntro
    {
        protected override void Start()
        {
            Sound.volume = SoundCues.SavedEffectsVolume;
            base.Start();
        }

        protected override bool ShouldPlay()
        {
            var unattended = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-benchmark") >= 0
                || Showcase.ShowcaseDirector.IsRequested || Showcase.WormShotDirector.IsRequested || Bots.BotLaunch.IsRequested;
            return !unattended;
        }
    }
}
