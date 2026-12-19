using System;
using System.Collections.Generic;
using LunarDeploy.Presentation.Localization;
using Shared.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// The options pop-up's LANGUAGE row and its list. The row's button shows the choice in the current language, or
    /// AUTO and the language the device gives; pressing it opens the list over the pop-up: AUTO, then every language,
    /// each in its own words and its own script's font, so a player stuck in a language they can't read finds theirs.
    /// The list opens with the choice across its middle and settles a row there after a drag
    /// (<see cref="CarouselSnap"/>). A tap on a row picks it and closes the list, as a tap beside the list does. The
    /// list's card opens and closes by its height (<see cref="VerticalReveal"/>); the list goes once it has closed.
    /// </summary>
    public class LanguageMenuView : MonoBehaviour, ILanguageMenuView
    {
        [SerializeField] private Button openButton;
        [SerializeField] private TMP_Text choiceLabel;
        [Tooltip("The list over the pop-up, hidden until the row's button is pressed.")]
        [SerializeField] private GameObject list;
        [Tooltip("The dim around the list: a tap on it closes the list.")]
        [SerializeField] private Button listDim;
        [Tooltip("The list's card, opening and closing by its height.")]
        [SerializeField] private VerticalReveal card;
        [SerializeField] private CarouselSnap carousel;
        [Tooltip("The list's row, hidden, copied for each choice: AUTO, then each language.")]
        [SerializeField] private LanguageRowView rowTemplate;

        private readonly List<LanguageRowView> rows = new();
        private ILocalizer localizer;
        private IScriptFonts fonts;
        private int chosenRow;

        public event Action<int> Picked;

        /// <summary>A row was pressed: the HUD's tap, which the view gives only the buttons it had as it woke.</summary>
        internal event Action Tapped;

        private void Awake()
        {
            openButton.onClick.AddListener(OpenList);
            listDim.onClick.AddListener(CloseList);
            card.Closed += () => list.SetActive(false);
            rowTemplate.gameObject.SetActive(false);
            list.SetActive(false);
        }

        public void ShowLanguages(IReadOnlyList<Language> languages, Language choice, Language detected)
        {
            var auto = localizer.Format(LocalizationKeys.Options.LanguageAuto, LocalizationArgs.Language, detected.Name);
            choiceLabel.SetText(choice != null ? choice.Name : auto);

            // AUTO's row is in the current language, drawn as the pop-up is; each language's in its own script's font.
            chosenRow = 0;
            Row(0).Show(auto, null, choice == null);
            for (var i = 0; i < languages.Count; i++)
            {
                var chosen = languages[i] == choice;
                var row = Row(i + 1);
                row.Show(languages[i].Name, fonts?.FontOf(languages[i], row.OwnFont), chosen);
                if (chosen)
                {
                    chosenRow = i + 1;
                }
            }

            for (var i = languages.Count + 1; i < rows.Count; i++)
            {
                rows[i].gameObject.SetActive(false);
            }
        }

        public void CloseList()
        {
            if (list.activeSelf)
            {
                card.Hide();
            }
        }

        internal void Bind(ILocalizer localizer, IScriptFonts fonts)
        {
            this.localizer = localizer;
            this.fonts = fonts;
        }

        private void OpenList()
        {
            list.SetActive(true);
            card.Show();
            carousel.Centre(chosenRow);
        }

        // The rows are copied from the template as the list first needs them: as many as there are choices.
        private LanguageRowView Row(int index)
        {
            while (rows.Count <= index)
            {
                var number = rows.Count;
                var row = Instantiate(rowTemplate, rowTemplate.transform.parent);
                row.name = rowTemplate.name + " " + number;
                row.Pressed += () => Pick(number);
                rows.Add(row);
            }

            return rows[index];
        }

        private void Pick(int row)
        {
            Tapped?.Invoke();
            Picked?.Invoke(row);
            CloseList();
        }
    }
}
