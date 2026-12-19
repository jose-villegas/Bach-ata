using System;
using LunarDeploy.Presentation.Localization;
using Shared.Localization;
using TMPro;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// Puts a <see cref="LocalizedText"/> on every label of the HUD and the loading screen, saying where its text
    /// comes from: a key (fixed text, which this also writes in English into the prefab, so the prefab reads as the
    /// game does), the code that writes it, or no words at all. A worded label shrinks to fit a longer language,
    /// except the result's detail and the scoreboard's list, which their layouts grow a line at a time, and the
    /// pop-ups, which scale as they pop. A label that shrinks stays on one line (the result's title alone breaks
    /// between words first), and one filling a framed button keeps clear of the frame's border and glow.
    /// <see cref="MenuBuilder"/> tags the HUD as it saves it; <c>unity command lunardeploy_tag_labels</c> tags both.
    /// A label added to either prefab goes in the lists here: a test fails on one without a source.
    /// </summary>
    internal static class LabelSources
    {
        private const string LoadingPath = "Assets/UI/Loading/LoadingScreen.prefab";
        private const string SettingsPath = "Assets/Settings/LocalizationSettings.asset";

        // Past the frame's border, the glow drawn outside its line.
        private const float FrameClearance = 6f;

        private static readonly Label[] Hud =
        {
            new("SafeArea/ScorePopups/Label", LabelSource.Code, shrink: false),
            new("SafeArea/Diagnostics/Stats", LabelSource.Verbatim),
            new("SafeArea/TopBar/Score", LabelSource.Verbatim),
            new("SafeArea/TopBar/Best", LabelSource.Code),
            new("SafeArea/InfoRow/Round", LabelSource.Code),
            new("SafeArea/InfoRow/Objective", LabelSource.Code),
            new("SafeArea/ResultDialog/Screen/TitlePanel/Title", LabelSource.Code, wraps: true),
            new("SafeArea/ResultDialog/Screen/TitlePanel/Detail", LabelSource.Code, shrink: false),
            new("SafeArea/ResultDialog/Screen/ScorePanel/Tabs/WorldTab/Label", LocalizationKeys.Board.World),
            new("SafeArea/ResultDialog/Screen/ScorePanel/Tabs/CountryTab/Label", LabelSource.Verbatim),
            new("SafeArea/ResultDialog/Screen/ScorePanel/BoardScroll/Viewport/HighScores", LabelSource.Code, shrink: false),
            new("SafeArea/ResultDialog/Screen/ScorePanel/SignInButton/Label", LocalizationKeys.Board.SignIn),
            new("SafeArea/ResultDialog/Screen/ScorePanel/MoreButton/Label", LabelSource.Code),
            new("SafeArea/ResultDialog/Screen/PlayAgainButton/Label", LabelSource.Code),
            new("SafeArea/ResultDialog/Screen/ResultQuitButton/Label", LocalizationKeys.Options.Quit),
            new("SafeArea/ResultDialog/Screen/Hint", LocalizationKeys.Menu.Hint),
            new("SafeArea/OptionsPopup/OptionsCard/OptionsTitle", LabelSource.Code),
            new("SafeArea/OptionsPopup/OptionsCard/Volume/MUSICRow/Label", LocalizationKeys.Options.Music),
            new("SafeArea/OptionsPopup/OptionsCard/Volume/SFXRow/Label", LocalizationKeys.Options.Effects),
            new("SafeArea/OptionsPopup/OptionsCard/Volume/VIBRATIONRow/Label", LocalizationKeys.Options.Vibration),
            new("SafeArea/OptionsPopup/OptionsCard/Volume/LanguageRow/Label", LocalizationKeys.Options.Language),
            new("SafeArea/OptionsPopup/OptionsCard/Volume/LanguageRow/ChoiceButton/Label", LabelSource.Code, wraps: true),
            new("SafeArea/OptionsPopup/LanguageList/LanguageCard/Scroll/Viewport/Content/Row/Label", LabelSource.Code),
            new("SafeArea/OptionsPopup/OptionsCard/DoneButton/Label", LabelSource.Code),
            new("SafeArea/OptionsPopup/OptionsCard/QuitButton/Label", LocalizationKeys.Options.Quit),
        };

        private static readonly Label[] Loading =
        {
            new("Status", LabelSource.Code),
        };

        [CliCommand("lunardeploy_tag_labels", "Say where each label's text comes from in Hud.prefab and LoadingScreen.prefab.")]
        public static object TagCommand()
        {
            TagPrefab(MenuBuilder.HudPath, Hud);
            TagPrefab(LoadingPath, Loading);
            return "Hud.prefab and LoadingScreen.prefab labels tagged";
        }

        internal static void TagHud(GameObject root)
        {
            Tag(root, Hud);
        }

        private static void TagPrefab(string path, Label[] labels)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Tag(root, labels);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void Tag(GameObject root, Label[] labels)
        {
            var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsPath);
            var english = LanguageSet.Load(settings).Source.Table;
            foreach (var label in labels)
            {
                var found = root.transform.Find(label.Path);
                if (found == null || !found.TryGetComponent<TMP_Text>(out var text))
                {
                    throw new InvalidOperationException($"{root.name} has no label at {label.Path}");
                }

                var localized = found.TryGetComponent<LocalizedText>(out var existing) ? existing : found.gameObject.AddComponent<LocalizedText>();
                var serialized = new SerializedObject(localized);
                serialized.FindProperty("source").enumValueIndex = (int)label.Source;
                serialized.FindProperty("key").stringValue = label.Key ?? string.Empty;
                serialized.FindProperty("shrinkToFit").boolValue = label.Shrink;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (label.Shrink)
                {
                    text.textWrappingMode = label.Wraps ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                    var inset = FrameInset(text.rectTransform);
                    // A second line needs the height too: inside the frame's line, which sits two thirds into its border.
                    var lines = label.Wraps && inset > 0f ? (inset - FrameClearance) * 0.75f : 0f;
                    text.margin = new Vector4(inset, lines, inset, lines);
                }

                if (label.Key != null && english.TryGet(label.Key, out var words))
                {
                    text.SetText(words);
                }
            }
        }

        // A label stretched over a framed button (a Frame beside the label, or else the button's own image) is inset
        // by the frame's border; any other label, none.
        private static float FrameInset(RectTransform label)
        {
            var fills = label.anchorMin == Vector2.zero && label.anchorMax == Vector2.one && label.sizeDelta == Vector2.zero;
            var parent = label.parent;
            if (!fills || parent == null)
            {
                return 0f;
            }

            var beside = parent.Find("Frame");
            var frame = beside != null ? beside.GetComponent<UnityEngine.UI.Image>() : parent.GetComponent<UnityEngine.UI.Image>();
            if (frame == null || frame.sprite == null || frame.type != UnityEngine.UI.Image.Type.Sliced)
            {
                return 0f;
            }

            return Mathf.Max(frame.sprite.border.x, frame.sprite.border.z) / frame.pixelsPerUnit + FrameClearance;
        }

        private readonly struct Label
        {
            public readonly string Path;
            public readonly LabelSource Source;
            public readonly string Key;
            public readonly bool Shrink;
            public readonly bool Wraps;

            public Label(string path, LabelSource source, bool shrink = true, bool wraps = false)
            {
                Path = path;
                Source = source;
                Key = null;
                Shrink = shrink && source != LabelSource.Verbatim;
                Wraps = wraps;
            }

            public Label(string path, string key)
            {
                Path = path;
                Source = LabelSource.Key;
                Key = key;
                Shrink = true;
                Wraps = false;
            }
        }
    }
}
