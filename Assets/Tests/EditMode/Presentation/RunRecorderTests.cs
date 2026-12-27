using System.Collections.Generic;
using System.Linq;
using BachAta.Bosses;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using NUnit.Framework;
using Shared.Leaderboards;
using UnityEngine;

namespace BachAta.Tests.Presentation
{
    internal class RunRecorderTests
    {
        // Its own key: tests never touch the player's real board.
        private const string Key = "RunRecorderTests";

        private readonly List<long> sent = new();
        private HighScores scores;
        private RunRecorder recorder;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteKey(Key);
            sent.Clear();
            scores = new HighScores(Key);
            recorder = new RunRecorder(scores, sent.Add);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(Key);
        }

        [TestCase(GamePhase.GameOver, 0)]
        [TestCase(GamePhase.Victory, 1)]
        public void TryRecord_CleanRun_IsSavedAndSent(GamePhase phase, int wins)
        {
            Assert.That(recorder.TryRecord(Round(phase, 900), out var rank), Is.True);

            Assert.That(rank, Is.EqualTo(0));
            Assert.That(new HighScores(Key).Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 900 }));
            Assert.That(new HighScores(Key).Wins, Is.EqualTo(wins));
            Assert.That(sent, Is.EqualTo(new[] { 900L }));
        }

        [TestCase(GamePhase.GameOver)]
        [TestCase(GamePhase.Victory)]
        public void TryRecord_AssistedRun_LeavesBoardWinsAndOnlineAlone(GamePhase phase)
        {
            var round = Round(phase, 900);
            round.Assisted = true;

            Assert.That(recorder.TryRecord(round, out var rank), Is.False);

            Assert.That(rank, Is.EqualTo(HighScores.NotRanked));
            Assert.That(PlayerPrefs.HasKey(Key), Is.False, "nothing is written at all");
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void TryRecord_AssistedRun_KeepsNoScoreForLater()
        {
            var service = new FakeLeaderboardService { SubmitSucceeds = false };
            var unsent = new MemoryUnsentScoreStore();
            var targets = new LeaderboardTargets(LeaderboardBoard.Live, "BR");
            using var submitter = new LeaderboardSubmitter(service, unsent, targets);
            recorder = new RunRecorder(scores, submitter.Submit);
            var assisted = Round(GamePhase.GameOver, 9000);
            assisted.Assisted = true;

            recorder.TryRecord(assisted, out _);

            Assert.That(service.Submitted, Is.Empty);
            Assert.That(unsent.Kept, Is.Empty);

            recorder.TryRecord(Round(GamePhase.GameOver, 400), out _);

            Assert.That(service.Submitted.Select(sending => sending.Score), Is.Not.Empty.And.All.EqualTo(400L));
        }

        [Test]
        public void TryRecord_AssistedAfterAVictory_KeepsTheEntryEarnedBefore()
        {
            recorder.TryRecord(Round(GamePhase.Victory, 500), out _);
            var later = Round(GamePhase.GameOver, 9000);
            later.Assisted = true;

            recorder.TryRecord(later, out _);

            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 500 }));
            Assert.That(scores.Wins, Is.EqualTo(1));
        }

        [Test]
        public void TryRecord_Practice_LeavesTheBoardAlone()
        {
            var round = Round(GamePhase.Victory, 900);
            round.Practice = BossGoal.Core;

            Assert.That(recorder.TryRecord(round, out _), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void TryRecord_ContinuedRun_TakesOneRow()
        {
            recorder.TryRecord(Round(GamePhase.Victory, 500), out _);
            recorder.TryRecord(Round(GamePhase.GameOver, 800), out _);

            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 800 }));
            Assert.That(scores.Entries[0].Victory, Is.True, "the run was won once");
        }

        [Test]
        public void BeginRun_AfterAVictory_TakesASecondRow()
        {
            recorder.TryRecord(Round(GamePhase.Victory, 500), out _);
            recorder.BeginRun();
            recorder.TryRecord(Round(GamePhase.GameOver, 800), out _);

            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 800, 500 }));
            Assert.That(scores.Entries[0].Victory, Is.False);
        }

        private static GameState Round(GamePhase phase, int score)
        {
            return new GameState { Phase = phase, Score = score, RoundsCleared = 3, Kills = 12, ElapsedSeconds = 90f };
        }
    }
}
