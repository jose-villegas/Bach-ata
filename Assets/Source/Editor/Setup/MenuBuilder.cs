using System.Collections.Generic;
using System.IO;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Vibration;
using Shared.Leaderboards;
using TMPro;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace BachAta.Editor.Setup
{
    /// <summary>
    /// Lays out the HUD's menu screens in Hud.prefab: the start menu and the result screen share one
    /// stack (a title panel at the top, the scoreboard panel with its tabs, scrolling list, SIGN IN and MORE, the big
    /// button, the keyboard hint); the
    /// cog at the end of the top bar, over every screen, with the lives moved over for it; and the
    /// options pop-up (its dithered dim and a card with the volumes, the language, DONE and QUIT TO MENU) over all
    /// of it, with the language list over that (<c>MenuBuilder.Language.cs</c>). Moves the prefab's
    /// own title, board text, button, hint and volume rows into place rather than making new ones, so
    /// <see cref="HudView"/> keeps its references, and finds what an earlier run built, so it can run
    /// again after a change: <c>unity command bachata_build_menu</c>.
    /// </summary>
    internal static partial class MenuBuilder
    {
        internal const string HudPath = "Assets/UI/Hud/Hud.prefab";
        private const string FramePath = "Assets/Art/UI/Frame.png";
        private const string LogoPath = "Assets/Art/UI/Bach-ata.png";
        private const string LogoMaterialPath = "Assets/Art/UI/UITitleCharge.mat";
        private const string CogPath = "Assets/Art/UI/Cog.png";
        private const string GlowPath = "Assets/Art/UI/UIGlow.mat";
        private const string DitherPath = "Assets/Art/UI/UIDither.mat";
        private const string DitherShader = "BachAta/UIDither";
        private const string RimPath = "Assets/Art/UI/UINeonRim.mat";
        private const string RimShader = "BachAta/UINeonRim";
        private const string FlagsFolder = "Assets/Art/UI/Flags";
        private const string SettingsPath = "Assets/Settings/LeaderboardSettings.asset";
        private const float TabHeight = 48f;
        private const float TabFontSize = 16f;
        private const float Margin = 30f;
        private const float CogSize = 44f;
        private const float CardButtonHeight = 52f;
        private const float SliderBar = 12f;
        private const float KnobWidth = 24f;
        private const float KnobHeight = 36f;

        // Room above the title panel on the folded screen, below the HUD's rows.
        private const float LeadHeight = 64f;
        private const string ResultQuitName = "ResultQuitButton";

        // The result's panels and buttons that open by their height; the gaps between them have nothing to show.
        private static readonly string[] ResultRevealed = { "TitlePanel", "ScorePanel", "PlayAgainButton", ResultQuitName, "Hint" };
        private static readonly Color PanelColor = new(0.02f, 0.031f, 0.078f, 0.9f);
        private static readonly Color CardColor = new(0.02f, 0.031f, 0.078f, 1f);
        private static readonly Color FrameColor = new(0.2f, 0.75f, 1f, 1f);
        private static readonly Color DimColor = new(0.008f, 0.012f, 0.03f, 0.85f);
        private static readonly Color HeadingColor = new(0.45f, 0.9f, 1f, 1f);

        [CliCommand("bachata_build_menu", "Lay out the HUD's start menu, result screen and options pop-up in Hud.prefab.")]
        public static object BuildCommand()
        {
            Build();
            return "Hud.prefab menu laid out";
        }

        internal static void Build()
        {
            var style = new Style
            {
                Frame = AssetDatabase.LoadAssetAtPath<Sprite>(FramePath),
                Cog = AssetDatabase.LoadAssetAtPath<Sprite>(CogPath),
                Glow = AssetDatabase.LoadAssetAtPath<Material>(GlowPath),
                Dither = MaterialAt(DitherPath, DitherShader),
                Rim = MaterialAt(RimPath, RimShader),
            };

            var root = PrefabUtility.LoadPrefabContents(HudPath);
            try
            {
                var safeArea = root.transform.Find("SafeArea");
                var dialog = safeArea.Find("ResultDialog");
                var title = Descendant<TMP_Text>(dialog, "Title");
                var detail = Descendant<TMP_Text>(dialog, "Detail");
                var board = Descendant<TMP_Text>(dialog, "HighScores");
                var button = Descendant<Button>(dialog, "PlayAgainButton");
                var hint = Descendant<TMP_Text>(dialog, "Hint");
                var volume = Descendant<RectTransform>(safeArea, "Volume");
                var vibration = VibrationRow(volume);
                style.Font = title.font;

                var stack = Stack(dialog);
                var lead = Gap(stack, "Lead", 0);
                lead.preferredHeight = LeadHeight;
                lead.flexibleHeight = 0f;
                var heading = TitlePanel(stack, style, title, detail);
                StartLogo(root.GetComponent<HudView>(), heading);
                Gap(stack, "Above", 2);
                ScorePanel(stack, style, board, button);
                Gap(stack, "Below", 4);
                PlaceButton(stack, button);
                var quit = ResultQuitButton(stack, style, button);
                PlaceHint(stack, hint);
                var cog = CogButton(safeArea, style);
                var popup = OptionsPopup(safeArea, style, volume, button);
                var language = LanguageRow(popup.transform, style, volume, button);
                // Last: the button is the template the other buttons were copied from, hollow.
                Backed(button, style);

                var old = dialog.Find("Card");
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }

                Wire(root.GetComponent<HudView>(), hint.gameObject, cog, popup, quit);
                WireDither(root.GetComponent<HudView>(), dialog, stack, style);
                WireReveals(root.GetComponent<HudView>(), popup.transform, stack);
                WireBoard(root.GetComponent<HudView>(), stack);
                WireLeaderboards(root, stack);
                WireLanguage(root, language);
                WireVibration(root, vibration);
                Rims(root, style);
                LabelSources.TagHud(root);
                PrefabUtility.SaveAsPrefabAsset(root, HudPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static RectTransform Stack(Transform dialog)
        {
            var stack = Child(dialog, "Screen");
            Stretch(stack);
            var layout = Ensure<VerticalLayoutGroup>(stack.gameObject);
            // Clear of the HUD's score, health and round rows at the top.
            layout.padding = new RectOffset((int)Margin, (int)Margin, 112, 48);
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            stack.SetSiblingIndex(0);
            return stack;
        }

        private static RectTransform TitlePanel(RectTransform stack, Style style, TMP_Text title, TMP_Text detail)
        {
            var panel = Panel(stack, "TitlePanel", style);
            panel.SetSiblingIndex(1);
            var layout = Ensure<VerticalLayoutGroup>(panel.gameObject);
            layout.padding = new RectOffset(20, 20, 18, 18);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            title.transform.SetParent(panel, false);
            detail.transform.SetParent(panel, false);
            title.alignment = TextAlignmentOptions.Center;
            detail.alignment = TextAlignmentOptions.Center;
            return panel;
        }

        private static void StartLogo(HudView view, RectTransform panel)
        {
            var logo = Ensure<Image>(Child(panel, "StartLogo").gameObject);
            logo.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
            logo.preserveAspect = true;
            logo.raycastTarget = false;
            logo.material = MaterialAt(LogoMaterialPath, "BachAta/UITitleCharge");
            logo.color = Color.white;
            Ensure<LayoutElement>(logo.gameObject).preferredHeight = 140f;
            logo.gameObject.SetActive(false);

            var serialized = new SerializedObject(view);
            serialized.FindProperty("startLogo").objectReferenceValue = logo;
            serialized.FindProperty("titleBacking").objectReferenceValue = panel.GetComponent<Image>();
            serialized.FindProperty("titleFrame").objectReferenceValue = panel.Find("Frame").gameObject;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // At the right end of the top bar, the lives moved left to make room. A sibling after the
        // result screen rather than inside the bar, so it stays above the menus and works on each.
        private static Button CogButton(Transform safeArea, Style style)
        {
            var bar = (RectTransform)safeArea.Find("TopBar");
            var lives = (RectTransform)bar.Find("Lives");
            lives.offsetMax = new Vector2(-(CogSize + 8f), lives.offsetMax.y);

            var cog = Child(safeArea, "OptionsButton");
            cog.anchorMin = cog.anchorMax = new Vector2(1f, bar.anchorMax.y);
            cog.pivot = new Vector2(1f, bar.pivot.y);
            cog.anchoredPosition = new Vector2(bar.offsetMax.x, bar.anchoredPosition.y);
            cog.sizeDelta = new Vector2(CogSize, CogSize);
            cog.SetSiblingIndex(safeArea.Find("ResultDialog").GetSiblingIndex() + 1);
            var image = Ensure<Image>(cog.gameObject);
            image.sprite = style.Cog;
            image.material = style.Glow;
            image.color = FrameColor;
            var button = Ensure<Button>(cog.gameObject);
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private static void ScorePanel(RectTransform stack, Style style, TMP_Text board, Button template)
        {
            var panel = Panel(stack, "ScorePanel", style);
            panel.SetSiblingIndex(3);
            Ensure<LayoutElement>(panel.gameObject).flexibleHeight = 0f;
            var layout = Ensure<VerticalLayoutGroup>(panel.gameObject);
            layout.padding = new RectOffset(20, 20, 16, 16);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Tabs(panel, template);
            BoardScroll(panel, board);
            PanelButton(panel, template, "SignInButton", 3, "SIGN IN").gameObject.SetActive(false);
            PanelButton(panel, template, "MoreButton", 4, "MORE");
        }

        // WORLD and the country's flag with its code; HudView hides the row where there is no online board.
        private static void Tabs(RectTransform panel, Button template)
        {
            var tabs = Child(panel, "Tabs");
            tabs.SetSiblingIndex(1);
            // Fixed: the expanded panel's spare height goes to the list, not the tabs.
            var height = Ensure<LayoutElement>(tabs.gameObject);
            height.minHeight = TabHeight;
            height.preferredHeight = TabHeight;
            height.flexibleHeight = 0f;
            var row = Ensure<HorizontalLayoutGroup>(tabs.gameObject);
            row.spacing = 8f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = true;
            row.childForceExpandHeight = true;

            var local = tabs.Find("LocalTab");
            if (local != null)
            {
                Object.DestroyImmediate(local.gameObject);
            }

            Tab(tabs, template, "WorldTab", 0, "WORLD");
            var country = Tab(tabs, template, "CountryTab", 1, string.Empty);
            var flag = Child(country, "Flag");
            flag.anchorMin = flag.anchorMax = flag.pivot = new Vector2(0f, 0.5f);
            flag.anchoredPosition = new Vector2(14f, 0f);
            flag.sizeDelta = new Vector2(32f, 24f);
            var image = Ensure<Image>(flag.gameObject);
            image.preserveAspect = true;
            image.raycastTarget = false;
            var code = (RectTransform)country.GetComponentInChildren<TMP_Text>().transform;
            code.offsetMin = new Vector2(46f, code.offsetMin.y);
        }

        private static RectTransform Tab(RectTransform tabs, Button template, string name, int index, string text)
        {
            var tab = tabs.Find(name);
            if (tab == null)
            {
                tab = Object.Instantiate(template.gameObject, tabs, false).transform;
                tab.name = name;
            }

            tab.SetSiblingIndex(index);
            var element = Ensure<LayoutElement>(tab.gameObject);
            element.preferredHeight = -1f;
            element.flexibleWidth = 1f;
            var label = tab.GetComponentInChildren<TMP_Text>();
            label.fontSize = TabFontSize;
            label.SetText(text);
            return (RectTransform)tab;
        }

        private static Button PanelButton(RectTransform panel, Button template, string name, int index, string text)
        {
            var button = panel.Find(name);
            if (button == null)
            {
                button = Object.Instantiate(template.gameObject, panel, false).transform;
                button.name = name;
            }

            button.SetSiblingIndex(index);
            var element = Ensure<LayoutElement>(button.gameObject);
            element.preferredHeight = 48f;
            element.flexibleHeight = 0f;
            var label = button.GetComponentInChildren<TMP_Text>();
            label.fontSize = 18f;
            label.SetText(text);
            return button.GetComponent<Button>();
        }

        // The board text is the scroll's content, sized to its rows; HudView sets the scroll's height.
        private static void BoardScroll(RectTransform panel, TMP_Text board)
        {
            var scroll = Child(panel, "BoardScroll");
            scroll.SetSiblingIndex(2);
            Ensure<LayoutElement>(scroll.gameObject).flexibleHeight = 0f;

            var viewport = Child(scroll, "Viewport");
            Stretch(viewport);
            Ensure<RectMask2D>(viewport.gameObject);
            // Clear but hit, so a drag anywhere in the list scrolls it, not only on the text.
            var catcher = Ensure<Image>(viewport.gameObject);
            catcher.color = Color.clear;

            var content = (RectTransform)board.transform;
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            Ensure<ContentSizeFitter>(board.gameObject).verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            board.alignment = TextAlignmentOptions.TopLeft;
            // Its rows never wrap, so its height doesn't wait on the panel's width: HudView fits the folded list to it.
            board.textWrappingMode = TextWrappingModes.NoWrap;

            var rect = Ensure<ScrollRect>(scroll.gameObject);
            rect.viewport = viewport;
            rect.content = content;
            rect.horizontal = false;
            rect.vertical = false;
            rect.movementType = ScrollRect.MovementType.Clamped;
            rect.scrollSensitivity = 30f;
        }

        // Empty room; flexible gaps split what the panels leave over, so the board sits midway between the title and the button.
        private static LayoutElement Gap(RectTransform stack, string name, int index)
        {
            var gap = Child(stack, name);
            gap.SetSiblingIndex(index);
            var element = Ensure<LayoutElement>(gap.gameObject);
            element.flexibleHeight = 1f;
            element.minHeight = 0f;
            return element;
        }

        private static void PlaceButton(RectTransform stack, Button button)
        {
            button.transform.SetParent(stack, false);
            button.transform.SetSiblingIndex(5);
            var element = Ensure<LayoutElement>(button.gameObject);
            element.preferredHeight = 88f;
            element.flexibleHeight = 0f;
            button.GetComponentInChildren<TMP_Text>().fontSize = 34f;
        }

        // Under PLAY AGAIN on the result screen, the size of the pop-up's buttons: back to the start menu.
        private static Button ResultQuitButton(RectTransform stack, Style style, Button template)
        {
            var quit = stack.Find(ResultQuitName);
            if (quit == null)
            {
                quit = Object.Instantiate(template.gameObject, stack, false).transform;
                quit.name = ResultQuitName;
            }

            ButtonInCard(quit, style, 6, "QUIT TO MENU");
            Ensure<LayoutElement>(quit.gameObject).flexibleHeight = 0f;
            return quit.GetComponent<Button>();
        }

        private static void PlaceHint(RectTransform stack, TMP_Text hint)
        {
            hint.transform.SetParent(stack, false);
            hint.transform.SetSiblingIndex(7);
            hint.alignment = TextAlignmentOptions.Center;
            Ensure<LayoutElement>(hint.gameObject).preferredHeight = 22f;
        }

        private static CanvasGroup OptionsPopup(Transform safeArea, Style style, RectTransform volume, Button template)
        {
            var old = safeArea.Find("ResultDialog/OptionsPopup");
            if (old != null)
            {
                old.SetParent(safeArea, false);
            }

            var popup = Child(safeArea, "OptionsPopup");
            Stretch(popup);
            popup.SetAsLastSibling();
            var group = Ensure<CanvasGroup>(popup.gameObject);
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var dim = Child(popup, "Dim");
            Stretch(dim);
            dim.SetSiblingIndex(0);
            var dimImage = Ensure<Image>(dim.gameObject);
            dimImage.material = style.Dither;
            dimImage.color = DimColor;
            var dimButton = Ensure<Button>(dim.gameObject);
            dimButton.transition = Selectable.Transition.None;
            dimButton.navigation = new Navigation { mode = Navigation.Mode.None };

            var card = Panel(popup, "OptionsCard", style);
            card.SetSiblingIndex(1);
            // Solid, so the board behind never shows through the volumes while the dim fades in.
            card.GetComponent<Image>().color = CardColor;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(420f, 0f);
            var fitter = Ensure<ContentSizeFitter>(card.gameObject);
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var layout = Ensure<VerticalLayoutGroup>(card.gameObject);
            layout.padding = new RectOffset(24, 24, 20, 22);
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var heading = Child(card, "OptionsTitle");
            heading.SetSiblingIndex(1);
            var text = Ensure<TextMeshProUGUI>(heading.gameObject);
            text.font = style.Font;
            text.fontSize = 30f;
            text.color = HeadingColor;
            text.alignment = TextAlignmentOptions.Center;
            text.SetText("OPTIONS");

            volume.SetParent(card, false);
            volume.SetSiblingIndex(2);
            volume.gameObject.SetActive(true);
            foreach (var slider in volume.GetComponentsInChildren<Slider>(true))
            {
                TouchSlider(slider);
            }

            var done = card.Find("DoneButton");
            if (done == null)
            {
                done = Object.Instantiate(template.gameObject, card, false).transform;
                done.name = "DoneButton";
            }

            ButtonInCard(done, style, 3, "DONE");

            var quit = card.Find("QuitButton");
            if (quit == null)
            {
                quit = Object.Instantiate(template.gameObject, card, false).transform;
                quit.name = "QuitButton";
            }

            ButtonInCard(quit, style, 4, "QUIT TO MENU");
            return group;
        }

        private static void ButtonInCard(Transform button, Style style, int index, string text)
        {
            Hollow(button, style);
            button.SetSiblingIndex(index);
            Ensure<LayoutElement>(button.gameObject).preferredHeight = CardButtonHeight;
            var label = button.GetComponentInChildren<TMP_Text>();
            label.fontSize = 22f;
            label.SetText(text);
        }

        private static void Wire(HudView view, GameObject hint, Button cog, CanvasGroup popup, Button resultQuit)
        {
            var serialized = new SerializedObject(view);
            serialized.FindProperty("hint").objectReferenceValue = hint;
            serialized.FindProperty("resultQuit").objectReferenceValue = resultQuit;
            serialized.FindProperty("optionsButton").objectReferenceValue = cog;
            serialized.FindProperty("optionsPopup").objectReferenceValue = popup;
            serialized.FindProperty("optionsTitle").objectReferenceValue = popup.transform.Find("OptionsCard/OptionsTitle").GetComponent<TMP_Text>();
            serialized.FindProperty("optionsDone").objectReferenceValue = popup.transform.Find("OptionsCard/DoneButton").GetComponent<Button>();
            serialized.FindProperty("optionsQuit").objectReferenceValue = popup.transform.Find("OptionsCard/QuitButton").GetComponent<Button>();
            serialized.FindProperty("optionsDim").objectReferenceValue = popup.transform.Find("Dim").GetComponent<Button>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // VIBRATION under SFX, a copy of its row: the haptics' intensity, which the view hides where the device
        // can't vibrate.
        private static Slider VibrationRow(RectTransform volume)
        {
            var effects = volume.Find("SFXRow");
            var row = volume.Find("VIBRATIONRow");
            if (row == null)
            {
                row = Object.Instantiate(effects.gameObject, volume, false).transform;
                row.name = "VIBRATIONRow";
            }

            row.SetSiblingIndex(effects.GetSiblingIndex() + 1);
            row.Find("Label").GetComponent<TMP_Text>().SetText("VIBRATION");
            var slider = row.GetComponentInChildren<Slider>(true);
            slider.onValueChanged = new Slider.SliderEvent();
            return slider;
        }

        private static void WireVibration(GameObject root, Slider slider)
        {
            Ensure<HapticCues>(root);
            var serialized = new SerializedObject(root.GetComponent<HudView>());
            serialized.FindProperty("vibrationSlider").objectReferenceValue = slider;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // The dialog's dim is drawn dithered, the view fading its alpha. The panels open by their
        // height (WireReveals), so the screen of them is no longer masked by a dithered graphic.
        private static void WireDither(HudView view, Transform dialog, RectTransform stack, Style style)
        {
            var backdrop = dialog.GetComponent<Image>();
            backdrop.material = style.Dither;
            if (stack.TryGetComponent<Mask>(out var mask))
            {
                Object.DestroyImmediate(mask);
            }

            if (stack.TryGetComponent<Image>(out var dither))
            {
                Object.DestroyImmediate(dither);
            }

            var serialized = new SerializedObject(view);
            serialized.FindProperty("resultBackdrop").objectReferenceValue = backdrop;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // The options card and the result's panels and buttons open and close by their height. The
        // card answers presses through its own group, not the pop-up's, whose alpha dithers the dim.
        private static void WireReveals(HudView view, Transform popup, RectTransform stack)
        {
            var card = popup.Find("OptionsCard");
            var group = Ensure<CanvasGroup>(card.gameObject);
            group.ignoreParentGroups = true;
            group.interactable = false;
            group.blocksRaycasts = false;

            var panels = new List<VerticalReveal>();
            foreach (var name in ResultRevealed)
            {
                panels.Add(Reveal(stack.Find(name)));
            }

            var serialized = new SerializedObject(view);
            serialized.FindProperty("optionsCard").objectReferenceValue = Reveal(card, group);
            serialized.FindProperty("boardReveal").objectReferenceValue = stack.Find("ScorePanel").GetComponent<VerticalReveal>();
            var array = serialized.FindProperty("resultPanels");
            array.arraySize = panels.Count;
            for (var i = 0; i < panels.Count; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = panels[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static VerticalReveal Reveal(Transform target, CanvasGroup group = null)
        {
            var reveal = Ensure<VerticalReveal>(target.gameObject);
            var serialized = new SerializedObject(reveal);
            serialized.FindProperty("group").objectReferenceValue = group;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return reveal;
        }

        private static void WireBoard(HudView view, RectTransform stack)
        {
            var panel = stack.Find("ScorePanel");
            var scroll = panel.Find("BoardScroll");
            var serialized = new SerializedObject(view);
            serialized.FindProperty("moreButton").objectReferenceValue = panel.Find("MoreButton").GetComponent<Button>();
            serialized.FindProperty("boardScroll").objectReferenceValue = scroll.GetComponent<ScrollRect>();
            serialized.FindProperty("boardLayout").objectReferenceValue = scroll.GetComponent<LayoutElement>();
            serialized.FindProperty("boardPanel").objectReferenceValue = panel.GetComponent<LayoutElement>();
            var folded = serialized.FindProperty("foldedOnly");
            string[] names = { "Lead", "TitlePanel", "Above", "Below" };
            folded.arraySize = names.Length;
            for (var i = 0; i < names.Length; i++)
            {
                folded.GetArrayElementAtIndex(i).objectReferenceValue = stack.Find(names[i]).gameObject;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireLeaderboards(GameObject root, RectTransform stack)
        {
            var panel = stack.Find("ScorePanel");
            var tabs = panel.Find("Tabs");
            var flags = Flags();
            var view = new SerializedObject(root.GetComponent<HudView>());
            view.FindProperty("boardTabs").objectReferenceValue = tabs.gameObject;
            view.FindProperty("worldTab").objectReferenceValue = tabs.Find("WorldTab").GetComponent<Button>();
            view.FindProperty("countryTab").objectReferenceValue = tabs.Find("CountryTab").GetComponent<Button>();
            view.FindProperty("countryFlag").objectReferenceValue = tabs.Find("CountryTab/Flag").GetComponent<Image>();
            view.FindProperty("countryCode").objectReferenceValue = tabs.Find("CountryTab/Label").GetComponent<TMP_Text>();
            view.FindProperty("signInButton").objectReferenceValue = panel.Find("SignInButton").GetComponent<Button>();
            var list = view.FindProperty("flags");
            list.arraySize = flags.Count;
            for (var i = 0; i < flags.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = flags[i];
            }

            view.ApplyModifiedPropertiesWithoutUndo();

            var presenter = new SerializedObject(root.GetComponent<HudPresenter>());
            presenter.FindProperty("leaderboardSettings").objectReferenceValue = Settings(flags);
            presenter.ApplyModifiedPropertiesWithoutUndo();
        }

        private static List<Sprite> Flags()
        {
            var flags = new List<Sprite>();
            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { FlagsFolder }))
            {
                flags.Add(AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid)));
            }

            flags.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return flags;
        }

        // The countries with a flag are the ones listed for a board; each id stays empty until its board is made in the Play Console.
        private static LeaderboardSettings Settings(IReadOnlyList<Sprite> flags)
        {
            var settings = AssetDatabase.LoadAssetAtPath<LeaderboardSettings>(SettingsPath);
            if (settings != null)
            {
                return settings;
            }

            settings = ScriptableObject.CreateInstance<LeaderboardSettings>();
            var serialized = new SerializedObject(settings);
            var boards = serialized.FindProperty("countryBoards");
            boards.arraySize = flags.Count;
            for (var i = 0; i < flags.Count; i++)
            {
                boards.GetArrayElementAtIndex(i).FindPropertyRelative("country").stringValue = Path.GetFileNameWithoutExtension(flags[i].name).ToUpperInvariant();
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        // A dark card with the glowing frame around it, as the HUD's dialogs are drawn.
        private static RectTransform Panel(Transform parent, string name, Style style)
        {
            var panel = Child(parent, name);
            var background = Ensure<Image>(panel.gameObject);
            background.color = PanelColor;
            background.raycastTarget = true;
            Frame(panel, style);
            return panel;
        }

        // The big button on a panel's dark backing, so the game behind can't show through its label.
        // The press tint goes on the frame, the button's glow, as it did on the hollow button.
        private static void Backed(Button button, Style style)
        {
            var background = button.GetComponent<Image>();
            background.sprite = null;
            background.material = null;
            background.type = Image.Type.Simple;
            background.color = PanelColor;
            background.raycastTarget = true;
            button.targetGraphic = Frame(button.transform, style);
        }

        // A finger lands wider than a thin bar: the whole row, as tall as the card's buttons, takes the press
        // through a clear graphic on the slider, and the bar stays thin across its middle.
        private static void TouchSlider(Slider slider)
        {
            Ensure<LayoutElement>(slider.transform.parent.gameObject).preferredHeight = CardButtonHeight;
            Ensure<LayoutElement>(slider.gameObject).preferredHeight = CardButtonHeight;
            var hit = Ensure<Image>(slider.gameObject);
            hit.sprite = null;
            hit.color = Color.clear;
            hit.raycastTarget = true;
            hit.canvasRenderer.cullTransparentMesh = true;

            AcrossTheMiddle((RectTransform)slider.transform.Find("Background"), SliderBar);
            AcrossTheMiddle((RectTransform)slider.fillRect.parent, SliderBar);
            var slideArea = (RectTransform)slider.handleRect.parent;
            AcrossTheMiddle(slideArea, KnobHeight);
            slideArea.sizeDelta = new Vector2(-KnobWidth, KnobHeight);
            slider.handleRect.sizeDelta = new Vector2(KnobWidth, slider.handleRect.sizeDelta.y);
        }

        private static void AcrossTheMiddle(RectTransform rect, float height)
        {
            rect.anchorMin = new Vector2(rect.anchorMin.x, 0.5f);
            rect.anchorMax = new Vector2(rect.anchorMax.x, 0.5f);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 0f);
        }

        // A button in a card is its frame alone, hollow: the card shows through it. A copy of the backed
        // big button loses the backing and its separate frame, whose square corners showed past the glow.
        private static void Hollow(Transform button, Style style)
        {
            var backed = button.Find("Frame");
            if (backed != null)
            {
                Object.DestroyImmediate(backed.gameObject);
            }

            var image = button.GetComponent<Image>();
            image.sprite = style.Frame;
            image.type = Image.Type.Sliced;
            image.fillCenter = false;
            image.material = style.Glow;
            image.color = FrameColor;
            image.raycastTarget = true;
            button.GetComponent<Button>().targetGraphic = image;
        }

        private static Image Frame(Transform parent, Style style)
        {
            var frame = Child(parent, "Frame");
            Stretch(frame);
            frame.SetSiblingIndex(0);
            Ensure<LayoutElement>(frame.gameObject).ignoreLayout = true;
            var image = Ensure<Image>(frame.gameObject);
            image.sprite = style.Frame;
            image.type = Image.Type.Sliced;
            image.material = style.Glow;
            image.color = FrameColor;
            image.raycastTarget = false;
            return image;
        }

        // Last, so it reaches every frame: those built here and the copies made from the template before.
        private static void Rims(GameObject root, Style style)
        {
            // NeonRim hands the rim shader each frame's place in these two.
            root.GetComponent<Canvas>().additionalShaderChannels |=
                AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (image.sprite == style.Frame)
                {
                    image.material = style.Rim;
                    Ensure<NeonRim>(image.gameObject);
                }
            }
        }

        private static Material MaterialAt(string path, string shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(material, path);
            }

            return material;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var existing = parent.Find(name);
            if (existing != null)
            {
                return (RectTransform)existing;
            }

            var created = new GameObject(name, typeof(RectTransform));
            created.layer = parent.gameObject.layer;
            created.transform.SetParent(parent, false);
            return (RectTransform)created.transform;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static T Ensure<T>(GameObject target) where T : Component
        {
            return target.TryGetComponent<T>(out var existing) ? existing : target.AddComponent<T>();
        }

        private static T Descendant<T>(Transform root, string name) where T : Component
        {
            foreach (var candidate in root.GetComponentsInChildren<T>(true))
            {
                if (candidate.name == name)
                {
                    return candidate;
                }
            }

            throw new System.InvalidOperationException($"Hud.prefab has no {name} with a {typeof(T).Name} under {root.name}");
        }

        private sealed class Style
        {
            public Sprite Frame;
            public Sprite Cog;
            public Material Glow;
            public Material Dither;
            public Material Rim;
            public TMP_FontAsset Font;
        }
    }
}
