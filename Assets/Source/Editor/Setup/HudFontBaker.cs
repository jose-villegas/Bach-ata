using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Shared.Localization;
using TMPro;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace LunarDeploy.Editor.Setup
{
    /// <summary>
    /// Bakes the HUD font's static atlas (<c>Orbitron SDF</c>) from Lunar Display (<c>Tools/fonts/lunar_display.py</c>):
    /// ASCII, every character the string tables write, each language's name and the characters its culture writes
    /// numbers and dates with. The atlas is the smallest of 1024x1024, 2048x1024 and 2048x2048 that holds them, in one
    /// texture. Characters the font lacks (kana, Han, Hangul) are left to the script fonts and listed. Run it after a
    /// table changes: <c>unity command lunardeploy_bake_hud_font</c>.
    /// </summary>
    internal static class HudFontBaker
    {
        internal const string FontAssetPath = "Assets/Art/Fonts/Orbitron SDF.asset";
        internal const string SourceFontPath = "Assets/Art/Fonts/LunarDisplay.ttf";
        private const string SettingsPath = "Assets/Settings/LocalizationSettings.asset";

        private static readonly Vector2Int[] AtlasSizes = { new(1024, 1024), new(2048, 1024), new(2048, 2048) };

        [CliCommand("lunardeploy_bake_hud_font", "Bake the HUD font's atlas with every character the string tables write.")]
        public static object BakeCommand()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsPath);
            return Bake(Characters(LanguageSet.Load(settings)));
        }

        /// <summary>Every character the HUD font is asked to draw: ASCII and what the languages write.</summary>
        internal static string Characters(LanguageSet languages)
        {
            var characters = new SortedSet<char>();
            for (var c = ' '; c <= '~'; c++)
            {
                characters.Add(c);
            }

            foreach (var language in languages.All)
            {
                Add(characters, language.Name);
                foreach (var key in language.Table.Keys)
                {
                    if (language.Table.TryGet(key, out var text))
                    {
                        Add(characters, text);
                    }
                }

                Add(characters, CultureCharacters(language.Culture));
            }

            return new string(characters.ToArray());
        }

        /// <summary>
        /// What a culture writes numbers and dates with besides digits. Not its percent sign: the tables write their
        /// own, and Mono's French gives the Arabic one.
        /// </summary>
        internal static string CultureCharacters(CultureInfo culture)
        {
            var numbers = culture.NumberFormat;
            var dates = culture.DateTimeFormat;
            return numbers.NumberGroupSeparator + numbers.NumberDecimalSeparator + numbers.NegativeSign +
                   dates.DateSeparator + dates.TimeSeparator +
                   new System.DateTime(2026, 12, 31).ToString("d", culture);
        }

        private static string Bake(string characters)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            var source = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            var lacking = Lacking(source, characters);
            var drawn = new string(characters.Where(c => !lacking.Contains(c)).ToArray());

            SetSource(font, source);
            font.isMultiAtlasTexturesEnabled = false;
            foreach (var size in AtlasSizes)
            {
                var serialized = new SerializedObject(font);
                serialized.FindProperty("m_AtlasWidth").intValue = size.x;
                serialized.FindProperty("m_AtlasHeight").intValue = size.y;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                font.ClearFontAssetData(true);
                if (font.TryAddCharacters(drawn, out var missing) && string.IsNullOrEmpty(missing))
                {
                    font.atlasPopulationMode = AtlasPopulationMode.Static;
                    EditorUtility.SetDirty(font);
                    AssetDatabase.SaveAssets();
                    var note = lacking.Count > 0 ? $"; not in Lunar Display, left to the script fonts: {new string(lacking.ToArray())}" : string.Empty;
                    return $"{font.name}: {drawn.Length} characters in {size.x}x{size.y}{note}";
                }
            }

            font.atlasPopulationMode = AtlasPopulationMode.Static;
            throw new System.InvalidOperationException($"{drawn.Length} characters don't fit a 2048x2048 atlas");
        }

        // The editor's reference to the source font is internal to TMP; its setter also stores the GUID.
        private static void SetSource(TMP_FontAsset font, Font source)
        {
            var property = typeof(TMP_FontAsset).GetProperty("SourceFont_EditorRef", BindingFlags.Instance | BindingFlags.NonPublic);
            if (property == null)
            {
                throw new System.MissingMemberException(nameof(TMP_FontAsset), "SourceFont_EditorRef");
            }

            property.SetValue(font, source);
        }

        private static List<char> Lacking(Font source, string characters)
        {
            var lacking = new List<char>();
            FontEngine.LoadFontFace(source, 90);
            foreach (var c in characters)
            {
                if (!FontEngine.TryGetGlyphIndex(c, out var index) || index == 0)
                {
                    lacking.Add(c);
                }
            }

            return lacking;
        }

        private static void Add(SortedSet<char> characters, string text)
        {
            foreach (var c in text)
            {
                if (!char.IsControl(c))
                {
                    characters.Add(c);
                }
            }
        }
    }
}
