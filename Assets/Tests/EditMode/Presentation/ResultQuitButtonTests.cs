using LunarDeploy.Editor.Setup;
using LunarDeploy.Presentation.Hud;
using LunarDeploy.Presentation.Localization;
using NUnit.Framework;
using Shared.Localization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// The result screen's QUIT TO MENU, as the shipped HUD has it: a button straight under the big one, saying the
    /// pause's QUIT TO MENU, that the view presses as the pause's quit. A game over in PlayMode would write a high
    /// score, so the press itself is QuitSystemTests' and GamePauseTests'.
    /// </summary>
    internal class ResultQuitButtonTests
    {
        private const string ScreenPath = "SafeArea/ResultDialog/Screen";

        [Test]
        public void TheResultScreen_HasQuitToMenuUnderItsBigButton_WiredToTheView()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
            var screen = root.transform.Find(ScreenPath);
            var quit = screen.Find("ResultQuitButton");
            Assert.That(quit, Is.Not.Null, "no ResultQuitButton on the result screen (MenuBuilder)");
            Assert.That(quit.GetSiblingIndex(), Is.EqualTo(screen.Find("PlayAgainButton").GetSiblingIndex() + 1),
                "QUIT TO MENU sits straight under the big button");

            var label = quit.GetComponentInChildren<LocalizedText>(true);
            Assert.That(label.Source, Is.EqualTo(LabelSource.Key));
            Assert.That(label.Key, Is.EqualTo(LocalizationKeys.Options.Quit), "the pause's words for the same way out");

            var view = new SerializedObject(root.GetComponent<HudView>());
            Assert.That(view.FindProperty("resultQuit").objectReferenceValue, Is.EqualTo(quit.GetComponent<Button>()));
        }
    }
}
