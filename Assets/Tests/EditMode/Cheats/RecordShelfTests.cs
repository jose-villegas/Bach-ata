using System.Linq;
using System.Text.RegularExpressions;
using BachAta.Cheats;
using BachAta.Presentation.Scores;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BachAta.Tests.Cheats
{
    internal class RecordShelfTests
    {
        // Its own keys: tests never touch the player's real board.
        private const string Key = "RecordShelfTests";
        private const string AsideKey = Key + ".aside";
        private const string Records = "{\"entries\":[{\"score\":700}],\"wins\":2}";

        [SetUp]
        [TearDown]
        public void Clear()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.DeleteKey(AsideKey);
        }

        [Test]
        public void SetAsideAndPutBack_ReturnsTheRecordsWordForWord()
        {
            PlayerPrefs.SetString(Key, Records);
            var shelf = new RecordShelf(Key);
            var scores = new HighScores(Key);

            shelf.SetAside();
            scores.Reload();
            Assert.That(scores.Entries, Is.Empty);
            Assert.That(scores.Wins, Is.EqualTo(0));

            shelf.PutBack();
            scores.Reload();
            Assert.That(PlayerPrefs.GetString(Key), Is.EqualTo(Records));
            Assert.That(PlayerPrefs.HasKey(AsideKey), Is.False);
            Assert.That(scores.Wins, Is.EqualTo(2));
        }

        [Test]
        public void SetAside_Twice_KeepsTheFirstCopy()
        {
            PlayerPrefs.SetString(Key, Records);
            var shelf = new RecordShelf(Key);
            shelf.SetAside();
            PlayerPrefs.SetString(Key, "test scores");

            shelf.SetAside();

            Assert.That(PlayerPrefs.GetString(AsideKey), Is.EqualTo(Records));
        }

        [Test]
        public void PutBack_NothingAside_LeavesTheBoard()
        {
            PlayerPrefs.SetString(Key, Records);

            new RecordShelf(Key).PutBack();

            Assert.That(PlayerPrefs.GetString(Key), Is.EqualTo(Records));
        }

        [Test]
        public void PutBack_BoardWasEmpty_IsEmptyAgain()
        {
            var shelf = new RecordShelf(Key);
            shelf.SetAside();
            Assert.That(shelf.Aside, Is.True);

            shelf.PutBack();

            Assert.That(PlayerPrefs.HasKey(Key), Is.False);
            Assert.That(shelf.Aside, Is.False);
        }

        [Test]
        public void PutBack_ScoresEarnedSince_KeepsBothBestFirst()
        {
            PlayerPrefs.SetString(Key, Records);
            var shelf = new RecordShelf(Key);
            shelf.SetAside();
            var scores = new HighScores(Key);
            scores.Record(new HighScoreEntry(9000, 1, false));
            scores.Record(new HighScoreEntry(300, 1, false));
            scores.AddWin();

            shelf.PutBack();

            scores.Reload();
            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 9000, 700, 300 }));
            Assert.That(scores.Wins, Is.EqualTo(2));
            Assert.That(shelf.Aside, Is.False);
        }

        [Test]
        public void PutBack_StoppedBeforeTheCopyWent_CountsNoRunTwice()
        {
            PlayerPrefs.SetString(Key, Records);
            var shelf = new RecordShelf(Key);
            shelf.SetAside();
            var scores = new HighScores(Key);
            scores.Record(new HighScoreEntry(9000, 1, false));
            shelf.PutBack();
            PlayerPrefs.SetString(AsideKey, Records);

            shelf.PutBack();

            scores.Reload();
            Assert.That(scores.Entries.Select(entry => entry.Score), Is.EqualTo(new[] { 9000, 700 }));
        }

        [Test]
        public void PutBack_UnreadableBoard_LosesNothing()
        {
            PlayerPrefs.SetString(Key, Records);
            var shelf = new RecordShelf(Key);
            shelf.SetAside();
            PlayerPrefs.SetString(Key, "not a board");
            LogAssert.Expect(LogType.Warning, new Regex("unreadable board"));
            LogAssert.Expect(LogType.Warning, new Regex("both stay"));

            shelf.PutBack();

            Assert.That(PlayerPrefs.GetString(Key), Is.EqualTo("not a board"));
            Assert.That(PlayerPrefs.GetString(AsideKey), Is.EqualTo(Records));
        }
    }
}
