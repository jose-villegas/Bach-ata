using LunarDeploy.Editor.Setup;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// The smaller buttons, in the pop-up's card and under the result screen's big button, are DONE's hollow frame
    /// with the card showing through. A copy of the big button carries its square dark backing and a frame laid
    /// over it, whose corners show past the frame's glow.
    /// </summary>
    internal class CardButtonLookTests
    {
        private const string CardPath = "SafeArea/OptionsPopup/OptionsCard/";

        [TestCase(CardPath + "QuitButton")]
        [TestCase(CardPath + "Volume/LanguageRow/ChoiceButton")]
        [TestCase("SafeArea/ResultDialog/Screen/ResultQuitButton")]
        public void TheButton_IsDonesHollowFrame_NoBackingBehindIt(string path)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath).transform;
            var done = root.Find(CardPath + "DoneButton").GetComponent<Image>();
            var button = root.Find(path);
            Assert.That(button, Is.Not.Null, path);
            Assert.That(button.Find("Frame"), Is.Null, "a frame over a backing: the backing's square corners show");

            var image = button.GetComponent<Image>();
            Assert.That(image.sprite, Is.EqualTo(done.sprite));
            Assert.That(image.material, Is.EqualTo(done.material));
            Assert.That(image.color, Is.EqualTo(done.color));
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.fillCenter, Is.False, "hollow, as DONE");
            Assert.That(button.GetComponent<Button>().targetGraphic, Is.EqualTo(image), "the press tints the frame");
        }
    }
}
