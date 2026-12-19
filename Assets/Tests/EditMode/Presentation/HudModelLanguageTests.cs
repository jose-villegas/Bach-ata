using System.Collections.Generic;
using System.IO;
using LunarDeploy.Presentation.Hud;
using LunarDeploy.Presentation.Scores;
using LunarDeploy.Simulation;
using LunarDeploy.Tests.Localization;
using NUnit.Framework;
using Shared.Localization;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// The HUD model in a language other than English (a small Spanish table written here over the shipped English):
    /// its lines come from that table with numbers and dates in its culture, and a change of language writes every
    /// line again.
    /// </summary>
    internal class HudModelLanguageTests
    {
        private const string Spanish = "@code = es\n@name = Español\n@plural = one\n" +
                                       "hud.best = RÉCORD {score:N0}\n" +
                                       "hud.round = RONDA {round}\n" +
                                       "result.game_over = FIN DE LA PARTIDA\n" +
                                       "result.score_time = PUNTOS {score:N0}   TIEMPO {time}\n" +
                                       "result.kills_rounds = BAJAS {kills:N0}   RONDAS {rounds}\n" +
                                       "board.rounds = RONDAS {rounds}\n" +
                                       "board.kills = BAJAS {kills:N0}\n" +
                                       "board.time = TIEMPO {time}\n" +
                                       "board.date = {date:dd/MM/yyyy}";

        private Localizer localizer;
        private HudModel model;
        private List<string> changes;

        [SetUp]
        public void SetUp()
        {
            var english = File.ReadAllText(ShippedLanguages.TablesFolder + "/en.txt");
            localizer = new Localizer(LanguageSet.Parse(new[] { english, Spanish }));
            model = new HudModel(localizer);
            changes = new List<string>();
            model.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        }

        [TearDown]
        public void TearDown()
        {
            model.Dispose();
            localizer.Dispose();
        }

        [Test]
        public void InSpanish_LinesComeFromItsTable_NumbersAndDatesInItsWay()
        {
            localizer.Use(localizer.Set.Find("es"));
            model.SetHighScores(new[] { new HighScoreEntry(25400, 3, false, 1234, 754, "2026-12-13") }, HighScores.NotRanked);

            model.Apply(Snapshot(25400, GamePhase.GameOver));

            Assert.That(model.ScoreText, Is.EqualTo("25.400"));
            Assert.That(model.BestText, Is.EqualTo("RÉCORD 25.400"));
            Assert.That(model.RoundText, Is.EqualTo("RONDA 4"));
            Assert.That(model.ResultTitle, Is.EqualTo("FIN DE LA PARTIDA"));
            Assert.That(model.ResultDetail, Is.EqualTo("PUNTOS 25.400   TIEMPO 2:05\nBAJAS 61   RONDAS 3"));
            Assert.That(model.HighScoreRows[0].Detail, Is.EqualTo("RONDAS 3"));
            Assert.That(model.HighScoreRows[0].More, Is.EqualTo("BAJAS 1.234  TIEMPO 12:34  13/12/2026"));
        }

        [Test]
        public void AChangeOfLanguage_WritesEveryLineAgain()
        {
            model.SetHighScores(new[] { new HighScoreEntry(1000, 2, false) }, HighScores.NotRanked);
            model.Apply(Snapshot(1200, GamePhase.GameOver));
            Assume.That(model.RoundText, Is.EqualTo("ROUND 4"));
            changes.Clear();

            localizer.Use(localizer.Set.Find("es"));

            Assert.That(model.RoundText, Is.EqualTo("RONDA 4"));
            Assert.That(model.ScoreText, Is.EqualTo("1.200"));
            Assert.That(model.BestText, Is.EqualTo("RÉCORD 1.200"));
            Assert.That(model.ResultTitle, Is.EqualTo("FIN DE LA PARTIDA"));
            Assert.That(model.HighScoreRows[0].Detail, Is.EqualTo("RONDAS 2"));
            Assert.That(changes, Is.SupersetOf(new[]
            {
                nameof(HudModel.RoundText), nameof(HudModel.ScoreText), nameof(HudModel.BestText),
                nameof(HudModel.ResultTitle), nameof(HudModel.ResultDetail), nameof(HudModel.HighScoreRows),
            }));
        }

        [Test]
        public void ADateThatDoesntRead_IsShownAsKept()
        {
            Assert.That(HudModel.FormatDate(localizer, "someday"), Is.EqualTo("someday"));
        }

        private static HudSnapshot Snapshot(int score, GamePhase phase)
        {
            var state = new GameState
            {
                Score = score,
                Lives = 0,
                Phase = phase,
                Kills = 61,
                RoundsCleared = 3,
                ElapsedSeconds = 125.7f,
            };
            return new HudSnapshot(state, 0, 3, string.Empty);
        }
    }
}
