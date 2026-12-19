using LunarDeploy.Presentation.Audio;
using Shared.IntroVideo;

namespace LunarDeploy.Presentation.Loading
{
    /// <summary>
    /// The studio's logo, the one Balloon Party opens with, played once as the app opens over the loading screen while
    /// the game loads behind it (the package's <see cref="IntroVideo"/>), at the player's effects volume. Not when the
    /// game plays itself: the benchmark, the showcase, a bot. Built into the scene by StudioIntroSetup.
    /// </summary>
    public sealed class StudioIntro : IntroVideo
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
