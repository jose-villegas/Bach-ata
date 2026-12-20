# Bach-ata localization

Bach-ata ships [19 locale tables](../Assets/Settings/Localization). **Options → Language**
overrides the device locale. **Auto** restores device selection, with English as the fallback.

The start menu uses the [logo](../Tools/art/Bach-ata.svg) when `game.title` matches the
sprite name `Bach-ata`. All 19 locales use it; `es-419` inherits it from `es`. A translated
name falls back to the framed text label. `ProjectSetup.PublicName` sets the window and
WebGL page titles.

## 1. What the game writes

The [English table](../Assets/Settings/Localization/en.txt) defines the keys and placeholders
for `Hud.prefab` and `LoadingScreen.prefab`.

| Where | Text | Written by |
|---|---|---|
| Top bar | HI {best}, ROUND {round}, the objective line (SURVIVE {time}/{target}, SCORE …, KILLS …, ROUNDS …, joined by "or" / "+") | `HudModel`, `ObjectiveFormatter` |
| Floating popups | POWER {n}, MAX POWER, SHIELD {n}, MAX SHIELD (numbers alone stay numbers) | `ScorePopups` |
| Start and result | Bach-ata, START, VICTORY, GAME OVER, the two-line result (SCORE, TIME, KILLS, ROUNDS), PLAY AGAIN, CONTINUE, "or press Enter" | `HudView`, `HudModel`, the prefab |
| Scoreboard | HIGH SCORES, NEW HIGH SCORE!, no scores yet, a row's VICTORY or ROUNDS {n}, the details line (KILLS, TIME, the date), MORE, LESS, WORLD, SIGN IN, LOADING..., SIGN IN TO SEE THIS BOARD, NO CONNECTION, NO BOARD HERE, NO SCORES YET | `HudView`, `HudModel`, `Scoreboard`, `MenuBuilder` |
| Options and pause | OPTIONS, PAUSED, MUSIC, SFX, VIBRATION, LANGUAGE, AUTO: {language}, DONE, RESUME, QUIT TO MENU | `HudView`, `LanguageMenuView`, `MenuBuilder`, the prefab |
| Loading | LOADING {percent}%, the load-failure line | `LoadingScreen` |

Keep country codes, player names and the technical detail under the load-failure line unchanged.
The game formats numbers and dates using the selected locale.

## 2. Shared package: `com.sharedkit.localization`

The [package manifest](../Packages/manifest.json) pins `localization/v0.1.0` from
`jose-villegas/unity-shared`. The package handles:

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

## 3. Bach-ata's side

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
  `unity command bachata_tag_labels` tags both prefabs.
- **Numbers and dates in the language's culture**: `1.234` in Spanish, `1 234` in French (`{score:N0}` in a
  template). The high-score date is kept as ISO (`yyyy-MM-dd`) and written with the table's `board.date`.
- **Case**: write the exact display text in each table. Runtime uppercasing would change the title
  and can mishandle Turkish (i/İ) and German (ß).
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

## 5. HUD fonts

| Script | Font | How it ships |
|---|---|---|
| Latin, Vietnamese, Cyrillic | Lunar Display, derived from Orbitron | Static `Orbitron SDF` atlas |
| Japanese | M PLUS 1 Code | `mplus-code` fallback |
| Simplified and Traditional Chinese | Noto Sans SC and TC | `noto-sc` and `noto-tc` fallbacks |
| Korean | Orbit | `orbit` fallback |

After editing a table, run `python -I Tools/fonts/subset_fonts.py` from the project root.
With the editor open, run `unity command bachata_bake_hud_font`. Run `HudFontTests` and
`ShippedTablesTests` to check glyph coverage and layout. The [font guide](../Tools/fonts/README.md)
describes the source files, generated subsets and licenses.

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

## 7. Device checks still pending

On a Pixel, check fresh installs with Brazilian, Taiwanese, Mexican and Korean locales.
Verify that a manual selection survives restart and the longest labels fit on every screen.

## 8. English-only text

- The diagnostics overlay (FPS, stress, benchmark) isn't gated: a release build on a keyboard shows it on I, B
  or P. It stays English either way; gating it behind `UNITY_ENABLE_CHECKS` is a separate change.
- The load-failure screen shows the exception's message under its headline, in English. The headline is the
  table's; the detail stays as the exception gives it.
