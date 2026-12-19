# Plan: Lunar Deploy in many languages

Lunar Deploy's text in the languages standard for a mobile game, chosen automatically from the device or by
the player from a scrolling language carousel in OPTIONS. The machinery is not written again: Balloon Party
already has it (its `PLAN-Localization`), and it moves into a shared package both games use, as the
leaderboards did. This page is the plan; the feature's own doc takes over as it lands. Phases 1 to 5 are done:
the game reads every language of §4 from its tables, §3 describes how, §5 the fonts, and §6 the player's choice.

## 1. What the game writes

A survey of the code, the HUD builder and the two prefabs with text (`Hud.prefab`, `LoadingScreen.prefab`):
about 45 fixed strings and 10 templates with numbers, all English capitals.

| Where | Text | Written by |
|---|---|---|
| Top bar | HI {best}, ROUND {round}, the objective line (SURVIVE {time}/{target}, SCORE …, KILLS …, ROUNDS …, joined by "or" / "+") | `HudModel`, `ObjectiveFormatter` |
| Floating popups | POWER {n}, MAX POWER, SHIELD {n}, MAX SHIELD (numbers alone stay numbers) | `ScorePopups` |
| Start and result | LUNAR DEPLOY, START, VICTORY, GAME OVER, the two-line result (SCORE, TIME, KILLS, ROUNDS), PLAY AGAIN, CONTINUE, "or press Enter" | `HudView`, `HudModel`, the prefab |
| Scoreboard | HIGH SCORES, NEW HIGH SCORE!, no scores yet, a row's VICTORY or ROUNDS {n}, the details line (KILLS, TIME, the date), MORE, LESS, WORLD, SIGN IN, LOADING..., SIGN IN TO SEE THIS BOARD, NO CONNECTION, NO BOARD HERE, NO SCORES YET | `HudView`, `HudModel`, `Scoreboard`, `MenuBuilder` |
| Options and pause | OPTIONS, PAUSED, MUSIC, SFX, VIBRATION, LANGUAGE, AUTO: {language}, DONE, RESUME, QUIT TO MENU | `HudView`, `LanguageMenuView`, `MenuBuilder`, the prefab |
| Loading | LOADING {percent}%, the load-failure line | `LoadingScreen` |

Not text to translate: "LUNAR DEPLOY" (the name; the table may still hold it for a script that writes it
differently, but the plan keeps it Latin), numbers, times, country codes (they are flags' names and board ids),
player names from Play Games, the stand-in board's made-up players (Editor and builds with checks only), and
the technical detail under the load-failure line.

## 2. The machinery: a shared package, `com.sharedkit.localization`

Balloon Party's `Assets/Source/Localization/` is about 1,500 lines, nearly all of it independent of the game:

- **Tables** as plain text, one per language (`key = value`, `#` comments), with a header saying the language's
  code, its name for itself, the device locales it is picked for, its plural rule, its script fonts and a table
  it inherits missing keys from. Adding a language is adding a table and listing it; no code.
- **Named placeholders** (`ROUND {round}`, never `{0}`), so a translator sees what each value is and a language
  orders them as its grammar wants; a test fails on a translation whose names differ from English's.
- **Plurals** by CLDR category, with the rules Balloon Party's languages need (none, one, zero-one, East Slavic,
  Polish).
- **Choosing**: Auto picks the table whose locales fit the device most specifically (a Brazilian phone gets
  Brazilian Portuguese, a Mexican one Latin American Spanish, Taiwan Traditional Chinese); the player's choice is
  kept in PlayerPrefs; a locale no table fits reads English.
- **Missing keys** fall back through the inherited table to English and are logged once; the tests keep either
  from reaching a build.
- **A label component** that writes its key's text and writes it again when the language changes, and
  **script font fallback**, which puts the current language's fonts first in TMP's fallback list.
- **The carousel**: a list that opens with the choice across its middle, scrolls, springs back past either end
  and settles a row across the middle.

The package keeps the shared repo's rules: plain C# events instead of Balloon Party's UniRx properties, no
VContainer, no game names, logging through a hook. What stays in each game: its key catalogue, its tables, its
fonts, and the wiring. Balloon Party switches to the package in its own session, as it did for the
leaderboards; its tables and keys don't change.

## 3. Lunar Deploy's side

- **The tables** are `Assets/Settings/Localization/<code>.txt`, listed in `Assets/Settings/LocalizationSettings.asset`,
  English first. `GameLoader` installs the language (`GameLanguage.Install`) before anything writes: the
  player's kept choice, else the device's locale, else English.
