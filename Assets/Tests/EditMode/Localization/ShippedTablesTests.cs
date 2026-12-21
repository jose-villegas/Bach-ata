using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BachAta.Editor.Setup;
using BachAta.Presentation.Localization;
using NUnit.Framework;
using Shared.Localization;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace BachAta.Tests.Localization
{
    /// <summary>
    /// Pins the shipped string tables and the labels that read them: every table in the folder is in the settings,
    /// English first, and sound (<see cref="StringTableAudit"/>); the catalogue (<see cref="LocalizationKeys"/>) and
    /// every fixed label name only keys English has, and English has no key neither names; every placeholder is a
    /// <see cref="LocalizationArgs"/> name; every TextMesh Pro label in a prefab says where its text comes from, and
    /// no scene holds one of its own; every label that shrinks to fit shows its English at its full size, and every
    /// language's text fits every label's box, shrunk no further than the label allows; and no runtime code writes
    /// words to a label as a literal. Adding a language is adding a table: these tests cover it.
    /// </summary>
    internal class ShippedTablesTests
    {
        private const string TmpScriptGuid = "f4688fdb7df04437aeb418b961361dc5";
        private const string PresentationFolder = "Assets/Source/Runtime/Presentation";

        // The canvases match the screen's height at 960; the narrowest screen played on is a 9:20 phone.
        private const float NarrowestWidth = 960f * 9f / 20f;
        private const float CanvasHeight = 960f;
        private const float FitTolerance = 2f;

        // The diagnostics overlay is a developer's readout, in English on purpose.
        private const string DiagnosticsFolder = "Diagnostics";

        private static readonly string[] Prefabs = { "Assets/UI/Hud/Hud.prefab", "Assets/UI/Loading/LoadingScreen.prefab" };

        // Each label a script writes, with the longest lines it writes, for the fit checks.
        private static readonly Dictionary<string, Func<Localizer, string[]>> CodeLines = new()
        {
            ["Best"] = l => new[] { l.Format(LocalizationKeys.Hud.Best, LocalizationArgs.Score, 999999) },
            ["Round"] = l => new[] { l.Format(LocalizationKeys.Hud.Round, LocalizationArgs.Round, 99) },
            ["Objective"] = Objectives,
            ["Title"] = l => Words(l, LocalizationKeys.Game.Title, LocalizationKeys.Result.GameOver, LocalizationKeys.Result.Victory),
            ["MoreButton/Label"] = l => Words(l, LocalizationKeys.Board.More, LocalizationKeys.Board.Less),
            ["PlayAgainButton/Label"] = l => Words(l, LocalizationKeys.Menu.PlayAgain, LocalizationKeys.Menu.Continue, LocalizationKeys.Menu.Start),
            ["OptionsTitle"] = l => Words(l, LocalizationKeys.Options.Title, LocalizationKeys.Options.Paused),
            ["DoneButton/Label"] = l => Words(l, LocalizationKeys.Options.Done, LocalizationKeys.Options.Resume),
            ["Status"] = l => new[] { l.Format(LocalizationKeys.Loading.Progress, LocalizationArgs.Percent, 100) },
            ["HighScores"] = ExpandedRow,
            ["ChoiceButton/Label"] = LanguageChoice,
            ["Row/Label"] = LanguageChoice,
        };

        private readonly List<(ScriptFont Entry, TMP_FontAsset Font)> scriptFonts = new();

        private LanguageSet languages;
        private TMP_FontAsset face;
        private List<TMP_FontAsset> faceFallbacks;

        private Language English => languages.Source;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            Assert.That(ShippedLanguages.Settings, Is.Not.Null, $"{ShippedLanguages.SettingsPath} should load");
            languages = LanguageSet.Load(ShippedLanguages.Settings);

            // The game makes these as it starts (ScriptFontFallback); here they draw the scripts for the fit check.
            var settings = ShippedLanguages.Settings;
            foreach (var entry in settings.Fonts)
            {
                var font = TMP_FontAsset.CreateFontAsset(entry.Font, settings.SamplingPointSize, settings.AtlasPadding,
                    GlyphRenderMode.SDFAA, settings.AtlasSize, settings.AtlasSize);
                scriptFonts.Add((entry, font));
            }

            face = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HudFontBaker.FontAssetPath);
            faceFallbacks = face.fallbackFontAssetTable;
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            face.fallbackFontAssetTable = faceFallbacks;
            face.ReadFontAssetDefinition();
            foreach (var (_, font) in scriptFonts)
            {
                UnityEngine.Object.DestroyImmediate(font.atlasTexture);
                UnityEngine.Object.DestroyImmediate(font.material);
                UnityEngine.Object.DestroyImmediate(font);
            }
        }

        [Test]
        public void EveryTableInTheFolder_IsInTheSettings_EnglishFirst()
        {
            var settings = ShippedLanguages.Settings;
            Assert.That(settings.Tables, Has.None.Null, "an unassigned table");
            var listed = settings.Tables.Select(AssetDatabase.GetAssetPath).ToList();
            foreach (var path in Directory.GetFiles(ShippedLanguages.TablesFolder, "*.txt"))
            {
                Assert.That(listed, Does.Contain(path.Replace('\\', '/')), "a table the settings don't list");
            }

            Assert.That(languages.All, Has.Count.EqualTo(settings.Tables.Count), "every table has a code and a name of its own");
            Assert.That(English.Code, Is.EqualTo("en"), "English is the source, first in the settings");
        }

        [Test]
        public void EveryTable_IsSound()
        {
            Assert.That(StringTableAudit.Problems(languages), Is.Empty);
        }

        [Test]
        public void EveryKeyTheCodeNames_IsInEnglish()
        {
            Assert.That(CatalogueKeys().Where(key => !StringTableAudit.BaseKeys(English.Table).Contains(key)), Is.Empty);
        }

        [Test]
        public void EveryLabelsKey_IsInEnglish()
        {
            Assert.That(LabelKeys().Where(key => !English.Table.Contains(key)), Is.Empty);
        }

        [Test]
        public void EveryEnglishKey_IsNamedByTheCatalogueOrALabel()
        {
            var named = new HashSet<string>(CatalogueKeys().Concat(LabelKeys()));
            Assert.That(StringTableAudit.BaseKeys(English.Table).Where(key => !named.Contains(key)), Is.Empty,
                "keys nothing reads");
        }

        [Test]
        public void EveryPlaceholder_IsALocalizationArg()
        {
            var args = Constants(typeof(LocalizationArgs));
            foreach (var key in StringTableAudit.BaseKeys(English.Table))
            {
                Assert.That(StringTableAudit.Placeholders(English.Table, key).Where(name => !args.Contains(name)), Is.Empty,
                    $"'{key}' fills a name no code gives");
            }
        }

        [Test]
        public void EveryLabelInAPrefab_SaysWhereItsTextComesFrom_AndAKeyedOneHasAKey()
        {
            foreach (var path in AssetPaths("t:Prefab"))
            {
                if (!File.ReadAllText(path).Contains(TmpScriptGuid))
                {
                    continue;
                }

                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    Assert.That(text.TryGetComponent<LocalizedText>(out var localized), Is.True,
                        $"{path}: {PathOf(text.transform)} has no LocalizedText (Editor/Setup/LabelSources)");
                    if (localized.Source == LabelSource.Key)
                    {
                        Assert.That(localized.Key, Is.Not.Empty, $"{path}: {PathOf(text.transform)} is keyed but has no key");
                    }
                }
            }
        }

        [Test]
        public void NoScene_HoldsALabelOfItsOwn()
        {
            foreach (var path in AssetPaths("t:Scene"))
            {
                Assert.That(File.ReadAllText(path), Does.Not.Contain(TmpScriptGuid),
                    $"{path} has a label outside a prefab; tag it, and teach this test where it is");
            }
        }

        [Test]
        public void EveryLabelThatShrinks_ShowsItsEnglishAtFullSize()
        {
            var shrunk = new List<string>();
            using var english = ShippedLanguages.English();
            foreach (var path in Prefabs)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    LayOut(root);
                    foreach (var localized in root.GetComponentsInChildren<LocalizedText>(true))
                    {
                        var serialized = new SerializedObject(localized);
                        if (!serialized.FindProperty("shrinkToFit").boolValue)
                        {
                            continue;
                        }

                        foreach (var line in Lines(localized, english))
                        {
                            var (size, _, _) = Show(localized.GetComponent<TMP_Text>(), line, serialized.FindProperty("minScale").floatValue);
                            if (size < localized.GetComponent<TMP_Text>().fontSize - 0.01f)
                            {
                                shrunk.Add($"'{line.Replace("\n", "\\n")}' shrinks to {size:0.#} in {path}: {PathOf(localized.transform)}");
                            }
                        }
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            Assert.That(shrunk, Is.Empty);
        }

        [Test]
        public void EveryLanguage_FitsEveryLabelsBox()
        {
            var spilled = new List<string>();
            using var localizer = ShippedLanguages.English();
            foreach (var language in languages.All)
            {
                localizer.Use(language);
                UseScriptFonts(language);
                foreach (var path in Prefabs)
                {
                    var root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        LayOut(root);
                        foreach (var localized in root.GetComponentsInChildren<LocalizedText>(true))
                        {
                            if (localized.Source == LabelSource.Verbatim || (localized.Source != LabelSource.Key && Lines(localized, localizer, false) == null))
                            {
                                continue;
                            }

                            var serialized = new SerializedObject(localized);
                            var minScale = serialized.FindProperty("shrinkToFit").boolValue ? serialized.FindProperty("minScale").floatValue : 1f;
                            foreach (var line in Lines(localized, localizer))
                            {
                                var (_, fits, measure) = Show(localized.GetComponent<TMP_Text>(), line, minScale);
                                if (!fits)
                                {
                                    spilled.Add($"{language.Code}: '{line.Replace("\n", "\\n")}' ({measure}) spills out of {path}: {PathOf(localized.transform)}");
                                }
                            }
                        }
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            Assert.That(spilled, Is.Empty, string.Join("\n", spilled));
        }

        [Test]
        public void StartLogo_FitsTheNarrowestMenuWithoutShrinkingTheArtworkVertically()
        {
            var root = PrefabUtility.LoadPrefabContents(MenuBuilder.HudPath);
            try
            {
                LayOut(root);
                var screen = root.transform.Find("SafeArea/ResultDialog/Screen");
                screen.Find("ResultQuitButton").gameObject.SetActive(false);
                var panel = screen.Find("TitlePanel");
                panel.Find("Title").gameObject.SetActive(false);
                panel.Find("Detail").gameObject.SetActive(false);
                var logo = panel.Find("StartLogo").GetComponent<Image>();
                logo.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);

                Assert.That(logo.preserveAspect, Is.True);
                Assert.That(logo.raycastTarget, Is.False);
                var rect = logo.rectTransform.rect;
                var art = logo.sprite.rect;
                Assert.That(rect.width, Is.GreaterThan(0f));
                Assert.That(rect.height, Is.GreaterThanOrEqualTo(rect.width * art.height / art.width - FitTolerance));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void NoRuntimeCode_WritesWordsToALabelAsALiteral()
        {
            var literal = new Regex("(SetText\\(|\\.text\\s*=\\s*)\\$?\"[^\"]*[A-Za-z]");
            var offenders = new List<string>();
            foreach (var file in Directory.GetFiles(PresentationFolder, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/" + DiagnosticsFolder + "/"))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (literal.IsMatch(lines[i]))
                    {
                        offenders.Add($"{file}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }

            Assert.That(offenders, Is.Empty, "words go in the string tables (Assets/Settings/Localization)");
        }

        // A loaded prefab has no screen: every panel shown, its canvas sized as the narrowest screen's, laid out.
        // Its buttons and sliders are switched off first: uGUI's list of them breaks when a loaded copy shows them
        // and is then unloaded, and the layout doesn't need them working.
        private static void LayOut(GameObject root)
        {
            foreach (var selectable in root.GetComponentsInChildren<Selectable>(true))
            {
                selectable.enabled = false;
            }

            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.SetActive(true);
            }

            // The logo replaces Title and Detail. Only the text version takes part in label fitting.
            root.transform.Find("SafeArea/ResultDialog/Screen/TitlePanel/StartLogo")?.gameObject.SetActive(false);

            var canvas = root.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.WorldSpace;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.enabled = false;
            }

            var rect = (RectTransform)canvas.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(NarrowestWidth, CanvasHeight);
            for (var pass = 0; pass < 2; pass++)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            }
        }

        // TMP auto-size as LocalizedText turns it on: the text may shrink from its authored size down to its share.
        // The size it shows at, and whether it fits its box there.
        private static (float Size, bool Fits, string Measure) Show(TMP_Text text, string line, float minScale)
        {
            var size = text.fontSize;
            var original = text.text;
            text.fontSizeMax = size;
            text.fontSizeMin = size * minScale;
            text.enableAutoSizing = minScale < 1f;
            text.SetText(line);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)text.canvas.rootCanvas.transform);
            text.ForceMeshUpdate(true, true);
            var shown = text.fontSize;
            // Inside the label's margins; TMP fits the letters' advances, and their ink overhangs by up to two units.
            var width = text.rectTransform.rect.width - text.margin.x - text.margin.z;
            var height = text.rectTransform.rect.height - text.margin.y - text.margin.w;
            var bounds = text.textBounds.size;
            var wraps = text.textWrappingMode != TextWrappingModes.NoWrap;
            var fits = bounds.x <= width + FitTolerance && (!wraps || bounds.y <= height + FitTolerance);
            var measure = $"{bounds.x:0.#}x{bounds.y:0.#} at {shown:0.#} in {width:0.#}x{height:0.#}";
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.SetText(original);
            return (shown, fits, measure);
        }

        // The lines a label shows in the localizer's language: its key's words, or the longest lines its script
        // writes; null for a script's label this test has none for, which fails when required.
        private static string[] Lines(LocalizedText localized, Localizer localizer, bool required = true)
        {
            if (localized.Source == LabelSource.Key)
            {
                return new[] { localizer.TryGet(localized.Key, out var words) ? words : localized.Key };
            }

            var path = PathOf(localized.transform);
            foreach (var (suffix, lines) in CodeLines)
            {
                if (path.EndsWith("/" + suffix, StringComparison.Ordinal) || path == suffix)
                {
                    return lines(localizer);
                }
            }

            if (required)
            {
                Assert.Fail($"{path} shrinks to fit but this test has no lines for it (CodeLines)");
            }

            return null;
        }

        // A row's widest lines as HudView writes them: rank, score and result, then an expanded row's kills, time and
        // date (HudModel's parts).
        private static string[] ExpandedRow(Localizer l)
        {
            var score = 999999.ToString("N0", l.Language.Culture);
            var more = string.Join("  ", l.Format(LocalizationKeys.Board.Kills, LocalizationArgs.Kills, 9999),
                l.Format(LocalizationKeys.Board.Time, LocalizationArgs.Time, "59:59"),
                l.Format(LocalizationKeys.Board.Date, LocalizationArgs.Date, new DateTime(2026, 12, 31)));
            return new[]
            {
                "<pos=8%>10<pos=22%>" + score + "<pos=62%>" + l.Format(LocalizationKeys.Board.Rounds, LocalizationArgs.Rounds, 99),
                "<pos=8%>10<pos=22%>" + score + "<pos=62%>" + l.Get(LocalizationKeys.Board.Victory),
                "<size=80%><pos=8%>" + more + "</size>",
            };
        }

        // The language row and the list's rows: AUTO with the language it gives, or a language's own name. Each name is
        // measured as its own language is checked, with its fonts first, as the list draws it in them.
        private static string[] LanguageChoice(Localizer localizer)
        {
            var name = localizer.Language.Name;
            return new[] { localizer.Format(LocalizationKeys.Options.LanguageAuto, LocalizationArgs.Language, name), name };
        }

        private static string[] Words(Localizer localizer, params string[] keys)
        {
            return keys.Select(localizer.Get).ToArray();
        }

        // Two goals joined, as ObjectiveFormatter writes them, with each pairing's widest numbers.
        private static string[] Objectives(Localizer l)
        {
            var score = l.Format(LocalizationKeys.Objective.Score, LocalizationArgs.Progress, 24999, LocalizationArgs.Target, 25000);
            var others = new[]
            {
                l.Format(LocalizationKeys.Objective.Rounds, LocalizationArgs.Progress, 5, LocalizationArgs.Target, 5),
                l.Format(LocalizationKeys.Objective.Kills, LocalizationArgs.Progress, 99, LocalizationArgs.Target, 100),
                l.Format(LocalizationKeys.Objective.Survive, LocalizationArgs.Progress, 119, LocalizationArgs.Target, 120),
            };
            return others.Select(other => other + "  " + l.Get(LocalizationKeys.Objective.Any) + "  " + score)
                .Append(l.Format(LocalizationKeys.Objective.Core, LocalizationArgs.Value, 120))
                .Append(l.Get(LocalizationKeys.Objective.Incoming))
                .Append(l.Get(LocalizationKeys.Objective.MajorIncoming))
                .Append(l.Format(LocalizationKeys.Objective.BossCore, LocalizationArgs.Value, 243))
                .Append(l.Format(LocalizationKeys.Objective.BossParts, LocalizationArgs.Value, 8))
                .Append(l.Format(LocalizationKeys.Objective.Parts, LocalizationArgs.Value, 8)).ToArray();
        }

        // The language's script fonts first, as ScriptFontFallback orders them, then the rest.
        private void UseScriptFonts(Language language)
        {
            var ordered = scriptFonts.OrderBy(font => language.Fonts.Contains(font.Entry.Id) ? 0 : 1).Select(font => font.Font);
            face.fallbackFontAssetTable = (faceFallbacks ?? new List<TMP_FontAsset>()).Concat(ordered).ToList();
            face.ReadFontAssetDefinition();
        }

        private static IEnumerable<string> CatalogueKeys()
        {
            return typeof(LocalizationKeys).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public).SelectMany(Constants);
        }

        private static IEnumerable<string> LabelKeys()
        {
            foreach (var path in AssetPaths("t:Prefab"))
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var localized in root.GetComponentsInChildren<LocalizedText>(true))
                {
                    if (localized.Source == LabelSource.Key && !string.IsNullOrEmpty(localized.Key))
                    {
                        yield return localized.Key;
                    }
                }
            }
        }

        private static HashSet<string> Constants(Type type)
        {
            return new HashSet<string>(type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()));
        }

        private static IEnumerable<string> AssetPaths(string filter)
        {
            return AssetDatabase.FindAssets(filter, new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath);
        }

        private static string PathOf(Transform transform)
        {
            var path = transform.name;
            for (var parent = transform.parent; parent != null && parent.parent != null; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }
    }
}
