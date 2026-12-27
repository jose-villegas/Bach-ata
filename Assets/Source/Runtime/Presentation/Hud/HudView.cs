using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using BachAta.Bosses;
using BachAta.Presentation.Localization;
using BachAta.Simulation;
using Shared.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BachAta.Presentation.Hud
{
    /// <summary>
    /// uGUI view of <see cref="HudModel"/>: applies each change to its widgets, shows the result
    /// screen when the round ends, and the same screen as the start menu before the first round: a
    /// title panel at the top, the scoreboard panel, and the big button at the bottom (START, PLAY
    /// AGAIN or CONTINUE). The board's tabs (<see cref="IScoreboardView"/>, driven by <see cref="Scoreboard"/>)
    /// switch it between the saved runs and the online boards. The board shows the top five; MORE expands its panel over the title into a
    /// scrolling list of every saved run with its kills, time and date, and LESS folds it back.
    /// The cog at the end of the top bar, over every screen, opens the options
    /// pop-up (music and effects volume) over a dithered dim that thickens as it fades in; during a
    /// round it is the pause, PAUSED with RESUME and QUIT TO MENU. The keyboard hint is left out on
    /// phones. Laid out by the editor's MenuBuilder. The canvas renders through the main camera, so it stays inside
    /// the portrait viewport and the game's Bloom makes its bright parts glow. Its own words (the buttons, the
    /// pop-up's title, the board's headings) come from the string tables and are written again when the language
    /// changes. Knows nothing about ECS.
    /// </summary>
    public class HudView : MonoBehaviour, IScoreboardView
    {
        [SerializeField] private TMP_Text scoreText;
        [SerializeField] private TMP_Text bestText;
        [SerializeField] private TMP_Text roundText;
        [SerializeField] private TMP_Text objectiveText;
        [SerializeField] private RectTransform healthFill;
        [SerializeField] private UnityEngine.UI.Image healthFillImage;
        [SerializeField] private RectTransform livesContainer;
        [SerializeField] private UnityEngine.UI.Image lifeIconTemplate;

        [SerializeField] private CanvasGroup resultDialog;

        [Tooltip("The dialog's dim, drawn dithered.")]
        [SerializeField] private UnityEngine.UI.Image resultBackdrop;

        [Tooltip("The dialog's panels and buttons, each opening by its height as the dim dithers in.")]
        [SerializeField] private VerticalReveal[] resultPanels;
        [Tooltip("The score panel's reveal, which MORE and LESS close and open again around the switch.")]
        [SerializeField] private VerticalReveal boardReveal;
        [SerializeField] private UnityEngine.UI.Image startLogo;
        [SerializeField] private UnityEngine.UI.Image titleBacking;
        [SerializeField] private GameObject titleFrame;
        [SerializeField] private TMP_Text resultTitle;
        [SerializeField] private TMP_Text resultDetail;
        [SerializeField] private TMP_Text highScoresText;
        [SerializeField] private UnityEngine.UI.Button playAgainButton;
        [Tooltip("Under the result's big button: back to the start menu, as the pause's QUIT TO MENU.")]
        [SerializeField] private UnityEngine.UI.Button resultQuit;
        [SerializeField] private UnityEngine.UI.Button moreButton;
        [SerializeField] private UnityEngine.UI.ScrollRect boardScroll;
        [SerializeField] private UnityEngine.UI.LayoutElement boardLayout;
        [SerializeField] private UnityEngine.UI.LayoutElement boardPanel;
        [SerializeField] private GameObject[] foldedOnly;
        [SerializeField] private GameObject boardTabs;
        [SerializeField] private UnityEngine.UI.Button worldTab;
        [SerializeField] private UnityEngine.UI.Button countryTab;
        [SerializeField] private UnityEngine.UI.Image countryFlag;
        [SerializeField] private TMP_Text countryCode;
        [SerializeField] private UnityEngine.UI.Button signInButton;
        [SerializeField] private Sprite[] flags;
        [SerializeField] private GameObject hint;
        [SerializeField] private UnityEngine.UI.Button optionsButton;
        [SerializeField] private CanvasGroup optionsPopup;
        [Tooltip("The pop-up's card, opening by its height as the dim dithers in.")]
        [SerializeField] private VerticalReveal optionsCard;
        [SerializeField] private TMP_Text optionsTitle;
        [SerializeField] private UnityEngine.UI.Button optionsDone;
        [SerializeField] private UnityEngine.UI.Button optionsQuit;
        [SerializeField] private UnityEngine.UI.Button optionsDim;
        [SerializeField] private UnityEngine.UI.Slider musicSlider;
        [SerializeField] private UnityEngine.UI.Slider effectsSlider;
        [SerializeField] private UnityEngine.UI.Slider vibrationSlider;

        [SerializeField] private Color healthyColor = new(0.35f, 0.94f, 0.55f);
        [SerializeField] private Color lowHealthColor = new(1f, 0.3f, 0.42f);
        [SerializeField] private Color victoryColor = new(0.35f, 0.94f, 0.55f);
        [SerializeField] private Color gameOverColor = new(1f, 0.3f, 0.42f);
        [SerializeField] private Color newHighScoreColor = new(1f, 0.84f, 0.3f);
        [SerializeField] private Color startColor = new(0.45f, 0.9f, 1f);
        [SerializeField] private Color moreColor = new(0.55f, 0.7f, 0.85f);
        [SerializeField] private Color tabOnColor = new(0.45f, 0.9f, 1f);
        [SerializeField] private Color tabOffColor = new(0.25f, 0.4f, 0.55f);
        [SerializeField] private float blinkInterval = 0.18f;
        [SerializeField, Range(0f, 1f)] private float blinkOffAlpha = 0.15f;
        [SerializeField, Range(0f, 1f)] private float spentLifeAlpha = 0.18f;
        [SerializeField, Min(0.01f)] private float restorePulseSeconds = 0.45f;
        [SerializeField, Min(0f)] private float restorePulseScale = 0.8f;
        [SerializeField, Min(0.01f)] private float optionsFadeSeconds = 0.2f;
        [SerializeField, Min(0.01f)] private float resultFadeSeconds = 0.35f;
        [SerializeField, Min(1)] private int foldedRows = 5;

        private readonly List<UnityEngine.UI.Image> lifeIcons = new();
        private readonly StringBuilder board = new();
        private readonly List<HighScoreRow> onlineRows = new();

        private HudModel model;
        private ILocalizer localizer;
        private bool starting;
        private bool pausing;
        private int pulsingLife = -1;
        private float pulseStarted;
        private TMP_Text buttonLabel;
        private TMP_Text doneLabel;
        private TMP_Text moreLabel;
        private bool optionsOpen;
        private bool resultShown;
        private float resultFade;
        private bool expanded;
        private bool switching;
        private BoardTab shownTab;
        private string onlineHeading = string.Empty;
        private string onlineLine;
        private int onlinePlayerRow = -1;

        internal event Action PlayAgainClicked;

        internal event Action<BossGoal> StartClicked;

        internal event Action<float> MusicVolumeChanged;

        internal event Action<float> EffectsVolumeChanged;

        internal event Action<float> VibrationChanged;

        /// <summary>The cog was pressed; the presenter opens the pop-up as options or as the pause.</summary>
        internal event Action OptionsClicked;

        internal event Action OptionsClosed;

        internal event Action QuitClicked;

        /// <summary>Any button in the HUD was pressed, for the tap sound.</summary>
        internal event Action Tapped;

        public event Action<BoardTab> TabChosen;

        public event Action SignInPressed;

        /// <summary>The start menu is up.</summary>
        internal bool Starting => starting;

        /// <summary>The options pop-up is open (or still fading out), so Enter doesn't reach the screen behind it.</summary>
        internal bool OptionsOpen => optionsOpen || optionsPopup.alpha > 0f;

        /// <summary>The pop-up is open, not counting its fade out.</summary>
        internal bool OptionsShown => optionsOpen;

        private void Awake()
        {
            GetComponent<Canvas>().worldCamera = Camera.main;
            buttonLabel = playAgainButton.GetComponentInChildren<TMP_Text>();
            playAgainButton.onClick.AddListener(OnButtonClicked);
            foreach (var button in GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                button.onClick.AddListener(() => Tapped?.Invoke());
            }

            doneLabel = optionsDone.GetComponentInChildren<TMP_Text>();
            moreLabel = moreButton.GetComponentInChildren<TMP_Text>();
            moreButton.onClick.AddListener(SwitchBoard);
            boardReveal.Closed += OnBoardClosed;
            worldTab.onClick.AddListener(() => TabChosen?.Invoke(BoardTab.World));
            countryTab.onClick.AddListener(() => TabChosen?.Invoke(BoardTab.Country));
            signInButton.onClick.AddListener(() => SignInPressed?.Invoke());
            optionsButton.onClick.AddListener(() => OptionsClicked?.Invoke());
            optionsDone.onClick.AddListener(CloseOptions);
            optionsDim.onClick.AddListener(CloseOptions);
            optionsQuit.onClick.AddListener(OnQuitClicked);
            resultQuit.onClick.AddListener(OnQuitClicked);
            musicSlider.onValueChanged.AddListener(value => MusicVolumeChanged?.Invoke(value));
            effectsSlider.onValueChanged.AddListener(value => EffectsVolumeChanged?.Invoke(value));
            vibrationSlider.onValueChanged.AddListener(value => VibrationChanged?.Invoke(value));

            // A phone has no keyboard to press Enter on.
            hint.SetActive(!Application.isMobilePlatform);
            SetOptionsAlpha(0f);
            ShowResult(false);
        }

        private void Update()
        {
            Blink();
            Pulse();
            FadeOptions();
            FadeResult();
        }

        private void OnDestroy()
        {
            if (model != null)
            {
                model.PropertyChanged -= OnModelChanged;
            }

            if (localizer != null)
            {
                localizer.LanguageChanged -= OnLanguageChanged;
            }
        }

        public void ShowTabs(bool online, string country)
        {
            boardTabs.SetActive(online);
            var hasCountry = !string.IsNullOrEmpty(country);
            countryTab.gameObject.SetActive(hasCountry);
            countryCode.SetText(country ?? string.Empty);
            countryFlag.sprite = hasCountry ? Flag(country) : null;
            countryFlag.enabled = countryFlag.sprite != null;
        }

        public void SelectTab(BoardTab tab)
        {
            shownTab = tab;
            Mark(worldTab, tab == BoardTab.World);
            Mark(countryTab, tab == BoardTab.Country);
            if (tab == BoardTab.Local)
            {
                signInButton.gameObject.SetActive(false);
            }

            RefreshBoard();
        }

        public void ShowOnlineRows(string heading, IReadOnlyList<HighScoreRow> rows, int playerRow)
        {
            onlineHeading = heading;
            onlineLine = null;
            onlineRows.Clear();
            onlineRows.AddRange(rows);
            onlinePlayerRow = playerRow;
            signInButton.gameObject.SetActive(false);
            RefreshBoard();
        }

        public void ShowOnlineLine(string heading, string line, bool offerSignIn)
        {
            onlineHeading = heading;
            onlineLine = line;
            onlineRows.Clear();
            onlinePlayerRow = -1;
            signInButton.gameObject.SetActive(offerSignIn);
            RefreshBoard();
        }

        internal void Bind(HudModel hudModel, ILocalizer hudLocalizer)
        {
            model = hudModel;
            model.PropertyChanged += OnModelChanged;
            localizer = hudLocalizer;
            localizer.LanguageChanged += OnLanguageChanged;
            moreLabel.SetText(localizer.Get(LocalizationKeys.Board.More));
            lifeIconTemplate.gameObject.SetActive(false);
        }

        /// <summary>One icon per starting life; spent lives stay as faded slots.</summary>
        internal void SetStartingLives(int startingLives)
        {
            while (lifeIcons.Count < startingLives)
            {
                var icon = Instantiate(lifeIconTemplate, livesContainer);
                icon.gameObject.SetActive(true);
                lifeIcons.Add(icon);
            }

            RefreshLives();
        }

        /// <summary>The result screen as the start menu: the game's name, the saved board and START.</summary>
        internal void ShowStart(float musicVolume, float effectsVolume)
        {
            starting = true;
            resultQuit.gameObject.SetActive(false);
            WriteStart();
            resultTitle.color = startColor;
            resultDetail.SetText(string.Empty);
            musicSlider.SetValueWithoutNotify(musicVolume);
            effectsSlider.SetValueWithoutNotify(effectsVolume);
            ShowResult(true);
        }

        /// <summary>The VIBRATION row at the player's intensity, or hidden where the device can't vibrate.</summary>
        internal void ShowVibration(bool supported, float intensity)
        {
            vibrationSlider.transform.parent.gameObject.SetActive(supported);
            vibrationSlider.SetValueWithoutNotify(intensity);
        }

        /// <summary>Starts from the start menu as its button does; false while it can't be pressed.</summary>
        internal bool StartRun(BossGoal goal)
        {
            if (!starting || !resultDialog.interactable || OptionsOpen)
            {
                return false;
            }

            StartClicked?.Invoke(goal);
            return true;
        }

        internal void HideStart()
        {
            // The label stays START while the dialog dithers out; RefreshResult writes the next one.
            starting = false;
            CloseOptions();
            ShowResult(false);
        }

        private void OnModelChanged(object sender, PropertyChangedEventArgs args)
        {
            switch (args.PropertyName)
            {
                case nameof(HudModel.ScoreText):
                    scoreText.SetText(model.ScoreText);
                    break;
                case nameof(HudModel.BestText):
                    bestText.SetText(model.BestText);
                    break;
                case nameof(HudModel.HighScoreRows):
                    RefreshBoard();
                    break;
                case nameof(HudModel.RoundText):
                    roundText.SetText(model.RoundText);
                    break;
                case nameof(HudModel.ObjectiveText):
                    objectiveText.SetText(model.ObjectiveText);
                    break;
                case nameof(HudModel.HealthFraction):
                    healthFill.anchorMax = new Vector2(model.HealthFraction, 1f);
                    break;
                case nameof(HudModel.IsHealthLow):
                    healthFillImage.color = model.IsHealthLow ? lowHealthColor : healthyColor;
                    healthFillImage.canvasRenderer.SetAlpha(1f);
                    break;
                case nameof(HudModel.Lives):
                    RefreshLives();
                    break;
                case nameof(HudModel.RestoredLife):
                    pulsingLife = model.RestoredLife;
                    pulseStarted = Time.unscaledTime;
                    break;
                case nameof(HudModel.Phase):
                    RefreshResult();
                    break;
            }
        }

        // The model has written its lines again already (it listened first); these are the view's own words.
        private void OnLanguageChanged(Language language)
        {
            if (starting)
            {
                WriteStart();
            }

            WriteOptions();
            moreLabel.SetText(localizer.Get(expanded ? LocalizationKeys.Board.Less : LocalizationKeys.Board.More));
            RefreshResult();
            RefreshBoard();
        }

        private void WriteStart()
        {
            // The sprite is named for the title it draws. A translated title keeps its own lettering.
            var title = localizer.Get(LocalizationKeys.Game.Title);
            ShowLogo(startLogo.sprite != null && startLogo.sprite.name == title);
            resultTitle.SetText(title);
            buttonLabel.SetText(localizer.Get(LocalizationKeys.Menu.Start));
        }

        private void ShowLogo(bool visible)
        {
            startLogo.gameObject.SetActive(visible);
            titleBacking.enabled = !visible;
            titleFrame.SetActive(!visible);
            resultTitle.gameObject.SetActive(!visible);
            resultDetail.gameObject.SetActive(!visible);
        }

        private void WriteOptions()
        {
            optionsTitle.SetText(localizer.Get(pausing ? LocalizationKeys.Options.Paused : LocalizationKeys.Options.Title));
            doneLabel.SetText(localizer.Get(pausing ? LocalizationKeys.Options.Resume : LocalizationKeys.Options.Done));
        }

        private void OnButtonClicked()
        {
            if (starting)
            {
                StartClicked?.Invoke(BossGoal.None);
            }
            else
            {
                PlayAgainClicked?.Invoke();
            }
        }

        /// <summary>
        /// Opens the pop-up: as the pause mid-round (PAUSED, RESUME, QUIT TO MENU, the only way out
        /// of a run short of losing it), else as the options.
        /// </summary>
        internal void OpenOptions(bool asPause)
        {
            if (optionsOpen)
            {
                return;
            }

            pausing = asPause;
            WriteOptions();
            optionsQuit.gameObject.SetActive(pausing);
            optionsOpen = true;
            optionsPopup.interactable = true;
            optionsPopup.blocksRaycasts = true;
            optionsCard.Show();
            Select(optionsDone);
        }

        internal void CloseOptions()
        {
            if (!optionsOpen)
            {
                return;
            }

            optionsOpen = false;
            optionsPopup.interactable = false;
            optionsPopup.blocksRaycasts = false;
            optionsCard.Hide();

            // Back in play nothing stays selected, or Space (fire) would press the cog again.
            if (resultDialog.interactable)
            {
                Select(playAgainButton);
            }
            else if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            OptionsClosed?.Invoke();
        }

        private void OnQuitClicked()
        {
            QuitClicked?.Invoke();
            CloseOptions();
        }

        // The alpha drives the dim's dither, so the dots thicken in and thin out rather than blend.
        private void FadeOptions()
        {
            var target = optionsOpen ? 1f : 0f;
            if (!Mathf.Approximately(optionsPopup.alpha, target))
            {
                SetOptionsAlpha(Mathf.MoveTowards(optionsPopup.alpha, target, Time.unscaledDeltaTime / optionsFadeSeconds));
            }
        }

        private void SetOptionsAlpha(float alpha)
        {
            optionsPopup.alpha = alpha;
            optionsPopup.interactable = optionsOpen;
            optionsPopup.blocksRaycasts = optionsOpen;
        }

        private static void Select(UnityEngine.UI.Selectable selectable)
        {
            // Selected, so keyboard/gamepad submit works without touching the mouse.
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
            }
        }

        private void RefreshLives()
        {
            for (var i = 0; i < lifeIcons.Count; i++)
            {
                lifeIcons[i].canvasRenderer.SetAlpha(i < model.Lives ? 1f : spentLifeAlpha);
            }
        }

        // A new life's icon pops and settles, so the bar dropping to a third reads as a gain, not a hit.
        private void Pulse()
        {
            if (pulsingLife < 0 || pulsingLife >= lifeIcons.Count)
            {
                return;
            }

            var progress = (Time.unscaledTime - pulseStarted) / restorePulseSeconds;
            var scale = progress >= 1f ? 1f : 1f + restorePulseScale * (1f - progress) * (1f - progress);
            lifeIcons[pulsingLife].rectTransform.localScale = Vector3.one * scale;
            if (progress >= 1f)
            {
                pulsingLife = -1;
            }
        }

        private void RefreshResult()
        {
            // The start screen owns the dialog until the round begins.
            if (starting)
            {
                return;
            }

            // Keep the opening artwork in place while the start menu collapses.
            if (!model.Phase.IsRoundOver())
            {
                ShowResult(false);
                return;
            }

            ShowLogo(false);
            resultQuit.gameObject.SetActive(true);
            resultTitle.SetText(model.ResultTitle);
            resultTitle.color = model.Phase == GamePhase.Victory ? victoryColor : gameOverColor;
            buttonLabel.SetText(localizer.Get(model.Phase == GamePhase.Victory ? LocalizationKeys.Menu.Continue : LocalizationKeys.Menu.PlayAgain));
            resultDetail.SetText(model.ResultDetail);
            ShowResult(true);
        }

        // Built once per board change. <pos> tags line the columns up in a proportional font.
        private void RefreshBoard()
        {
            if (model == null)
            {
                return;
            }

            var highlight = "#" + ColorUtility.ToHtmlStringRGB(newHighScoreColor);
            board.Clear();
            if (shownTab == BoardTab.Local)
            {
                board.Append(model.NewHighScoreRank == 0
                    ? "<align=center><b><color=" + highlight + ">" + localizer.Get(LocalizationKeys.Board.NewHighScore) + "</color></b></align>"
                    : "<align=center><b>" + localizer.Get(LocalizationKeys.Board.Title) + "</b></align>");
                AppendRows(model.HighScoreRows, model.NewHighScoreRank, localizer.Get(LocalizationKeys.Board.NoSavedScores), highlight);
            }
            else
            {
                board.Append("<align=center><b>").Append(onlineHeading).Append("</b></align>");
                if (onlineLine != null)
                {
                    board.Append("\n<align=center>").Append(onlineLine).Append("</align>");
                }
                else
                {
                    AppendRows(onlineRows, onlinePlayerRow, localizer.Get(LocalizationKeys.Board.Empty), highlight);
                }
            }

            highScoresText.SetText(board);
            FitBoard();
        }

        // Folded, the top rows; a marked row below them (a new high score, the player's place) still shows, under a gap.
        private void AppendRows(IReadOnlyList<HighScoreRow> rows, int marked, string empty, string highlight)
        {
            if (rows.Count == 0)
            {
                board.Append("\n<align=center>").Append(empty).Append("</align>");
                return;
            }

            var shown = expanded ? rows.Count : Mathf.Min(rows.Count, foldedRows);
            for (var i = 0; i < shown; i++)
            {
                AppendRow(rows[i], i == marked, highlight);
            }

            if (marked >= shown && marked < rows.Count)
            {
                board.Append("\n<align=center>...</align>");
                AppendRow(rows[marked], true, highlight);
            }
        }

        private void AppendRow(in HighScoreRow row, bool marked, string highlight)
        {
            board.Append('\n');
            if (marked)
            {
                board.Append("<color=").Append(highlight).Append('>');
            }

            board.Append("<pos=8%>").Append(row.Rank)
                .Append("<pos=22%>").Append(row.Score)
                .Append("<pos=62%>").Append(row.Detail);
            if (marked)
            {
                board.Append("</color>");
            }

            if (expanded && row.More.Length > 0)
            {
                // Under the rank, not the score: kills, time and a date run longer than the score and result columns.
                board.Append("\n<size=80%><color=#").Append(ColorUtility.ToHtmlStringRGB(moreColor)).Append("><pos=8%>")
                    .Append(row.More).Append("</color></size>");
            }
        }

        private void Mark(UnityEngine.UI.Button tab, bool on)
        {
            tab.targetGraphic.color = on ? tabOnColor : tabOffColor;
            var label = tab.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                label.color = on ? tabOnColor : tabOffColor;
            }
        }

        private Sprite Flag(string country)
        {
            foreach (var flag in flags)
            {
                if (flag != null && string.Equals(flag.name, country, StringComparison.OrdinalIgnoreCase))
                {
                    return flag;
                }
            }

            return null;
        }

        // MORE and LESS switch the board as a CRT does: it collapses to its line (the title with it, on MORE), the
        // layout changes while it is a line, and it opens again at its new size, the title too on LESS.
        private void SwitchBoard()
        {
            if (switching)
            {
                return;
            }

            switching = true;
            boardReveal.Hide();
            if (!expanded)
            {
                RevealFolded(false);
            }
        }

        private void OnBoardClosed()
        {
            if (!switching)
            {
                // The dialog closed over an expanded board: it is folded for the next time, out of sight.
                if (!resultShown && expanded)
                {
                    SetExpanded(false);
                }

                return;
            }

            switching = false;
            SetExpanded(!expanded);
            boardReveal.Show();
            if (!expanded)
            {
                RevealFolded(true);
            }
        }

        private void RevealFolded(bool show)
        {
            foreach (var folded in foldedOnly)
            {
                if (!folded.TryGetComponent<VerticalReveal>(out var reveal))
                {
                    continue;
                }

                if (show)
                {
                    reveal.Show();
                }
                else
                {
                    reveal.Hide();
                }
            }
        }

        /// <summary>MORE spreads the board over the title, down to the button, and lists every run; LESS folds it back.</summary>
        private void SetExpanded(bool value)
        {
            expanded = value;
            foreach (var folded in foldedOnly)
            {
                folded.SetActive(!expanded);
            }

            moreLabel.SetText(localizer.Get(expanded ? LocalizationKeys.Board.Less : LocalizationKeys.Board.More));
            boardPanel.flexibleHeight = expanded ? 1f : 0f;
            boardScroll.vertical = expanded;
            RefreshBoard();

            // To the list's top. Not through verticalNormalizedPosition: that works from the viewport's size before
            // the layout has given it its new one, which left the folded list scrolled out of its window. The list
            // hangs from the viewport's top edge, so its top is at 0 whatever the layout makes of the viewport.
            boardScroll.StopMovement();
            boardScroll.content.anchoredPosition = Vector2.zero;
        }

        // Folded, the list is exactly as tall as its rows; expanded, it takes the panel and scrolls.
        private void FitBoard()
        {
            if (expanded)
            {
                boardLayout.preferredHeight = -1f;
                boardLayout.flexibleHeight = 1f;
                return;
            }

            highScoresText.ForceMeshUpdate();
            boardLayout.preferredHeight = highScoresText.preferredHeight;
            boardLayout.flexibleHeight = 0f;
        }

        private void ShowResult(bool visible)
        {
            resultShown = visible;
            switching = false;
            resultDialog.interactable = visible;
            resultDialog.blocksRaycasts = visible;
            foreach (var panel in resultPanels)
            {
                if (visible)
                {
                    panel.Show();
                }
                else
                {
                    panel.Hide();
                }
            }

            if (visible)
            {
                ApplyResultFade();
                Select(playAgainButton);
            }
        }

        // The dialog's dim dithers in and out like the options dim, its dots thickening and thinning
        // rather than blending, while its panels open and close by their height.
        private void FadeResult()
        {
            var target = resultShown ? 1f : 0f;
            if (!Mathf.Approximately(resultFade, target))
            {
                resultFade = Mathf.MoveTowards(resultFade, target, Time.unscaledDeltaTime / resultFadeSeconds);
                ApplyResultFade();
            }
        }

        private void ApplyResultFade()
        {
            resultBackdrop.canvasRenderer.SetAlpha(resultFade);
            startLogo.canvasRenderer.SetAlpha(resultFade);
            resultDialog.alpha = resultFade > 0f || resultShown ? 1f : 0f;
        }

        // CanvasRenderer alpha changes the draw without rebuilding the canvas mesh.
        private void Blink()
        {
            if (model == null || !model.IsHealthLow)
            {
                return;
            }

            var on = Mathf.Repeat(Time.unscaledTime, blinkInterval * 2f) < blinkInterval;
            healthFillImage.canvasRenderer.SetAlpha(on ? 1f : blinkOffAlpha);
        }
    }
}
