using System.Collections.Generic;
using BachAta.Bosses;
using BachAta.Presentation.Hud;
using BachAta.Tests.Localization;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using NUnit.Framework;

namespace BachAta.Tests.Presentation
{
    internal class HudModelTests
    {
        private HudModel model;
        private List<string> changes;

        [SetUp]
        public void SetUp()
        {
            model = new HudModel(ShippedLanguages.English()) { LowHealthFraction = 0.34f };
            changes = new List<string>();
            model.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        }

        [Test]
        public void Apply_FirstSnapshot_NotifiesEveryProperty()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 3));

            Assert.That(changes, Is.EquivalentTo(new[]
            {
                nameof(HudModel.ScoreText),
                nameof(HudModel.BestText),
                nameof(HudModel.Lives),
                nameof(HudModel.RoundText),
                nameof(HudModel.ObjectiveText),
                nameof(HudModel.HealthFraction),
                nameof(HudModel.IsHealthLow),
                nameof(HudModel.ResultTitle),
                nameof(HudModel.ResultDetail),
                nameof(HudModel.Phase),
            }));
        }

        [Test]
        public void Apply_SameSnapshotTwice_NotifiesNothingTheSecondTime()
        {
            model.Apply(Snapshot(score: 1200, lives: 3, health: 3));
            changes.Clear();

            model.Apply(Snapshot(score: 1200, lives: 3, health: 3));

            Assert.That(changes, Is.Empty);
        }

        [Test]
        public void Apply_OnlyScoreChanges_NotifiesOnlyScoreText()
        {
            model.SetHighScores(new[] { new HighScoreEntry(50000, 5, true) }, HighScores.NotRanked);
            model.Apply(Snapshot(score: 0, lives: 3, health: 3));
            changes.Clear();

            model.Apply(Snapshot(score: 12500, lives: 3, health: 3));

            Assert.That(changes, Is.EqualTo(new[] { nameof(HudModel.ScoreText) }));
            Assert.That(model.ScoreText, Is.EqualTo("12,500"));
        }

        [Test]
        public void Apply_HealthAtThreshold_IsHealthLow()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 1));

            Assert.That(model.IsHealthLow, Is.True);
            Assert.That(model.HealthFraction, Is.EqualTo(1f / 3f).Within(1e-5f));
        }

        // Zero health is the respawn frame, not a warning state; the bar is simply empty.
        [Test]
        public void Apply_ZeroHealth_EmptyBarButNotBlinking()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 0));

            Assert.That(model.HealthFraction, Is.EqualTo(0f));
            Assert.That(model.IsHealthLow, Is.False);
        }

        [Test]
        public void Apply_HealthDropsBelowThreshold_NotifiesLowOnceThenNotAgain()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 3));
            changes.Clear();

            model.Apply(Snapshot(score: 0, lives: 3, health: 1));
            model.Apply(Snapshot(score: 0, lives: 3, health: 1));

            Assert.That(changes.FindAll(name => name == nameof(HudModel.IsHealthLow)), Has.Count.EqualTo(1));
        }

        [Test]
        public void Apply_Victory_BuildsResultFromFinalStats()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 3));

            model.Apply(Snapshot(score: 25400, lives: 2, health: 3, rounds: 5, kills: 61, seconds: 125.7f, phase: GamePhase.Victory));

            Assert.That(model.Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(model.ResultTitle, Is.EqualTo("VICTORY"));
            Assert.That(model.ResultDetail, Is.EqualTo("SCORE 25,400   TIME 2:05\nKILLS 61   ROUNDS 5"));
        }

        [Test]
        public void Apply_BackToPlayingAfterGameOver_ClearsResult()
        {
            model.Apply(Snapshot(score: 900, lives: 0, health: 0, phase: GamePhase.GameOver));
            Assume.That(model.ResultTitle, Is.EqualTo("GAME OVER"));

            model.Apply(Snapshot(score: 0, lives: 3, health: 3));

            Assert.That(model.Phase, Is.EqualTo(GamePhase.Playing));
            Assert.That(model.ResultTitle, Is.Empty);
            Assert.That(model.ResultDetail, Is.Empty);
        }

        // Ready is the loaded-but-not-started phase: no result dialog, same as Playing.
        [Test]
        public void Apply_ReadyPhase_ShowsNoResult()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 3, phase: GamePhase.Ready));

            Assert.That(model.Phase.IsRoundOver(), Is.False);
            Assert.That(model.ResultTitle, Is.Empty);
            Assert.That(model.ResultDetail, Is.Empty);
        }

        [Test]
        public void Apply_ObjectiveTextSameContent_DoesNotNotify()
        {
            model.Apply(Snapshot(score: 0, lives: 3, health: 3, objective: "ROUNDS 1/5"));
            changes.Clear();

            model.Apply(Snapshot(score: 0, lives: 3, health: 3, objective: "ROUNDS 1/5"));

            Assert.That(changes, Is.Empty);
        }

        [Test]
        public void Apply_ScorePassesSavedBest_BestFollowsScore()
        {
            model.SetHighScores(new[] { new HighScoreEntry(1000, 2, false) }, HighScores.NotRanked);
            model.Apply(Snapshot(score: 400, lives: 3, health: 3));
            Assume.That(model.BestText, Is.EqualTo("HI 1,000"));

            model.Apply(Snapshot(score: 1500, lives: 3, health: 3));

            Assert.That(model.BestText, Is.EqualTo("HI 1,500"));
        }

        [Test]
        public void PracticeShowsItsScoreWithoutClaimingARecordOrHighlightingThePreviousRun()
        {
            model.SetHighScores(new[] { new HighScoreEntry(1000, 2, false) }, 0);
            var state = new GameState { Practice = BossGoal.Core, Score = 2400, Phase = GamePhase.Victory };
            model.Apply(new HudSnapshot(state, 3, 3, ""));
            Assert.That(model.ScoreText, Is.EqualTo("2,400"));
            Assert.That(model.BestText, Is.EqualTo("HI 1,000"));
            Assert.That(model.NewHighScoreRank, Is.EqualTo(HighScores.NotRanked));

            state.Practice = BossGoal.None;
            state.Phase = GamePhase.Ready;
            model.Apply(new HudSnapshot(state, 3, 3, ""));
            Assert.That(model.BestText, Is.EqualTo("HI 1,000"));
        }

        [TestCase(GamePhase.GameOver)]
        [TestCase(GamePhase.Victory)]
        public void Apply_RoundEnds_ReportsEndOnlyOnce(GamePhase end)
        {
            Assert.That(model.Apply(Snapshot(score: 100, lives: 3, health: 3)), Is.False);

            Assert.That(model.Apply(Snapshot(score: 300, lives: 1, health: 3, phase: end)), Is.True);
            Assert.That(model.Apply(Snapshot(score: 300, lives: 1, health: 2, phase: end)), Is.False);
        }

        // The subscene bakes Ready, so this only happens if a HUD binds to a finished round;
        // that round has not been recorded yet, so it reports once.
        [Test]
        public void Apply_FirstSnapshotAlreadyRoundOver_ReportsEndOnce()
        {
            Assert.That(model.Apply(Snapshot(score: 300, lives: 0, health: 0, phase: GamePhase.GameOver)), Is.True);
            Assert.That(model.Apply(Snapshot(score: 300, lives: 0, health: 0, phase: GamePhase.GameOver)), Is.False);
        }

        [Test]
        public void Apply_PlayAgainThenEndAgain_ReportsSecondEnd()
        {
            model.Apply(Snapshot(score: 300, lives: 0, health: 0, phase: GamePhase.GameOver));
            model.Apply(Snapshot(score: 0, lives: 3, health: 3));

            Assert.That(model.Apply(Snapshot(score: 800, lives: 0, health: 0, phase: GamePhase.GameOver)), Is.True);
        }

        [Test]
        public void SetHighScores_FormatsRowsAndMarksNewRank()
        {
            model.SetHighScores(new[]
            {
                new HighScoreEntry(25400, 5, true),
                new HighScoreEntry(9100, 2, false),
            }, 1);

            Assert.That(changes, Does.Contain(nameof(HudModel.HighScoreRows)));
            Assert.That(model.NewHighScoreRank, Is.EqualTo(1));
            Assert.That(model.HighScoreRows[0].Rank, Is.EqualTo("1"));
            Assert.That(model.HighScoreRows[0].Score, Is.EqualTo("25,400"));
            Assert.That(model.HighScoreRows[0].Detail, Is.EqualTo("VICTORY"));
            Assert.That(model.HighScoreRows[1].Detail, Is.EqualTo("ROUNDS 2"));
            Assert.That(model.BestText, Is.EqualTo("HI 25,400"));
        }

        [Test]
        public void SetHighScores_MoreLineHasKillsTimeAndDate_LeavingOutWhatAnOldEntryLacks()
        {
            model.SetHighScores(new[]
            {
                new HighScoreEntry(25400, 5, true, 1234, 754, "2026-12-13"),
                new HighScoreEntry(9100, 2, false),
            }, HighScores.NotRanked);

            Assert.That(model.HighScoreRows[0].More, Is.EqualTo("KILLS 1,234  TIME 12:34  2026-12-13"));
            Assert.That(model.HighScoreRows[1].More, Is.Empty);
        }

        private static HudSnapshot Snapshot(int score, int lives, int health, int rounds = 0, int kills = 0,
            float seconds = 0f, GamePhase phase = GamePhase.Playing, string objective = "")
        {
            var state = new GameState
            {
                Phase = phase,
                Score = score,
                Lives = lives,
                Kills = kills,
                RoundsCleared = rounds,
                ElapsedSeconds = seconds,
            };
            return new HudSnapshot(state, health, 3, objective);
        }

        [Test]
        public void Apply_BankedHealRestoresALife_AnnouncesWhichSlot()
        {
            model.Apply(Snapshot(score: 0, lives: 1, health: 3));
            changes.Clear();

            model.Apply(Snapshot(score: 0, lives: 2, health: 3));

            Assert.That(changes, Does.Contain(nameof(HudModel.RestoredLife)));
            Assert.That(model.RestoredLife, Is.EqualTo(1));
        }

        [Test]
        public void Apply_PlayAgain_DoesNotAnnounceARestoredLife()
        {
            model.Apply(Snapshot(score: 900, lives: 0, health: 0, phase: GamePhase.GameOver));
            changes.Clear();

            model.Apply(Snapshot(score: 0, lives: 3, health: 3));

            Assert.That(changes, Does.Not.Contain(nameof(HudModel.RestoredLife)));
        }
    }
}
