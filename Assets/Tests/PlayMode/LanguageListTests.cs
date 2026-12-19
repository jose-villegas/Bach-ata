using System.Collections;
using LunarDeploy.Presentation.Hud;
using NUnit.Framework;
using Shared.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LunarDeploy.Tests.PlayMode
{
    /// <summary>
    /// OPTIONS' language row, end to end on the start menu: the row's button opens the list with every language, a
    /// pick switches the pop-up's words at once and closes the list, and picking the first choice again brings them
    /// back. The player's kept choice is put back as it was.
    /// </summary>
    internal class LanguageListTests
    {
        // The key GameLanguage keeps the choice under.
        private const string StoreKey = "Language";
        private const string Spanish = "ESPAÑOL (ESPAÑA)";

        [UnityTest]
        public IEnumerator PickingALanguage_RewritesTheOptions_AndPickingTheFirstAgainBringsThemBack()
        {
            var store = new PlayerPrefsLanguageStore(StoreKey);
            var kept = store.Read();
            try
            {
                Application.runInBackground = true;
                yield return SceneManager.LoadSceneAsync("Game");
                var deadline = Time.realtimeSinceStartup + GameScene.TimeoutSeconds;
                while (Time.realtimeSinceStartup < deadline && GameScene.MenuButton("PlayAgainButton") == null)
                {
                    yield return null;
                }

                GameScene.HudButton("OptionsButton").onClick.Invoke();
                yield return null;
                var name = Text("LanguageRow/Label");
                var first = Chosen();
                Assert.That(first, Is.GreaterThanOrEqualTo(0), "no row is marked as the choice");

                GameScene.HudButton("ChoiceButton").onClick.Invoke();
                yield return null;
                Assert.That(List().activeSelf, Is.True, "the row's button didn't open the list");
                Assert.That(Rows(), Has.Length.EqualTo(LocalizerHost.Current.Languages.Count + 1), "AUTO and every language");

                Press(Spanish);
                var closing = Time.realtimeSinceStartup + 1f;
                while (Time.realtimeSinceStartup < closing && List().activeSelf)
                {
                    yield return null;
                }

                Assert.That(List().activeSelf, Is.False, "a pick closes the list, once its card has closed");
                Assert.That(LocalizerHost.Current.Language.Code, Is.EqualTo("es"));
                Assert.That(Text("LanguageRow/Label"), Is.EqualTo("IDIOMA"), "the pop-up writes itself in the pick");
                Assert.That(Text("ChoiceButton/Label"), Is.EqualTo(Spanish));

                GameScene.HudButton("ChoiceButton").onClick.Invoke();
                yield return null;
                Rows()[first].onClick.Invoke();
                yield return null;
                Assert.That(Text("LanguageRow/Label"), Is.EqualTo(name), "the first choice didn't bring its words back");
            }
            finally
            {
                store.Write(kept);
                store.Flush();
            }
        }

        private static GameObject List()
        {
            return Object.FindAnyObjectByType<HudView>().transform.Find("SafeArea/OptionsPopup/LanguageList").gameObject;
        }

        // The list's shown rows in order, AUTO first; the list may be closed.
        private static Button[] Rows()
        {
            var rows = new System.Collections.Generic.List<Button>();
            foreach (var row in List().GetComponentsInChildren<LanguageRowView>(true))
            {
                if (row.gameObject.activeSelf)
                {
                    rows.Add(row.GetComponent<Button>());
                }
            }

            return rows.ToArray();
        }

        // The row marked as the choice: its frame is shown.
        private static int Chosen()
        {
            var rows = Rows();
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i].transform.Find("Frame").gameObject.activeSelf)
                {
                    return i;
                }
            }

            return -1;
        }

        private static void Press(string words)
        {
            foreach (var row in Rows())
            {
                if (row.GetComponentInChildren<TMP_Text>().text == words)
                {
                    row.onClick.Invoke();
                    return;
                }
            }

            Assert.Fail($"no row says {words}");
        }

        private static string Text(string path)
        {
            var hud = Object.FindAnyObjectByType<HudView>().transform;
            foreach (var text in hud.GetComponentsInChildren<TMP_Text>(true))
            {
                var parent = text.transform.parent;
                if (parent != null && parent.name + "/" + text.name == path)
                {
                    return text.text;
                }
            }

            Assert.Fail($"no label at {path}");
            return null;
        }
    }
}
