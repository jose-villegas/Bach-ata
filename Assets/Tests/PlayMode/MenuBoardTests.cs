using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BachAta.Tests.PlayMode
{
    /// <summary>
    /// MORE on the start menu spreads the board over the title and lets it scroll; LESS folds it back. Each switch
    /// collapses the board to its line first and opens it again at its new size.
    /// </summary>
    internal class MenuBoardTests
    {
        [UnityTest]
        public IEnumerator More_OnTheStartMenu_ExpandsTheBoardAndLessFoldsIt()
        {
            Application.runInBackground = true;
            yield return SceneManager.LoadSceneAsync("Game");
            var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
            Button more = null;
            while (Time.realtimeSinceStartup < deadline && (more = GameScene.MenuButton("MoreButton")) == null)
            {
                yield return null;
            }

            Assert.That(more, Is.Not.Null, "the start menu never showed MORE");
            var title = GameObject.Find("TitlePanel");
            var logo = title.transform.Find("StartLogo").GetComponent<Image>();
            Assert.That(logo.isActiveAndEnabled, Is.True);
            Assert.That(logo.sprite, Is.Not.Null);
            Assert.That(logo.material.shader.name, Is.EqualTo("BachAta/UITitleCharge"));
            Assert.That(title.transform.Find("Title").gameObject.activeSelf, Is.False);
            Assert.That(title.transform.Find("Frame").gameObject.activeSelf, Is.False);
            var scroll = more.transform.parent.GetComponentInChildren<ScrollRect>();
            var label = more.GetComponentInChildren<TMP_Text>();
            Assert.That(scroll.vertical, Is.False, "the folded board scrolls");

            var panel = scroll.transform.parent;
            more.onClick.Invoke();
            yield return null;
            Assert.That(panel.localScale.y, Is.LessThan(1f), "the board didn't collapse before expanding");
            yield return Switched(label, "LESS");
            Assert.That(title.activeInHierarchy, Is.False, "the expanded board left the title showing");
            Assert.That(scroll.vertical, Is.True, "the expanded board doesn't scroll");
            Assert.That(label.text, Is.EqualTo("LESS"));

            yield return Opened(panel);
            Assert.That(panel.localScale.y, Is.EqualTo(1f), "the expanded board didn't open again");

            more.onClick.Invoke();
            yield return Switched(label, "MORE");
            Assert.That(title.activeInHierarchy, Is.True, "LESS left the title hidden");
            Assert.That(scroll.vertical, Is.False);
            Assert.That(label.text, Is.EqualTo("MORE"));
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(0f).Within(0.5f), "the folded list isn't at its top: its rows are out of view");
            yield return Opened(title.transform);
            Assert.That(title.transform.localScale.y, Is.EqualTo(1f), "the title didn't open again on LESS");
            Assert.That(logo.isActiveAndEnabled, Is.True);
            Assert.That(logo.rectTransform.rect.height, Is.GreaterThan(0f));
        }

        // The switch waits for the board's collapse, a fraction of a second.
        private static IEnumerator Switched(TMP_Text label, string words)
        {
            var deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline && label.text != words)
            {
                yield return null;
            }

            Assert.That(label.text, Is.EqualTo(words), "the board never switched");
        }

        private static IEnumerator Opened(Transform element)
        {
            var deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline && element.localScale.y < 1f)
            {
                yield return null;
            }
        }
    }
}
