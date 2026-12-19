"""Cuts the downloaded script fonts to the sources kept in Tools/fonts/source/.

The fonts as published run to 4-18 MB (Noto Sans SC and TC, M PLUS 1 Code are variable fonts with every weight).
The sources kept here are static instances at weight 400, cut to their region's standard character set (JIS X 0208
with the kana, GB 2312, Big5), with CJK punctuation and full-width forms, and without layout tables or hinting.
subset_fonts.py cuts the shipped fonts from these to what the tables write. Orbit (Hangul) is kept as published.

    python -I Tools/fonts/cut_sources.py DOWNLOADS

DOWNLOADS holds the files as published in github.com/google/fonts (ofl/):
mplus1code/MPLUS1Code[wght].ttf, notosanssc/NotoSansSC[wght].ttf, notosanstc/NotoSansTC[wght].ttf and
orbit/Orbit-Regular.ttf, saved as MPLUS1Code.ttf, NotoSansSC.ttf, NotoSansTC.ttf and Orbit-Regular.ttf.
"""
import argparse
import os
import shutil

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

SOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'source')
PUNCTUATION = list(range(0x3000, 0x3040)) + list(range(0xFF00, 0xFFF0))
KANA = list(range(0x3040, 0x3100))


def double_byte(codec, leads, trails):
    """Every character a double-byte character set encodes."""
    characters = set()
    for lead in leads:
        for trail in trails:
            try:
                characters.add(ord(bytes([lead, trail]).decode(codec)))
            except (UnicodeDecodeError, TypeError):
                continue
    return characters


def cut(source, target, characters):
    font = TTFont(source, recalcTimestamp=False)
    if 'fvar' in font:
        font = instantiateVariableFont(font, {'wght': 400}, updateFontNames=True)
    options = subset.Options()
    options.name_IDs = ['*']
    options.name_languages = ['*']
    options.layout_features = []
    options.drop_tables += ['GSUB', 'GPOS', 'GDEF', 'STAT']
    options.hinting = False
    options.notdef_outline = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=sorted(characters))
    subsetter.subset(font)
    font.save(target)
    print(f'{os.path.basename(target)}: {len(font.getBestCmap())} characters, {os.path.getsize(target) / 1048576:.1f} MB')


def main():
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('downloads')
    args = parser.parse_args()
    os.makedirs(SOURCE, exist_ok=True)
    trails = list(range(0x40, 0x7F)) + list(range(0xA1, 0xFF))
    jis = double_byte('euc_jp', range(0xA1, 0xFF), range(0xA1, 0xFF)) | set(KANA) | set(PUNCTUATION)
    gb = double_byte('gb2312', range(0xA1, 0xF8), range(0xA1, 0xFF)) | set(PUNCTUATION)
    big5 = double_byte('big5', range(0xA1, 0xFA), trails) | set(PUNCTUATION)
    cut(os.path.join(args.downloads, 'MPLUS1Code.ttf'), os.path.join(SOURCE, 'MPLUS1Code-Regular-JIS.ttf'), jis)
    cut(os.path.join(args.downloads, 'NotoSansSC.ttf'), os.path.join(SOURCE, 'NotoSansSC-Regular-GB2312.ttf'), gb)
    cut(os.path.join(args.downloads, 'NotoSansTC.ttf'), os.path.join(SOURCE, 'NotoSansTC-Regular-Big5.ttf'), big5)
    shutil.copyfile(os.path.join(args.downloads, 'Orbit-Regular.ttf'), os.path.join(SOURCE, 'Orbit-Regular.ttf'))
    print('Orbit-Regular.ttf: as published')


if __name__ == '__main__':
    main()
