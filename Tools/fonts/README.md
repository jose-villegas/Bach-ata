# Fonts

The HUD's face is **Lunar Display**: Orbitron Regular with the letters of the game's languages added in Orbitron's own
geometry. `lunar_display.py` builds it from `Assets/Art/Fonts/Orbitron.ttf` into `Assets/Art/Fonts/LunarDisplay.ttf`,
and the TMP asset `Orbitron SDF` bakes its atlas from it.

```bash
python -I Tools/fonts/lunar_display.py                    # rebuild LunarDisplay.ttf
python -I Tools/fonts/lunar_display.py --proof proof.png  # and a sheet of every added letter
```

It needs fontTools (`pip install fonttools`), and Pillow for the proof. A rerun writes the same bytes.

What it adds:

- Latin Extended-A and Vietnamese, both cases: each letter is a base and its marks, placed as Orbitron places its
  own accents (a capital's mark 140 units above a small letter's). Orbitron's grave, acute, circumflex, tilde, dot,
  diaeresis, ring, caron and cedilla are its own; the breve, hook above, horn, ogonek and dot below are drawn by
  the script, as Orbitron's breve and ogonek are placeholders. Vietnamese sets its tone mark beside a circumflex.
- The strokes of Ł and Đ.
- The Cyrillic capitals. Eleven are Latin capitals, Ё is Ë, З is Orbitron's 3, И and Я are its N and R mirrored, Й
  is И with the breve, and Э is its C mirrored with a bar. The other sixteen are drawn on Orbitron's grid: 81-unit
  strokes, a 720 cap height, corners of radius 120 outside and 39 inside. The small Cyrillic letters draw the
  capitals, as the game writes Cyrillic in capitals.

It has no guillemets (« ») or low quotes („ ‚); the game's text doesn't quote.

After a string table changes, bake the atlas again in the open Editor:

```bash
unity command lunardeploy_bake_hud_font
```

It bakes ASCII, every character the tables write, each language's name and the characters its culture writes
numbers and dates with, into the smallest of 1024x1024, 2048x1024 and 2048x2048 that holds them. Characters Lunar
Display lacks (kana, Han, Hangul) are left to the script fonts, which `LocalizationSettings` lists and each table
names in `@fonts`. `HudFontTests` fails on a table character that no font draws or that the atlas is missing.

## Licence

Orbitron is under the SIL Open Font License 1.1 with the Reserved Font Name "Orbitron" (`Assets/Art/Fonts/OFL.txt`).
Lunar Display is a modified version under the same licence: it keeps Orbitron's copyright and licence records and
goes under its own name, as the licence asks of a changed font.

## Script fonts

Kana, Han and Hangul come from script fonts, which TMP falls back to (`ScriptFontFallback`, from the fonts
`LocalizationSettings` lists, each under the id a table names in `@fonts`). They were picked beside Lunar Display
for a clean, geometric look at a matching weight:

| Id | Font | Draws | Source kept here | Licence |
|---|---|---|---|---|
| `mplus-code` | M PLUS 1 Code (The M+ FONTS Project Authors) | Japanese: kana, kanji | weight 400, JIS X 0208, 1.4 MB | SIL OFL 1.1 |
| `noto-sc` | Noto Sans SC (Adobe, Google) | Simplified Chinese | weight 400, GB 2312, 2.1 MB | SIL OFL 1.1, Reserved Font Name "Source" |
| `noto-tc` | Noto Sans TC (Adobe, Google) | Traditional Chinese | weight 400, Big5, 4.6 MB | SIL OFL 1.1, Reserved Font Name "Source" |
| `orbit` | Orbit (The Orbit Project Authors) | Korean: 2,780 common syllables | as published, 0.8 MB | SIL OFL 1.1 |

`source/` holds each with its licence. The fonts as published are variable fonts of 4-18 MB
(github.com/google/fonts, `ofl/`); `cut_sources.py` made the sources from them: static instances at weight 400,
cut to their region's standard character set with CJK punctuation, without layout tables or hinting.

The game ships subsets of the sources in `Assets/Art/Fonts/Scripts/`, holding only the characters the tables that
name each font write and Lunar Display lacks, so a few kilobytes go into the build. After editing a table:

```bash
python -I Tools/fonts/subset_fonts.py           # rewrite the subsets, then check every table against them
python -I Tools/fonts/subset_fonts.py --check   # only check
```

A rerun with the same tables writes the same bytes. A font no table names is not written. Each subset keeps its
font's copyright and licence records and goes under its own family name (`... Lunar Deploy`), as the SIL Open Font
License asks of a changed font. A new subset goes in `LocalizationSettings`' fonts under its id.

A font for a new script goes in `source/` with its licence, in `FONTS` in `subset_fonts.py`, and in
`LocalizationSettings` under its id. Its licence must allow bundling it in a sold app: the SIL Open Font License
does, a system font does not.