- **The key catalogue**, `LocalizationKeys`, one nested class per screen (`hud.round`, `result.play_again`,
  `board.offline`), and the placeholder names, `LocalizationArgs` (`score`, `round`, `time`, …). Code names keys
  and placeholders only from them.
- **Every writer takes the localizer** (`GameLanguage.Current`, or `LocalizerHost` for a view) and builds its
  lines from templates: `HudModel` (the top bar, the result's two lines, the board's rows and details line),
  `ObjectiveFormatter` (each goal, and the "or" / "+" joiners), `Scoreboard` (the tabs' status lines),
  `HudView` (the start and options headings, the buttons that change words), `ScorePopups` (POWER, SHIELD and
  their MAX words) and `LoadingScreen`. A change of language writes every line again.
- **Every label says where its text comes from** with a `LocalizedText`: a key (its table text, written by the
  label), code (one of the writers above), or no words (the score, a country code, the diagnostics).
  `Editor/Setup/LabelSources` lists them; `MenuBuilder` tags the HUD as it saves it, and
  `unity command lunardeploy_tag_labels` tags both prefabs.
- **Numbers and dates in the language's culture**: `1.234` in Spanish, `1 234` in French (`{score:N0}` in a
  template). The high-score date is kept as ISO (`yyyy-MM-dd`) and written with the table's `board.date`.
- **Capitals**: the tables hold the text as shown, in capitals, rather than upper-casing at run time, which goes
  wrong in Turkish (i/İ) and German (ß).
- **Text that fits**: a worded label shrinks to fit its box, down to 60% of its size, on one line (the result's
  title alone breaks between words first); one filling a framed button keeps clear of the frame's border. The
  result's detail and the scoreboard's list don't shrink: their layouts grow them a line at a time.
- **The tests** (`Tests/EditMode/Localization/ShippedTablesTests`): every table is listed and sound; the
  catalogue, the labels and English name the same keys; every placeholder is a `LocalizationArgs` name; every
  label in a prefab is tagged and no scene holds one; English shows at full size on a 9:20 phone, and every
  language's longest lines fit their labels there, drawn with the script fonts, shrunk no further than each
  label allows; and no runtime code writes words to a label as a literal (the diagnostics overlay aside).

To add a string: a line in `en.txt`, its key in `LocalizationKeys`, and the code or label that reads it; for a
new label, its entry in `LabelSources`.

## 4. Languages

Balloon Party's set, so a player meets the same languages in both games: English; Spanish (Spain) and Latin
American Spanish; Brazilian and European Portuguese; French, German, Italian, Dutch, Polish, Russian, Turkish,
Finnish, Indonesian, Vietnamese, Japanese, Korean, Simplified and Traditional Chinese. Arabic, Hebrew, Hindi and
Thai stay out for the reason Balloon Party gives: TextMesh Pro doesn't shape or lay out right to left.

Each has its table, in this game's voice (terse, all capitals, arcade) and matching Balloon Party's where a word
is the same (Settings, Done, Music). Latin American Spanish inherits Spain's table and changes four lines. Where
the natural word didn't fit at 9:20 a shorter one stands (Polish WYGRANA and JESZCZE RAZ; MUSUH, NEMICI,
VIJANDEN and WROGOWIE, "enemies", for kills, as French ENNEMIS). They are not a native speaker's: a pass by one is
worth having before a store listing in that language.

## 5. Fonts: Orbitron in every script it can carry

Every label is Orbitron, a geometric face, on one static atlas that holds plain ASCII only. The source font holds
more than the atlas:

