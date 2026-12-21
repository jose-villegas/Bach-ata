using System.Collections.Generic;
using BachAta.Effects;
using BachAta.Presentation.Audio;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Collections;

namespace BachAta.Tests.Presentation
{
    internal class CueRulesTests
    {
        private readonly List<SoundCue> cues = new();

        [SetUp]
        public void SetUp()
        {
            cues.Clear();
        }

        [Test]
        public void Changes_HealthDropsInPlay_IsAHit()
        {
            CueRules.Changes(Playing(lives: 3, health: 3), Playing(lives: 3, health: 2), cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.Hit }));
        }

        // The fatal hit and the respawn land in one step (lives down, health refilled): one boom, no hit.
        [Test]
        public void Changes_LifeLost_IsOnlyTheBoom()
        {
            CueRules.Changes(Playing(lives: 3, health: 1), Playing(lives: 2, health: 3), cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.LifeLost }));
        }

        [Test]
        public void Changes_LastLifeLost_BoomsAndPlaysGameOver()
        {
            var after = Playing(lives: 0, health: 0);
            after.Phase = GamePhase.GameOver;

            CueRules.Changes(Playing(lives: 1, health: 1), after, cues);

            Assert.That(cues, Is.EquivalentTo(new[] { SoundCue.GameOver, SoundCue.LifeLost }));
        }

        [Test]
        public void Changes_Victory_PlaysTheFanfare()
        {
            var after = Playing(lives: 3, health: 3);
            after.Phase = GamePhase.Victory;

            CueRules.Changes(Playing(lives: 3, health: 3), after, cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.Victory }));
        }

        // Play again refills everything from a finished round: that must be silent.
        [Test]
        public void Changes_Restart_IsSilent()
        {
            var before = Playing(lives: 0, health: 0);
            before.Phase = GamePhase.GameOver;

            CueRules.Changes(before, Playing(lives: 3, health: 3), cues);

            Assert.That(cues, Is.Empty);
        }

        [TestCase(PopupKind.Score, SoundCue.Kill)]
        [TestCase(PopupKind.MinionScore, SoundCue.MinionPop)]
        [TestCase(PopupKind.Heal, SoundCue.Heal)]
        [TestCase(PopupKind.PowerUp, SoundCue.PowerUp)]
        [TestCase(PopupKind.MaxPower, SoundCue.PowerUp)]
        public void ForPopup_EachKind_HasItsSound(PopupKind kind, SoundCue expected)
        {
            Assert.That(CueRules.ForPopup(kind), Is.EqualTo(expected));
        }

        [Test]
        public void NewCues_OnlyAfterTheLastSequence_AndAdvancesIt()
        {
            using var popups = Popups((1, PopupKind.Score), (2, PopupKind.Heal), (3, PopupKind.PowerUp));
            var last = 1;
            var kills = default(CueRules.Throttle);

            CueRules.NewCues(popups, ref last, ref kills, 0.04f, cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.Heal, SoundCue.PowerUp }));
            Assert.That(last, Is.EqualTo(3));
        }

        // A wave dying at once: one crunch, but the heal between the kills still plays.
        [Test]
        public void NewCues_KillsWithinTheInterval_PlayOnceOthersStillPlay()
        {
            using var popups = Popups((1, PopupKind.Score), (2, PopupKind.Score), (3, PopupKind.Heal), (4, PopupKind.Score));
            var last = 0;
            var kills = default(CueRules.Throttle);

            CueRules.NewCues(popups, ref last, ref kills, 0.04f, cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.Kill, SoundCue.Heal }));
        }

        [Test]
        public void Throttle_PlaysOncePerInterval_AndAgainAfterIt()
        {
            var throttle = default(CueRules.Throttle);

            Assert.That(throttle.TryPlay(0.12f), Is.True, "first plays at once");
            throttle.Tick(0.05f);
            Assert.That(throttle.TryPlay(0.12f), Is.False, "inside the interval");
            throttle.Tick(0.08f);
            Assert.That(throttle.TryPlay(0.12f), Is.True, "after it");
        }

        private static NativeArray<ScorePopup> Popups(params (int sequence, PopupKind kind)[] entries)
        {
            var popups = new NativeArray<ScorePopup>(entries.Length, Allocator.Temp);
            for (var i = 0; i < entries.Length; i++)
            {
                popups[i] = new ScorePopup { Sequence = entries[i].sequence, Kind = entries[i].kind };
            }

            return popups;
        }

        [Test]
        public void Changes_ShieldLosesPoints_IsAMuffledHit_NotAShipHit()
        {
            var before = Playing(lives: 3, health: 3);
            before.ShieldPoints = 40;
            var after = before;
            after.ShieldPoints = 39;

            CueRules.Changes(before, after, cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.ShieldHit }));
        }

        [Test]
        public void Changes_ShieldRunsDry_IsTheBreak()
        {
            var before = Playing(lives: 3, health: 3);
            before.ShieldPoints = 5;
            var after = before;
            after.ShieldPoints = 0;

            CueRules.Changes(before, after, cues);

            Assert.That(cues, Is.EqualTo(new[] { SoundCue.ShieldBreak }));
        }

        [Test]
        public void Changes_ShieldPickedUp_OrEmptiedByARestart_IsSilent()
        {
            var before = Playing(lives: 3, health: 3);
            var after = before;
            after.ShieldPoints = 20;
            CueRules.Changes(before, after, cues);

            var over = after;
            over.Phase = GamePhase.GameOver;
            var restarted = Playing(lives: 3, health: 3);
            CueRules.Changes(over, restarted, cues);

            Assert.That(cues, Is.Empty);
        }

        private static CueRules.Snapshot Playing(int lives, int health)
        {
            return new CueRules.Snapshot { Phase = GamePhase.Playing, Lives = lives, Health = health };
        }

        [Test]
        public void NewCount_Rises_PlaysOncePerInterval()
        {
            var last = 0;
            var throttle = new CueRules.Throttle();

            Assert.That(CueRules.NewCount(3, ref last, ref throttle, 0.06f), Is.True);
            Assert.That(CueRules.NewCount(5, ref last, ref throttle, 0.06f), Is.False, "still inside the interval");
            throttle.Tick(0.1f);
            Assert.That(CueRules.NewCount(6, ref last, ref throttle, 0.06f), Is.True);
        }

        [Test]
        public void NewCount_NoRiseOrARestart_StaysQuiet()
        {
            var last = 9;
            var throttle = new CueRules.Throttle();

            Assert.That(CueRules.NewCount(9, ref last, ref throttle, 0.06f), Is.False);
            Assert.That(CueRules.NewCount(0, ref last, ref throttle, 0.06f), Is.False, "a restart resets the count");
            Assert.That(last, Is.EqualTo(0));
        }

        [Test]
        public void DopplerPitch_FallsAsTheRingGoesOut()
        {
            Assert.That(CueRules.DopplerPitch(0f, 0.7f), Is.EqualTo(1f));
            Assert.That(CueRules.DopplerPitch(0.5f, 0.7f), Is.EqualTo(0.85f).Within(1e-5f));
            Assert.That(CueRules.DopplerPitch(1f, 0.7f), Is.EqualTo(0.7f).Within(1e-5f));
        }

        [Test]
        public void Firing_SoundsOnlyWhenTheShipIsThePlayers()
        {
            Assert.That(CueRules.Firing(true, true, false), Is.True);
            Assert.That(CueRules.Firing(true, true, true), Is.False, "the touch that pressed START, the ship flying home");
            Assert.That(CueRules.Firing(false, true, false), Is.False, "behind the menu");
            Assert.That(CueRules.Firing(true, false, false), Is.False);
        }
    }
}
