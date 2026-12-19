using LunarDeploy.Presentation.Hud;
using Shared.Localization;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// The options pop-up's LANGUAGE row, under the volumes in their layout (its name where theirs is, a framed
    /// button showing the choice where their sliders are), and the language list it opens over the pop-up: the
    /// pop-up's dim, and a card of rows scrolling in a carousel, one hidden template row the view copies.
    /// </summary>
    internal static partial class MenuBuilder
    {
        private const float ListWidth = 420f;
        private const float ListHeight = 520f;
        private const float ListInset = 16f;
        private const float RowHeight = 52f;

        // The options card's rows: the name column, wide enough for LANGUAGE at full size, and the control beside it.
        private const float NameWidth = 130f;

        private static readonly Color RowColor = new(0.8f, 0.9f, 1f, 0.85f);

        private static LanguageMenuView LanguageRow(Transform popup, Style style, RectTransform volume, Button template)
        {
            var music = volume.Find("MUSICRow");
            var row = Child(volume, "LanguageRow");
            row.SetAsLastSibling();
            var rowLayout = Ensure<HorizontalLayoutGroup>(row.gameObject);
            var musicLayout = music.GetComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = musicLayout.spacing;
            rowLayout.childAlignment = musicLayout.childAlignment;
            rowLayout.childControlWidth = musicLayout.childControlWidth;
            rowLayout.childControlHeight = musicLayout.childControlHeight;
            rowLayout.childForceExpandWidth = musicLayout.childForceExpandWidth;
            rowLayout.childForceExpandHeight = musicLayout.childForceExpandHeight;
            // As tall as DONE, so a long AUTO line has room for a second line.
            Ensure<LayoutElement>(row.gameObject).preferredHeight = CardButtonHeight;

            var label = row.Find("Label");
            if (label == null)
            {
                label = Object.Instantiate(music.Find("Label").gameObject, row, false).transform;
                label.name = "Label";
            }

            label.SetSiblingIndex(0);
            label.GetComponent<TMP_Text>().SetText("LANGUAGE");

            var choice = row.Find("ChoiceButton");
            if (choice == null)
            {
                choice = Object.Instantiate(template.gameObject, row, false).transform;
                choice.name = "ChoiceButton";
            }

            Hollow(choice, style);
            choice.SetSiblingIndex(1);
            var choiceElement = Ensure<LayoutElement>(choice.gameObject);
            choiceElement.preferredHeight = CardButtonHeight;
            choiceElement.flexibleHeight = 0f;
            var choiceLabel = choice.GetComponentInChildren<TMP_Text>();
            choiceLabel.fontSize = 18f;
            choiceLabel.SetText("AUTO: ENGLISH");

            Columns(popup.Find("OptionsCard"), volume);
            var view = Ensure<LanguageMenuView>(row.gameObject);
            var list = LanguageList(popup, style);
            var serialized = new SerializedObject(view);
            serialized.FindProperty("openButton").objectReferenceValue = choice.GetComponent<Button>();
            serialized.FindProperty("choiceLabel").objectReferenceValue = choiceLabel;
            serialized.FindProperty("list").objectReferenceValue = list.gameObject;
            serialized.FindProperty("listDim").objectReferenceValue = list.Find("Dim").GetComponent<Button>();
            serialized.FindProperty("card").objectReferenceValue = Reveal(list.Find("LanguageCard"));
            serialized.FindProperty("carousel").objectReferenceValue = list.GetComponentInChildren<CarouselSnap>(true);
            serialized.FindProperty("rowTemplate").objectReferenceValue = list.GetComponentInChildren<LanguageRowView>(true);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        // Every row of the volume block splits the card's width the same way: the name, then the slider or the button.
        private static void Columns(Transform card, RectTransform volume)
        {
            var cardRect = (RectTransform)card;
            var inner = cardRect.sizeDelta.x - card.GetComponent<VerticalLayoutGroup>().padding.horizontal;
            foreach (RectTransform row in volume)
            {
                var layout = row.GetComponent<HorizontalLayoutGroup>();
                var name = row.GetChild(0).GetComponent<LayoutElement>();
                var control = Ensure<LayoutElement>(row.GetChild(1).gameObject);
                name.preferredWidth = NameWidth;
                control.preferredWidth = inner - NameWidth - layout.spacing;
            }
        }

        // Over the options card, closed: the pop-up's dim, and the card with the scrolling rows.
        private static RectTransform LanguageList(Transform popup, Style style)
        {
            var list = Child(popup, "LanguageList");
            Stretch(list);
            list.SetAsLastSibling();

            var dim = Child(list, "Dim");
            Stretch(dim);
            dim.SetSiblingIndex(0);
            var dimImage = Ensure<Image>(dim.gameObject);
            dimImage.material = style.Dither;
            dimImage.color = DimColor;
            var dimButton = Ensure<Button>(dim.gameObject);
            dimButton.transition = Selectable.Transition.None;
            dimButton.navigation = new Navigation { mode = Navigation.Mode.None };

            var card = Panel(list, "LanguageCard", style);
            card.SetSiblingIndex(1);
            card.GetComponent<Image>().color = CardColor;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(ListWidth, ListHeight);

            var scroll = Child(card, "Scroll");
            Stretch(scroll);
            scroll.offsetMin = new Vector2(ListInset, ListInset);
            scroll.offsetMax = new Vector2(-ListInset, -ListInset);
            var viewport = Child(scroll, "Viewport");
            Stretch(viewport);
            Ensure<RectMask2D>(viewport.gameObject);
            // Clear but hit, so a drag anywhere in the list scrolls it, not only on a row.
            Ensure<Image>(viewport.gameObject).color = Color.clear;

            var content = Child(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = Ensure<VerticalLayoutGroup>(content.gameObject);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            Ensure<ContentSizeFitter>(content.gameObject).verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ListRow(content, style);

            var rect = Ensure<ScrollRect>(scroll.gameObject);
            rect.viewport = viewport;
            rect.content = content;
            rect.horizontal = false;
            rect.vertical = true;
            rect.movementType = ScrollRect.MovementType.Elastic;
            rect.inertia = true;
            rect.scrollSensitivity = 30f;
            var snap = new SerializedObject(Ensure<CarouselSnap>(scroll.gameObject));
            snap.FindProperty("scroll").objectReferenceValue = rect;
            snap.ApplyModifiedPropertiesWithoutUndo();

            list.gameObject.SetActive(false);
            return list;
        }

        // The template row: clear but hit, its frame shown when it is the choice.
        private static void ListRow(RectTransform content, Style style)
        {
            var row = Child(content, "Row");
            row.SetSiblingIndex(0);
            Ensure<LayoutElement>(row.gameObject).preferredHeight = RowHeight;
            var hit = Ensure<Image>(row.gameObject);
            hit.color = Color.clear;
            var button = Ensure<Button>(row.gameObject);
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hit;
            var frame = Frame(row, style);

            var label = Child(row, "Label");
            Stretch(label);
            var text = Ensure<TextMeshProUGUI>(label.gameObject);
            text.font = style.Font;
            text.fontSize = 22f;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.SetText("ENGLISH");

            var view = new SerializedObject(Ensure<LanguageRowView>(row.gameObject));
            view.FindProperty("button").objectReferenceValue = button;
            view.FindProperty("label").objectReferenceValue = text;
            view.FindProperty("chosenFrame").objectReferenceValue = frame.gameObject;
            view.FindProperty("color").colorValue = RowColor;
            view.FindProperty("chosenColor").colorValue = FrameColor;
            view.ApplyModifiedPropertiesWithoutUndo();
            row.gameObject.SetActive(false);
        }

        private static void WireLanguage(GameObject root, LanguageMenuView view)
        {
            var presenter = new SerializedObject(root.GetComponent<HudPresenter>());
            presenter.FindProperty("languageView").objectReferenceValue = view;
            presenter.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
