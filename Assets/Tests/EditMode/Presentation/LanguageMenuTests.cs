using System;
using System.Collections.Generic;
using LunarDeploy.Presentation.Hud;
using NUnit.Framework;
using Shared.Localization;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>The language row in OPTIONS: what it shows as the pop-up opens, what a pick from the list chooses, and the keeping on close.</summary>
    internal class LanguageMenuTests
    {
        private FakeSelection selection;
        private FakeView view;
        private LanguageMenu menu;

        [SetUp]
        public void SetUp()
        {
            var languages = LanguageSet.Parse(new[]
            {
                "@code = en\n@name = ENGLISH\n@plural = one",
                "@code = es\n@name = ESPAÑOL\n@plural = one",
                "@code = ja\n@name = 日本語\n@plural = none",
            });
            selection = new FakeSelection(languages.All);
            view = new FakeView();
            menu = new LanguageMenu(selection, view);
        }

        [TearDown]
        public void TearDown()
        {
            menu.Dispose();
        }

        [Test]
        public void Open_ShowsEveryLanguage_TheChoiceAndWhatAutoGives()
        {
            selection.Detected = selection.Languages[1];

            menu.Open();

            Assert.That(view.Shown, Is.EqualTo(1));
            Assert.That(view.Languages, Is.EqualTo(selection.Languages));
            Assert.That(view.Choice, Is.Null, "no choice yet: AUTO");
            Assert.That(view.Detected, Is.SameAs(selection.Languages[1]));
        }

        [Test]
        public void Pick_ALanguagesRow_ChoosesIt_AndShowsTheListAgainWithIt()
        {
            view.Pick(3);

            Assert.That(selection.Choice, Is.SameAs(selection.Languages[2]), "row i + 1 is the i-th language");
            Assert.That(view.Choice, Is.SameAs(selection.Languages[2]));
            Assert.That(selection.Saves, Is.Zero, "kept as the pop-up closes, not on every pick");
        }

        [Test]
        public void Pick_TheFirstRow_IsAuto()
        {
            view.Pick(2);
            view.Pick(0);

            Assert.That(selection.Choice, Is.Null);
            Assert.That(selection.Chosen, Is.EqualTo(2));
        }

        [Test]
        public void Pick_PastTheList_ChoosesNothing()
        {
            view.Pick(4);
            view.Pick(-1);

            Assert.That(selection.Chosen, Is.Zero);
            Assert.That(view.Shown, Is.Zero);
        }

        [Test]
        public void Close_ClosesTheList_AndKeepsTheChoice()
        {
            view.Pick(1);

            menu.Close();

            Assert.That(view.ListClosed, Is.EqualTo(1));
            Assert.That(selection.Saves, Is.EqualTo(1));
        }

        [Test]
        public void Dispose_StopsListening()
        {
            menu.Dispose();

            view.Pick(1);

            Assert.That(selection.Chosen, Is.Zero);
        }

        private sealed class FakeSelection : ILanguageSelection
        {
            internal FakeSelection(IReadOnlyList<Language> languages)
            {
                Languages = languages;
                Detected = languages[0];
            }

            public Language Choice { get; private set; }

            public Language Detected { get; set; }

            public IReadOnlyList<Language> Languages { get; }

            internal int Chosen { get; private set; }

            internal int Saves { get; private set; }

            public void Choose(Language language)
            {
                Choice = language;
                Chosen++;
            }

            public void Save()
            {
                Saves++;
            }
        }

        private sealed class FakeView : ILanguageMenuView
        {
            public event Action<int> Picked;

            internal int Shown { get; private set; }

            internal IReadOnlyList<Language> Languages { get; private set; }

            internal Language Choice { get; private set; }

            internal Language Detected { get; private set; }

            internal int ListClosed { get; private set; }

            public void ShowLanguages(IReadOnlyList<Language> languages, Language choice, Language detected)
            {
                Shown++;
                Languages = languages;
                Choice = choice;
                Detected = detected;
            }

            public void CloseList()
            {
                ListClosed++;
            }

            internal void Pick(int row)
            {
                Picked?.Invoke(row);
            }
        }
    }
}
