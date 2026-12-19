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
    /// The shipped HUD's LANGUAGE row and list (MenuBuilder): the row under the volumes, the list closed over the
    /// options card, its rows scrolling in a carousel, and the presenter holding the row.
    /// </summary>
    internal class LanguageRowPrefabTests
    {
        private const string VolumePath = "SafeArea/OptionsPopup/OptionsCard/Volume";
        private const string ListPath = "SafeArea/OptionsPopup/LanguageList";

        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
        }

        [Test]
        public void TheRow_IsUnderTheVolumes_SayingLanguage_WiredToThePresenter()
        {
            var row = root.transform.Find(VolumePath + "/LanguageRow");
            Assert.That(row, Is.Not.Null);
            Assert.That(row.GetSiblingIndex(), Is.EqualTo(row.parent.childCount - 1), "under MUSIC and SFX");
            var name = row.Find("Label").GetComponent<LocalizedText>();
            Assert.That(name.Key, Is.EqualTo(LocalizationKeys.Options.Language));

            var view = row.GetComponent<LanguageMenuView>();
            var presenter = new SerializedObject(root.GetComponent<HudPresenter>());
            Assert.That(presenter.FindProperty("languageView").objectReferenceValue, Is.EqualTo(view));
            var serialized = new SerializedObject(view);
            Assert.That(serialized.FindProperty("openButton").objectReferenceValue, Is.EqualTo(row.Find("ChoiceButton").GetComponent<Button>()));
        }

        [Test]
        public void TheList_IsClosed_OverTheCard_ItsRowsInACarousel()
        {
            var list = root.transform.Find(ListPath);
            Assert.That(list.gameObject.activeSelf, Is.False, "closed until the row is pressed");
            Assert.That(list.GetSiblingIndex(), Is.EqualTo(list.parent.childCount - 1), "drawn over the options card");

            var carousel = list.GetComponentInChildren<CarouselSnap>(true);
            var scroll = carousel.GetComponent<ScrollRect>();
            Assert.That(scroll.vertical, Is.True);
            Assert.That(scroll.horizontal, Is.False);
            Assert.That(new SerializedObject(carousel).FindProperty("scroll").objectReferenceValue, Is.EqualTo(scroll));

            var template = scroll.content.GetComponentInChildren<LanguageRowView>(true);
            Assert.That(template, Is.Not.Null, "a template row to copy");
            Assert.That(template.gameObject.activeSelf, Is.False, "the template itself never shows");

            var view = new SerializedObject(root.GetComponentInChildren<LanguageMenuView>(true));
            Assert.That(view.FindProperty("list").objectReferenceValue, Is.EqualTo(list.gameObject));
            Assert.That(view.FindProperty("carousel").objectReferenceValue, Is.EqualTo(carousel));
            Assert.That(view.FindProperty("rowTemplate").objectReferenceValue, Is.EqualTo(template));
        }
    }
}
