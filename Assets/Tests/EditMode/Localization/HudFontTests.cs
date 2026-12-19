using System.Collections.Generic;
using System.Linq;
using System.Text;
using LunarDeploy.Editor.Setup;
using NUnit.Framework;
using Shared.Localization;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace LunarDeploy.Tests.Localization
{
    /// <summary>
    /// Pins the HUD font: its atlas is baked from Lunar Display (Orbitron with the languages' letters,
    /// <c>Tools/fonts/lunar_display.py</c>); Lunar Display draws every letter of each Latin and Cyrillic language the
    /// plan names; and every character a table writes (its text, its language's name, its culture's numbers and
    /// dates) is in the atlas, or, where Lunar Display lacks it, in one of that language's script fonts. A table
    /// changed without baking again (<c>unity command lunardeploy_bake_hud_font</c>) fails here.
    /// </summary>
    internal class HudFontTests
    {
        private const string Vowels = "AĂÂEÊIOÔƠUƯYaăâeêioôơuưy";

        // Each language's letters past ASCII, both cases; Cyrillic's small letters draw its capitals.
        private static readonly Dictionary<string, string> Alphabets = new()
        {
            ["es"] = "ÁÉÍÓÚÜÑáéíóúüñ¡¿",
            ["pt"] = "ÁÂÃÀÇÉÊÍÓÔÕÚáâãàçéêíóôõú",
            ["fr"] = "ÀÂÆÇÉÈÊËÎÏÔŒÙÛÜŸàâæçéèêëîïôœùûüÿ",
            ["de"] = "ÄÖÜäöüß",
            ["it"] = "ÀÈÉÌÍÎÒÓÙÚàèéìíîòóùú",
            ["nl"] = "ÁÉÍÓÚÀÈËÏÖÜáéíóúàèëïöü",
            ["pl"] = "ĄĆĘŁŃÓŚŹŻąćęłńóśźż",
            ["tr"] = "ÇĞİÖŞÜçğıöşü",
            ["fi"] = "ÄÖÅäöå",
            ["ru"] = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя",
            ["vi"] = Vietnamese(),
        };

        private TMP_FontAsset hud;
        private Font lunarDisplay;
        private LocalizationSettings settings;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            hud = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HudFontBaker.FontAssetPath);
            lunarDisplay = AssetDatabase.LoadAssetAtPath<Font>(HudFontBaker.SourceFontPath);
            settings = ShippedLanguages.Settings;
            Assert.That(hud, Is.Not.Null);
            Assert.That(lunarDisplay, Is.Not.Null);
        }

        [Test]
        public void TheHudAtlas_IsBakedFromLunarDisplay()
        {
            var guid = new SerializedObject(hud).FindProperty("m_SourceFontFileGUID").stringValue;
            Assert.That(guid, Is.EqualTo(AssetDatabase.AssetPathToGUID(HudFontBaker.SourceFontPath)));
            Assert.That(hud.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static));
            Assert.That(hud.atlasTextures, Has.Length.EqualTo(1));
        }

        [TestCaseSource(nameof(Languages))]
        public void LunarDisplay_DrawsEveryLetterOf(string language)
        {
            Assert.That(Lacking(lunarDisplay, Alphabets[language]), Is.Empty);
        }

        [Test]
        public void EveryCharacterATableWrites_IsInTheAtlasOrOneOfItsScriptFonts()
        {
            var problems = new List<string>();
            foreach (var language in LanguageSet.Load(settings).All)
            {
                var written = Written(language);
                var notInAtlas = written.Where(c => !hud.characterLookupTable.ContainsKey(c)).ToList();
                var baked = Lacking(lunarDisplay, new string(notInAtlas.ToArray()));
                var stale = notInAtlas.Where(c => !baked.Contains(c)).ToList();
                if (stale.Count > 0)
                {
                    problems.Add($"{language.Code}: '{new string(stale.ToArray())}' is in Lunar Display but not baked");
                }

                var left = baked;
                foreach (var font in ScriptFonts(language))
                {
                    left = Lacking(font, new string(left.ToArray()));
                }

                if (left.Count > 0)
                {
                    problems.Add($"{language.Code}: no font draws '{new string(left.ToArray())}'");
                }
            }

            Assert.That(problems, Is.Empty);
        }

        private static IEnumerable<string> Languages()
        {
            return Alphabets.Keys;
        }

        private static string Vietnamese()
        {
            var letters = new StringBuilder("Đđ");
            foreach (var vowel in Vowels)
            {
                foreach (var tone in new[] { "", "̀", "́", "̉", "̃", "̣" })
                {
                    letters.Append((vowel + tone).Normalize(NormalizationForm.FormC));
                }
            }

            return letters.ToString();
        }

        private static HashSet<char> Written(Language language)
        {
            var written = new HashSet<char>();
            var text = new StringBuilder(language.Name).Append(HudFontBaker.CultureCharacters(language.Culture));
            foreach (var key in language.Table.Keys)
            {
                if (language.Table.TryGet(key, out var value))
                {
                    text.Append(value);
                }
            }

            foreach (var c in text.ToString())
            {
                if (!char.IsControl(c) && c != ' ')
                {
                    written.Add(c);
                }
            }

            return written;
        }

        private IEnumerable<Font> ScriptFonts(Language language)
        {
            return settings.Fonts.Where(font => font?.Font != null && language.Fonts.Contains(font.Id)).Select(font => font.Font);
        }

        private static List<char> Lacking(Font font, string characters)
        {
            Assert.That(FontEngine.LoadFontFace(font, 90), Is.EqualTo(FontEngineError.Success), font.name);
            return characters.Where(c => !FontEngine.TryGetGlyphIndex(c, out var index) || index == 0).ToList();
        }
    }
}