| Script | Orbitron's source font | Plan |
|---|---|---|
| Western European accents (é, ü, ñ, ç, å) | 58 of the 64 Latin-1 letters, and the combining marks | Rebake the static atlas with them |
| Polish, Turkish (ą ę ł ń ś ź ż, ğ ı İ ş) | 8 of 128 Latin Extended-A; caron, dot, cedilla marks | Build the rest from Orbitron's own letters and marks (ogonek and stroke drawn to match), as Balloon Party's `rounds_accents.py` does for its font |
| Vietnamese (stacked marks, horn, dot below) | none | The same tool, with horn, breve, hook and dot below drawn to match; capitals only, as the game writes |
| Cyrillic (Russian) | none | Capitals only: 11 share Latin shapes (А В Е К М Н О Р С Т Х); the other 22 drawn in Orbitron's geometry. If that doesn't look right, a fallback face with Cyrillic and the same techno feel instead |
| Japanese, Chinese, Korean | none | Fallback fonts under the OFL with a square, technical look, cut to the characters the tables write (Balloon Party's `subset_fonts.py`), so they add tens of KB |

The glyph work is the old "Orbitron glyph" item, done here. The CJK fallback faces are picked by setting each
candidate beside Orbitron in the HUD and choosing by eye; licences are checked before any ships.

Done for Latin and Cyrillic: the HUD's face is now **Lunar Display**, Orbitron with those letters added
(`Tools/fonts/lunar_display.py`, its README says how each is made), and the atlas is baked from it with every
character the tables write (`unity command lunardeploy_bake_hud_font`). `HudFontTests` checks Lunar Display has
every letter of each Latin and Cyrillic language here, and that every character a table writes is baked or drawn
by one of its language's script fonts.

The CJK faces are M PLUS 1 Code for Japanese, Noto Sans SC and TC for Chinese and Orbit for Korean, all under the
SIL OFL. Their sources are kept in `Tools/fonts/source/`, cut to each region's character set;
`Tools/fonts/subset_fonts.py` cuts the shipped fonts (`Assets/Art/Fonts/Scripts/`, 10-28 KB each, each with its
licence) from them to what the tables write, and `LocalizationSettings` lists them under the ids the tables name.
After editing a table: `python -I Tools/fonts/subset_fonts.py`, then `unity command lunardeploy_bake_hud_font`.

## 6. The language carousel

OPTIONS has a LANGUAGE row under the volumes: its name where theirs is, and a framed button, as tall as DONE,
showing the choice in the current language, or AUTO and the language the device gives (AUTO: ESPAÑOL); a long
one takes two lines. Pressing it opens the list over the options card, in the pop-up's dim and a card of the
HUD's frame: AUTO, then every language, each in its own words (the tables' `@name`, in capitals as the game's
text is) and its own script's font (`IScriptFonts.FontOf`, with the row's glow on it), so a player stuck in a
language they can't read finds theirs. The list opens with the choice framed across its middle, scrolls, springs
back past either end and settles a row across the middle (`CarouselSnap`). One tap picks a row, switches every
label at once and closes the list, as a tap beside it does; the choice is kept when OPTIONS closes.

- `LanguageMenu` (plain C#, over `ILanguageSelection`) shows the choice as OPTIONS opens, chooses on a pick and
  saves on close; `LanguageMenuView` on the row writes the button and the list, copying a hidden template row
  (`LanguageRowView`) for each choice; `HudPresenter` holds them, and the rows play the HUD's tap.
- `MenuBuilder.Language.cs` builds the row and the list in Hud.prefab; the volume rows share the row's columns.
- Tests: `LanguageMenuTests` (the choices, the save on close), `LanguageRowPrefabTests` (the shipped wiring),
  the fit test over the button and the rows in every language, and `LanguageListTests` in PlayMode (open, pick
  Spanish, the pop-up rewrites itself, pick the first again).

## 7. Phases

1. **The package** (done): Balloon Party's localization core into `com.sharedkit.localization` (events instead
   of UniRx), its tests with it; tag `localization/v0.1.0`. Balloon Party's session moves onto it.
2. **Lunar Deploy in English through the tables** (done): the catalogue, the English table, every string
   through the localizer, labels tagged, culture-aware numbers and dates. Nothing on screen changes; the tests
   say no string is left hard-coded.
3. **Fonts** (done): the Latin-1 rebake, the Latin Extended and Vietnamese composites, Cyrillic, and the CJK
   fallbacks.
4. **The translations** (done): a table for every language of §4, their script fonts cut and listed, and the
   fit test over every language; a contact sheet of every screen in every language was checked by eye.
5. **The carousel** in OPTIONS (done): the LANGUAGE row and its list, checked by eye on a contact sheet of the
   options card and the open list in every language.
6. **The look**: on the Pixel, a fresh install in a few locales (Brazil, Taiwan, Mexico, Korea), a chosen
   language surviving a restart, and the longest languages on every screen.

## 8. Found in the survey, outside this plan

- The diagnostics overlay (FPS, stress, benchmark) isn't gated: a release build on a keyboard shows it on I, B
  or P. It stays English either way; gating it behind `UNITY_ENABLE_CHECKS` is a separate change.
- The load-failure screen shows the exception's message under its headline, in English. The headline is the
  table's; the detail stays as the exception gives it.
