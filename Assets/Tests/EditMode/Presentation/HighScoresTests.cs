using System.Linq;
using LunarDeploy.Presentation.Scores;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LunarDeploy.Tests.Presentation
{
    internal class HighScoresTests
    {
        // Its own key: tests never touch the player's real board.
        private const string Key = "HighScoresTests";

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteKey(Key);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(Key);
        }

        [Test]
        public void Record_EmptyBoard_RanksFirst()
        {
            Assert.That(new HighScores(Key).Record(Entry(500)), Is.EqualTo(0));
        }

        [Test]
        public void Record_Scores_KeptHighestFirst()
        {
            var scores = new HighScores(Key);

            scores.Record(Entry(200));
            scores.Record(Entry(900));
            var rank = scores.Record(Entry(500));

            Assert.That(rank, Is.EqualTo(1));
            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 900, 500, 200 }));
        }

        [Test]
        public void Record_TieWithExisting_RanksBelowIt()
        {
            var scores = new HighScores(Key);
            scores.Record(new HighScoreEntry(500, 1, false));

            var rank = scores.Record(new HighScoreEntry(500, 4, true));

            Assert.That(rank, Is.EqualTo(1));
            Assert.That(scores.Entries[0].Rounds, Is.EqualTo(1));
        }

        [Test]
        public void Record_BoardFull_LowestDropsOffAndLowerIsNotRanked()
        {
            var scores = new HighScores(Key);
            for (var i = 1; i <= HighScores.Capacity; i++)
            {
                scores.Record(Entry(i * 100));
            }

            Assert.That(scores.Record(Entry(50)), Is.EqualTo(HighScores.NotRanked));
            Assert.That(scores.Record(Entry(250)), Is.EqualTo(HighScores.Capacity - 2), "above 200 and 100");
            Assert.That(scores.Entries, Has.Count.EqualTo(HighScores.Capacity));
            Assert.That(scores.Entries[^1].Score, Is.EqualTo(200));
        }

        [Test]
        public void Load_FullBoardWithTies_EarlierRunSurvivesAtTheCutoff()
        {
            var scores = new HighScores(Key);
            for (var rank = 1; rank <= HighScores.Capacity; rank++)
            {
                var score = rank == 10 ? 91 : 100 - rank;
                scores.Record(new HighScoreEntry(score, rank, false));
            }

            var loaded = new HighScores(Key);
            Assert.That(loaded.Entries[8].Rounds, Is.EqualTo(9));
            Assert.That(loaded.Entries[9].Rounds, Is.EqualTo(10));
            for (var i = 0; i < HighScores.Capacity - 9; i++)
            {
                loaded.Record(Entry(200 + i));
            }

            Assert.That(new HighScores(Key).Entries[^1].Rounds, Is.EqualTo(9));
        }

        [Test]
        public void Record_ZeroScore_NotRanked()
        {
            var scores = new HighScores(Key);

            Assert.That(scores.Record(Entry(0)), Is.EqualTo(HighScores.NotRanked));
            Assert.That(scores.Entries, Is.Empty);
        }

        [Test]
        public void Record_ThenNewInstance_LoadsSavedBoard()
        {
            new HighScores(Key).Record(new HighScoreEntry(750, 3, true));

            var reloaded = new HighScores(Key);

            Assert.That(reloaded.Entries, Has.Count.EqualTo(1));
            Assert.That(reloaded.Entries[0].Score, Is.EqualTo(750));
            Assert.That(reloaded.Entries[0].Rounds, Is.EqualTo(3));
            Assert.That(reloaded.Entries[0].Victory, Is.True);
        }

        [Test]
        public void Record_ThenNewInstance_LoadsKillsTimeAndDate()
        {
            new HighScores(Key).Record(new HighScoreEntry(750, 3, false, 412, 615, "2026-12-13"));

            var reloaded = new HighScores(Key).Entries[0];

            Assert.That(reloaded.Kills, Is.EqualTo(412));
            Assert.That(reloaded.Seconds, Is.EqualTo(615));
            Assert.That(reloaded.Date, Is.EqualTo("2026-12-13"));
        }

        // Boards saved before kills, time and date were kept still load, with none of them.
        [Test]
        public void Load_EntriesWithoutDetails_LoadWithNone()
        {
            PlayerPrefs.SetString(Key, "{\"entries\":[{\"score\":900,\"rounds\":4,\"victory\":false}],\"wins\":1}");

            var entry = new HighScores(Key).Entries[0];

            Assert.That(entry.Score, Is.EqualTo(900));
            Assert.That(entry.Rounds, Is.EqualTo(4));
            Assert.That(entry.Kills, Is.Zero);
            Assert.That(entry.Seconds, Is.Zero);
            Assert.That(entry.Date, Is.Empty);
        }

        [Test]
        public void AddWin_ThenNewInstance_LoadsTheWinCountWithTheBoard()
        {
            var scores = new HighScores(Key);
            scores.Record(Entry(500));
            scores.AddWin();
            scores.AddWin();

            var reloaded = new HighScores(Key);

            Assert.That(reloaded.Wins, Is.EqualTo(2));
            Assert.That(reloaded.Entries.Count, Is.EqualTo(1));
        }

        [Test]
        public void Load_CorruptData_StartsEmpty()
        {
            PlayerPrefs.SetString(Key, "{not json");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("unreadable board"));

            Assert.That(new HighScores(Key).Entries, Is.Empty);
        }

        private static HighScoreEntry Entry(int score)
        {
            return new HighScoreEntry(score, 1, false);
        }

        [Test]
        public void Replace_TiedVictories_PreservesTheEarlierRun()
        {
            var scores = new HighScores(Key);
            var earlier = new HighScoreEntry(500, 3, true, 10, 60, "2026-01-01");
            var newer = new HighScoreEntry(500, 3, true, 12, 72, "2026-01-02");
            scores.Record(earlier);
            scores.Record(newer);
            scores.Replace(newer, new HighScoreEntry(1200, 6, true));

            Assert.That(new HighScores(Key).Entries[1], Is.EqualTo(earlier));
        }

        [Test]
        public void Replace_AContinuedRun_TakesOneRow()
        {
            var scores = new HighScores(Key);
            var first = new HighScoreEntry(500, 3, true);
            scores.Record(first);

            scores.Replace(first, new HighScoreEntry(1200, 6, true));

            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 1200 }));
        }
    }
}
