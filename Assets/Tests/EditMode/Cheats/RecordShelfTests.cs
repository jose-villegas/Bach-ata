using BachAta.Cheats;
using BachAta.Presentation.Scores;
using NUnit.Framework;
using UnityEngine;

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
            scores.Record(new HighScoreEntry(9000, 1, false));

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
            PlayerPrefs.SetString(Key, "test scores");

            shelf.PutBack();

            Assert.That(PlayerPrefs.HasKey(Key), Is.False);
        }
    }
}
