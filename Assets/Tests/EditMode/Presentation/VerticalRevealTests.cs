using LunarDeploy.Editor.Setup;
using LunarDeploy.Presentation.Hud;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// A UI element opens as a CRT screen powers on: a thin line across its whole width, then growing to its full
    /// height; it closes back through the line to nothing. Only the height moves; a turn midway goes back from where it
    /// is; the close is announced once it has run. The shipped HUD opens its options card, the result's panels and
    /// buttons and the language list's card this way.
    /// </summary>
    internal class VerticalRevealTests
    {
        private const float LineSeconds = 0.05f;
        private const float GrowSeconds = 0.15f;
        private const float Tall = 100f;
        private const float Thickness = 2f;

        // The line's share of the element's height.
        private const float Line = Thickness / Tall;

        private GameObject element;
        private VerticalReveal reveal;
        private CanvasGroup group;
        private int closed;

        [SetUp]
        public void SetUp()
        {
            element = new GameObject("Element", typeof(RectTransform));
            ((RectTransform)element.transform).sizeDelta = new Vector2(300f, Tall);
            element.transform.localScale = new Vector3(0.7f, 1f, 1f);
            group = element.AddComponent<CanvasGroup>();
            reveal = element.AddComponent<VerticalReveal>();
            var serialized = new SerializedObject(reveal);
            serialized.FindProperty("lineSeconds").floatValue = LineSeconds;
            serialized.FindProperty("growSeconds").floatValue = GrowSeconds;
            serialized.FindProperty("lineThickness").floatValue = Thickness;
            serialized.FindProperty("group").objectReferenceValue = group;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            closed = 0;
            reveal.Closed += () => closed++;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(element);
        }

        [Test]
        public void TheHeight_IsTheLine_ThenGrowsEasingOut_To1()
        {
            const float share = 0.25f;
            Assert.That(VerticalReveal.Height(0f, Line, share), Is.Zero, "closed: nothing shows");
            Assert.That(VerticalReveal.Height(0.01f, Line, share), Is.EqualTo(Line), "at once a line");
            Assert.That(VerticalReveal.Height(share, Line, share), Is.EqualTo(Line), "the line until its share is up");
            Assert.That(VerticalReveal.Height(1f, Line, share), Is.EqualTo(1f));
            Assert.That(VerticalReveal.Height(share + (1f - share) / 2f, Line, share), Is.GreaterThan(0.5f), "fast first, settling at the end");
            for (var step = 1; step <= 10; step++)
            {
                var at = share + (1f - share) * step / 10f;
                var before = share + (1f - share) * (step - 1) / 10f;
                Assert.That(VerticalReveal.Height(at, Line, share), Is.GreaterThan(VerticalReveal.Height(before, Line, share)));
            }
        }

        [Test]
        public void Show_DrawsTheLine_ThenGrowsToFullHeight_AndLeavesItsWidth()
        {
            reveal.Show();
            reveal.Advance(LineSeconds / 2f);
            Assert.That(Units(), Is.EqualTo(Thickness).Within(0.001f), "a line of its thickness");
            reveal.Advance(LineSeconds / 2f);
            Assert.That(Units(), Is.EqualTo(Thickness).Within(0.001f), "still the line");

            reveal.Advance(GrowSeconds / 2f);
            Assert.That(Height(), Is.InRange(0.5f, 1f).And.LessThan(1f), "halfway through its growth, more than half open");

            reveal.Advance(GrowSeconds);
            Assert.That(Height(), Is.EqualTo(1f));
            Assert.That(element.transform.localScale.x, Is.EqualTo(0.7f), "only the height moves");
            Assert.That(reveal.enabled, Is.False, "it stops updating once open");
        }

        [Test]
        public void Hide_CollapsesToTheLine_ThenGoes_AndSaysSoOnce()
        {
            Open();
            reveal.Hide();
            reveal.Advance(GrowSeconds);
            Assert.That(Units(), Is.EqualTo(Thickness).Within(0.001f), "collapsed to the line");
            Assert.That(closed, Is.Zero, "not closed yet");

            // A hair past, so float rounding can't leave it a step short.
            reveal.Advance(LineSeconds + 0.001f);
            Assert.That(Height(), Is.Zero);
            Assert.That(closed, Is.EqualTo(1));
            reveal.Advance(LineSeconds + GrowSeconds);
            Assert.That(closed, Is.EqualTo(1), "said once");
        }

        [Test]
        public void ATurnMidway_GoesBackFromWhereItIs()
        {
            Open();
            reveal.Hide();
            reveal.Advance(GrowSeconds / 3f);
            var turned = Height();

            reveal.Show();
            reveal.Advance(0f);
            Assert.That(Height(), Is.EqualTo(turned), "no jump at the turn");
            reveal.Advance(LineSeconds + GrowSeconds);
            Assert.That(Height(), Is.EqualTo(1f));
            Assert.That(closed, Is.Zero, "a close turned back is no close");
        }

        [Test]
        public void ItsGroup_TakesPresses_OnlyWhileOpen()
        {
            reveal.Show();
            Assert.That(group.interactable && group.blocksRaycasts, Is.True, "pressable as it opens");

            reveal.Hide();
            Assert.That(group.interactable || group.blocksRaycasts, Is.False, "no presses as it closes");
        }

        [Test]
        public void TheShippedHud_RevealsItsCards_PanelsAndButtons()
        {
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
            var view = new SerializedObject(hud.GetComponent<HudView>());

            var card = (VerticalReveal)view.FindProperty("optionsCard").objectReferenceValue;
            Assert.That(card, Is.Not.Null);
            Assert.That(card.name, Is.EqualTo("OptionsCard"));
            var cardGroup = (CanvasGroup)new SerializedObject(card).FindProperty("group").objectReferenceValue;
            Assert.That(cardGroup, Is.Not.Null, "the card answers presses through its own group");
            Assert.That(cardGroup.ignoreParentGroups, Is.True, "the pop-up's alpha dithers the dim, not the card");

            var panels = view.FindProperty("resultPanels");
            var names = new string[panels.arraySize];
            for (var i = 0; i < names.Length; i++)
            {
                names[i] = panels.GetArrayElementAtIndex(i).objectReferenceValue.name;
            }

            Assert.That(names, Is.EquivalentTo(new[] { "TitlePanel", "ScorePanel", "PlayAgainButton", "ResultQuitButton", "Hint" }));
            var board = (VerticalReveal)view.FindProperty("boardReveal").objectReferenceValue;
            Assert.That(board, Is.Not.Null, "MORE and LESS switch the board through its reveal");
            Assert.That(board.name, Is.EqualTo("ScorePanel"));
            var screen = hud.transform.Find("SafeArea/ResultDialog/Screen");
            Assert.That(screen.GetComponent<Mask>(), Is.Null, "the panels aren't dithered as they open");

            var language = new SerializedObject(hud.GetComponentInChildren<LanguageMenuView>(true));
            var listCard = (VerticalReveal)language.FindProperty("card").objectReferenceValue;
            Assert.That(listCard, Is.Not.Null);
            Assert.That(listCard.name, Is.EqualTo("LanguageCard"));
        }

        private float Height()
        {
            return element.transform.localScale.y;
        }

        // The element's drawn height in its own units.
        private float Units()
        {
            return Height() * Tall;
        }

        private void Open()
        {
            reveal.Show();
            reveal.Advance(LineSeconds + GrowSeconds);
        }
    }
}
