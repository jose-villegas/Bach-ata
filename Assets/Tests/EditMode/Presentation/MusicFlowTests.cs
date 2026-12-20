using BachAta.Presentation.Audio;
using NUnit.Framework;

namespace BachAta.Tests.Presentation
{
    internal class MusicFlowTests
    {
        private static readonly MusicFlow.Tuning Tuning = MusicFlow.Tuning.Default;

        [Test]
        public void Kills_RaiseFlow_AndTheMusicSwellsAndSpeedsUp()
        {
            var quiet = Settled(MusicFlow.Start());
            var state = MusicFlow.Start();
            for (var i = 0; i < 20; i++)
            {
                MusicFlow.OnCue(ref state, SoundCue.Kill, Tuning);
            }

            state = Settled(state);

            Assert.That(MusicFlow.Volume(state, Tuning), Is.GreaterThan(MusicFlow.Volume(quiet, Tuning)));
            Assert.That(MusicFlow.Pitch(state, Tuning), Is.GreaterThan(1f));
        }

        [Test]
        public void Hit_KnocksFlowDown_AndDipsThePitchUntilItRecovers()
        {
            var state = MusicFlow.Start();
            state.Flow = 0.5f;

            MusicFlow.OnCue(ref state, SoundCue.Hit, Tuning);

            Assert.That(state.Flow, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(MusicFlow.Pitch(state, Tuning), Is.LessThan(1f));
            state = Settled(state);
            Assert.That(state.Dip, Is.EqualTo(0f));
        }

        [Test]
        public void LifeLost_KeepsOnlyAFraction()
        {
            var state = MusicFlow.Start();
            state.Flow = 0.8f;

            MusicFlow.OnCue(ref state, SoundCue.LifeLost, Tuning);

            Assert.That(state.Flow, Is.EqualTo(0.8f * Tuning.LifeLostKeep).Within(1e-5f));
        }

        [Test]
        public void Idle_DrainsToTheWeaponFloor_NotBelow()
        {
            var state = MusicFlow.Start();
            state.Flow = 1f;

            for (var i = 0; i < 6000; i++)
            {
                MusicFlow.Tick(ref state, 1f, 1f / 60f, Tuning);
            }

            Assert.That(state.Flow, Is.EqualTo(Tuning.WeaponFloor).Within(1e-4f));
        }

        [Test]
        public void GameOver_WindsTheTrackDownToSilence()
        {
            var state = MusicFlow.Start();

            MusicFlow.OnCue(ref state, SoundCue.GameOver, Tuning);
            state = Settled(state);

            Assert.That(state.Stop, Is.EqualTo(1f));
            Assert.That(MusicFlow.Volume(state, Tuning), Is.EqualTo(0f));
            Assert.That(MusicFlow.Pitch(state, Tuning), Is.LessThan(0.5f));
        }

        [Test]
        public void Start_FadesIn()
        {
            var state = MusicFlow.Start();

            Assert.That(MusicFlow.Volume(state, Tuning), Is.EqualTo(0f));
            state = Settled(state);
            Assert.That(MusicFlow.Volume(state, Tuning), Is.EqualTo(Tuning.MinVolume).Within(1e-3f));
        }

        [Test]
        public void FlangeMix_FullWhileTheRingCrosses_FadesAtTheEnd_ZeroWithoutAWave()
        {
            var flanger = MusicFlow.Flanger.Default;

            Assert.That(MusicFlow.FlangeMix(0f, flanger), Is.EqualTo(flanger.Mix));
            Assert.That(MusicFlow.FlangeMix(0.5f, flanger), Is.EqualTo(flanger.Mix), "full until FadeFrom");
            Assert.That(MusicFlow.FlangeMix(0.9f, flanger), Is.LessThan(flanger.Mix).And.GreaterThan(0f));
            Assert.That(MusicFlow.FlangeMix(1f, flanger), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(MusicFlow.FlangeMix(MusicFlow.WaveProgress(false, 0f, 24f), flanger), Is.EqualTo(0f));
        }

        [Test]
        public void FlangeDelay_SweepsFromMinToMaxWithTheRing()
        {
            var flanger = MusicFlow.Flanger.Default;

            Assert.That(MusicFlow.FlangeDelay(0f, flanger), Is.EqualTo(flanger.MinDelaySeconds).Within(1e-7f));
            Assert.That(MusicFlow.FlangeDelay(1f, flanger), Is.EqualTo(flanger.MaxDelaySeconds).Within(1e-6f));
        }

        [Test]
        public void FlangeDelay_RipplesAsItSweeps_ThenSettles()
        {
            var flanger = MusicFlow.Flanger.Default;
            var smooth = flanger;
            smooth.RippleDepth = 0f;

            // Somewhere early the delay swings back: a ring passing, not a steady glide.
            var swingsBack = false;
            for (var i = 1; i < 100; i++)
            {
                swingsBack |= MusicFlow.FlangeDelay(i / 100f, flanger) < MusicFlow.FlangeDelay((i - 1) / 100f, flanger);
            }

            Assert.That(swingsBack, Is.True);
            Assert.That(MusicFlow.FlangeDelay(0.99f, flanger), Is.EqualTo(MusicFlow.FlangeDelay(0.99f, smooth)).Within(0.0005f), "the swells die out by the edge");
            Assert.That(MusicFlow.FlangeDelay(0.1f, flanger), Is.GreaterThanOrEqualTo(flanger.MinDelaySeconds));
        }

        [Test]
        public void FlangeRate_FallingFurtherBehind_PlaysSlower()
        {
            // 1 ms further behind over 0.1 s: 1% slower.
            Assert.That(MusicFlow.FlangeRate(0.002f, 0.003f, 0.1f), Is.EqualTo(0.99f).Within(1e-5f));
            Assert.That(MusicFlow.FlangeRate(0.002f, 0.002f, 0.1f), Is.EqualTo(1f));
        }

        // Ten seconds with nothing new: fades, dips and the heard flow all catch up.
        private static MusicFlow.State Settled(MusicFlow.State state)
        {
            for (var i = 0; i < 600; i++)
            {
                MusicFlow.Tick(ref state, 0f, 1f / 60f, Tuning);
            }

            return state;
        }
    }
}
