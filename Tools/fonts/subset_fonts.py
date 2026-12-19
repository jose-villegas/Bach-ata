"""Cuts the script fonts down to the characters the string tables write.

The HUD draws in Lunar Display; what it lacks (kana, Han, Hangul) comes from a script font, which TMP falls back to
(ScriptFontFallback, from the fonts LocalizationSettings lists). Each script font the game ships is a subset of a
source in Tools/fonts/source/ holding only the characters the tables that name it (in @fonts) write and Lunar
Display lacks, their language's name among them: the sources run to megabytes, the subsets to tens of kilobytes.
A font no table names is not written. Run it after editing a table; HudFontTests fails while a table writes a
character no font of its language has.

    python -I Tools/fonts/subset_fonts.py           # write the subsets, then check every table
    python -I Tools/fonts/subset_fonts.py --check   # only check; exit 1 on a character no font has
"""
import argparse
import glob
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
TABLES = os.path.join(ROOT, 'Assets', 'Settings', 'Localization')
SOURCE = os.path.join(ROOT, 'Tools', 'fonts', 'source')
OUT = os.path.join(ROOT, 'Assets', 'Art', 'Fonts', 'Scripts')
HUD_FONT = os.path.join(ROOT, 'Assets', 'Art', 'Fonts', 'LunarDisplay.ttf')

# id (a table's @fonts names it), source, subset, and the family the subset is renamed to, as the OFL asks of a
# changed font.
FONTS = [
    ('mplus-code', 'MPLUS1Code-Regular-JIS.ttf', 'MPLUS1Code-Subset.ttf', 'M PLUS 1 Code Lunar Deploy'),
    ('noto-sc', 'NotoSansSC-Regular-GB2312.ttf', 'NotoSansSC-Subset.ttf', 'Noto Sans SC Lunar Deploy'),
    ('noto-tc', 'NotoSansTC-Regular-Big5.ttf', 'NotoSansTC-Subset.ttf', 'Noto Sans TC Lunar Deploy'),
    ('orbit', 'Orbit-Regular.ttf', 'Orbit-Subset.ttf', 'Orbit Lunar Deploy'),
]


def read_tables(folder, hud):
    """Each table's code, its @fonts, and the characters its text and name write that the HUD font lacks."""
    tables = []
    for path in sorted(glob.glob(os.path.join(folder, '*.txt'))):
        header, chars = {}, set()
        with open(path, encoding='utf-8') as f:
            for line in f:
                line = line.strip()
                if not line or line.startswith('#') or '=' not in line:
                    continue
                key, value = (part.strip() for part in line.split('=', 1))
                if key.startswith('@'):
                    header[key[1:]] = value
                if not key.startswith('@') or key == '@name':
                    chars.update(ord(c) for c in value if ord(c) not in hud and not c.isspace())
        tables.append((header.get('code', os.path.basename(path)), header.get('fonts', '').split(), chars))
    return tables


def write_subset(source, target, family, chars):
    font = TTFont(source, recalcTimestamp=False)  # the source's date, so a rerun writes the same bytes
    cmap = font.getBestCmap()
    chars = sorted(c for c in chars if c in cmap)
    options = subset.Options()
    options.name_IDs = ['*']  # the copyright and licence records travel with the font, as the OFL asks
    options.name_languages = ['*']
    options.layout_features = []
    options.hinting = False
    options.notdef_outline = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=chars)
    subsetter.subset(font)
    for record in font['name'].names:
        if record.nameID in (1, 16):
            record.string = family
        elif record.nameID in (2, 17):
            record.string = 'Regular'
        elif record.nameID == 4:
            record.string = family + ' Regular'
        elif record.nameID == 6:
            record.string = family.replace(' ', '') + '-Regular'
        elif record.nameID == 3:
            record.string = family + ' subset'
    os.makedirs(os.path.dirname(target), exist_ok=True)
    font.save(target)
    return len(chars)


def check(tables, out):
    """Every character a table writes that the HUD font lacks is in one of the table's own fonts."""
    cmaps = {}
    for font_id, _, target, _ in FONTS:
        path = os.path.join(out, target)
        cmaps[font_id] = set(TTFont(path, lazy=True).getBestCmap()) if os.path.exists(path) else set()
    missing = 0
    for code, fonts, chars in tables:
        own = set().union(*(cmaps.get(font_id, set()) for font_id in fonts))
        lacking = sorted(c for c in chars if c not in own)
        if lacking:
            missing += len(lacking)
            print(f'{code}: no font for ' + ''.join(chr(c) for c in lacking))
    return missing


def main():
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--check', action='store_true', help='only check the subsets against the tables')
    parser.add_argument('--tables', default=TABLES, help='the string tables (default: the game\'s)')
    parser.add_argument('--out', default=OUT, help='where the subsets go (default: the game\'s)')
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding='utf-8')
    hud = set(TTFont(HUD_FONT, lazy=True).getBestCmap())
    tables = read_tables(args.tables, hud)
    if not args.check:
        for font_id, source, target, family in FONTS:
            chars = set().union(*(chars for _, fonts, chars in tables if font_id in fonts))
            if not chars:
                print(f'{font_id}: no table names it; not written')
                continue
            path = os.path.join(args.out, target)
            count = write_subset(os.path.join(SOURCE, source), path, family, chars)
            print(f'{font_id}: {count} characters, {os.path.getsize(path) / 1024:.0f} KB -> {path}')
    missing = check(tables, args.out)
    print('every table\'s characters have a font' if missing == 0 else f'{missing} characters have no font')
    return 1 if missing else 0


if __name__ == '__main__':
    sys.exit(main())
