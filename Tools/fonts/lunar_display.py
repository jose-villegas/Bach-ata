"""Builds Lunar Display, the HUD's face: Orbitron Regular with the letters the game's languages write.

Orbitron (SIL OFL 1.1, Reserved Font Name "Orbitron") has ASCII, Latin-1 and a few Latin Extended-A letters.
This adds, in Orbitron's own geometry (81-unit strokes, a 720 cap height, corners of radius 120 outside and 39
inside):

- every Latin Extended-A and Vietnamese letter made of a base and the marks below, in both cases, placed as
  Orbitron places its own accents (a capital's mark 140 units higher than a small letter's): Orbitron's grave,
  acute, circumflex, tilde, dot, diaeresis, ring, caron and cedilla; a breve, hook above, horn, ogonek and dot
  below drawn here, as Orbitron's own breve and ogonek are placeholders;
- the strokes of L and D (Polish, Vietnamese);
- the 33 Cyrillic capitals: 11 are Latin capitals, the rest mirrored or flipped Orbitron letters (И from N,
  Я from R, З is its 3) or drawn on its grid. The small Cyrillic letters draw the capitals, as the game writes
  Cyrillic in capitals.

The output is a static instance at weight 400 (the HUD's), renamed, as the OFL asks of a changed font, keeping
Orbitron's copyright and licence records. The game's TMP asset (Assets/Art/Fonts/Orbitron SDF.asset) bakes its
atlas from it. Always built from the unchanged source, so a rerun writes the same bytes.

    python Tools/fonts/lunar_display.py                    # write Assets/Art/Fonts/LunarDisplay.ttf
    python Tools/fonts/lunar_display.py --proof proof.png  # and a sheet of every added letter
"""
import argparse
import unicodedata

from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.reverseContourPen import ReverseContourPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables._g_l_y_f import Glyph, GlyphComponent
from fontTools.varLib.instancer import instantiateVariableFont

SOURCE = 'Assets/Art/Fonts/Orbitron.ttf'
OUTPUT = 'Assets/Art/Fonts/LunarDisplay.ttf'
FAMILY = 'Lunar Display'
POSTSCRIPT = 'LunarDisplay-Regular'

STROKE = 81
CAP = 720
X_HEIGHT = 580
OUTER = 120          # a corner's radius outside a stroke
INNER = 39           # and inside
CAP_RAISE = 140      # a capital's mark above a small letter's (Orbitron's own composites)
MARK_GAP = 40        # between two stacked marks
MARK = 45            # the stroke of a drawn mark

ABOVE = {0x0300: 'gravecomb', 0x0301: 'acutecomb', 0x0302: 'uni0302', 0x0303: 'tildecomb', 0x0306: 'brevecomb',
         0x0307: 'uni0307', 0x0308: 'uni0308', 0x0309: 'hookabovecomb', 0x030A: 'uni030A', 0x030C: 'uni030C'}
BELOW = {0x0323: 'dotbelowcomb', 0x0327: 'uni0327'}
ATTACHED = {0x031B, 0x0328}  # the horn and the ogonek become part of the letter
# Vietnamese sets these beside a circumflex rather than on it.
BESIDE_CIRCUMFLEX = {0x0300, 0x0301, 0x0309}
CEDILLA_CENTRE = 415  # the centre of C, which Orbitron's cedilla is placed for

LATIN_RANGES = [range(0x00C0, 0x0100), range(0x0100, 0x0180), [0x01A0, 0x01A1, 0x01AF, 0x01B0],
                range(0x1EA0, 0x1EFA)]
CYRILLIC_LATIN = dict(zip('АВЕКМНОРСТХ', 'ABEKMHOPCTX'))


def corner(pen, prev, vertex, nxt, radius):
    # Orbitron's corner: a quadratic spline with three off-curve points at 0.725, 0.267 and 0.725 of the radius.
    def unit(a, b):
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = (dx * dx + dy * dy) ** 0.5
        return dx / length, dy / length

    din, dout = unit(prev, vertex), unit(vertex, nxt)
    vx, vy = vertex
    start = (vx - radius * din[0], vy - radius * din[1])
    pen.lineTo(start)
    pen.qCurveTo((vx - 0.725 * radius * din[0], vy - 0.725 * radius * din[1]),
                 (vx + 0.267 * radius * (dout[0] - din[0]), vy + 0.267 * radius * (dout[1] - din[1])),
                 (vx + 0.725 * radius * dout[0], vy + 0.725 * radius * dout[1]),
                 (vx + radius * dout[0], vy + radius * dout[1]))


def polygon(pen, points, dx=0, dy=0):
    # Points (x, y) or (x, y, radius), clockwise for a shape, anticlockwise for a hole.
    pts = [(p[0] + dx, p[1] + dy, p[2] if len(p) > 2 else 0) for p in points]
    first = pts[0]
    # Start on a sharp point, or just past the first corner, so the contour opens on a line.
    if first[2]:
        nxt = pts[1]
        length = ((nxt[0] - first[0]) ** 2 + (nxt[1] - first[1]) ** 2) ** 0.5
        startxy = (first[0] + first[2] * (nxt[0] - first[0]) / length,
                   first[1] + first[2] * (nxt[1] - first[1]) / length)
        order = pts[1:] + [first]
    else:
        startxy = (first[0], first[1])
        order = pts[1:]
    pen.moveTo(startxy)
    ring = pts
    for p in order:
        i = ring.index(p)
        prev, nxt = ring[i - 1], ring[(i + 1) % len(ring)]
        if p[2]:
            corner(pen, prev[:2], p[:2], nxt[:2], p[2])
        else:
            pen.lineTo(p[:2])
    pen.closePath()


def rect(pen, x0, y0, x1, y1):
    polygon(pen, [(x0, y0), (x0, y1), (x1, y1), (x1, y0)])


def arch(pen, x0, x1, bottom, top=CAP):
    # П: two stems and a top bar, rounded outside and in.
    polygon(pen, [(x0, bottom), (x0, top, OUTER), (x1, top, OUTER), (x1, bottom), (x1 - STROKE, bottom),
                  (x1 - STROKE, top - STROKE, INNER), (x0 + STROKE, top - STROKE, INNER), (x0 + STROKE, bottom)])


def box(pen, x0, y0, x1, y1):
    polygon(pen, [(x0, y0, OUTER), (x0, y1, OUTER), (x1, y1, OUTER), (x1, y0, OUTER)])
    s = STROKE
    polygon(pen, [(x0 + s, y0 + s, INNER), (x1 - s, y0 + s, INNER), (x1 - s, y1 - s, INNER), (x0 + s, y1 - s, INNER)])


def soft_sign(pen, x0, bowl_right, bar_left=None, top_bar_right=None):
    # Ь and its kin: a stem at x0 with a bowl at its foot, an arm to the left at the top (Ъ) or a bar to the
    # right (Б).
    s = STROKE
    bowl_top = 451
    outline = []
    if bar_left is not None:
        outline += [(bar_left, CAP - s), (bar_left, CAP)]
    else:
        outline += [(x0, 0), (x0, CAP)]
    if top_bar_right is not None:
        outline += [(top_bar_right, CAP), (top_bar_right, CAP - s), (x0 + s, CAP - s)]
    else:
        outline += [(x0 + s, CAP)]
    outline += [(x0 + s, bowl_top), (bowl_right, bowl_top, OUTER), (bowl_right, 0, OUTER)]
    if bar_left is not None:
        outline += [(x0, 0), (x0, CAP - s)]
    polygon(pen, outline)
    polygon(pen, [(x0 + s, s, INNER), (bowl_right - s, s, INNER), (bowl_right - s, bowl_top - s, INNER),
                  (x0 + s, bowl_top - s, INNER)])


def che(pen, x0, x1, bowl=260, foot=False):
    # Ч, and У with its foot: an arm and a stem joined by a bowl.
    s = STROKE
    points = [(x0, CAP), (x0 + s, CAP), (x0 + s, bowl + s, INNER), (x1 - s, bowl + s, INNER), (x1 - s, CAP),
              (x1, CAP)]
    if foot:
        points += [(x1, 0, OUTER), (x0 + 43, 0), (x0 + 43, s), (x1 - s, s, INNER)]
    else:
        points += [(x1, 0), (x1 - s, 0)]
    points += [(x1 - s, bowl), (x0, bowl, OUTER)]
    polygon(pen, points)


def cup(pen, x0, x1, top=CAP, tail=False, middle=None):
    # U's outline, with Ц's and Щ's tail at the right and Ш's middle stem.
    s = STROKE
    points = [(x0, top), (x0 + s, top), (x0 + s, s, INNER), (x1 - s, s, INNER), (x1 - s, top), (x1, top)]
    if tail:
        points += [(x1, -140), (x1 - s, -140), (x1 - s, 0)]
    else:
        points += [(x1, 0, OUTER)]
    points += [(x0, 0, OUTER)]
    polygon(pen, points)
    if middle is not None:
        rect(pen, middle - s / 2, s // 2, middle + s / 2, top)


def zhe(pen, centre, half=420):
    s = STROKE
    rect(pen, centre - s / 2, 0, centre + s / 2, CAP)
    bar = 130
    rect(pen, centre - bar, 319, centre + bar, 401)
    width = 93
    run = half - width - bar
    outer_run = 360 * run / 319
    vertex = centre + half - outer_run
    right = [(centre + bar, 401), (centre + half - width, CAP), (centre + half, CAP), (vertex, 360),
             (centre + half, 0), (centre + half - width, 0), (centre + bar, 319)]
    polygon(pen, right)
    polygon(pen, [(2 * centre - x, y) for x, y in reversed(right)])


class Builder:
    def __init__(self, font):
        self.font = font
        self.glyf = font['glyf']
        self.hmtx = font['hmtx']
        self.cmap = font.getBestCmap()
        self.order = list(font.getGlyphOrder())
        self.added = {}
        self.above_x = self._above_offsets()

    def _above_offsets(self):
        # Where Orbitron itself puts a mark over each base.
        offsets = {}
        for name in self.order:
            glyph = self.glyf[name]
            if glyph.isComposite() and len(glyph.components) == 2:
                base, mark = glyph.components
                if mark.glyphName in ABOVE.values() and base.glyphName not in offsets:
                    offsets[base.glyphName] = mark.x
        return offsets

    def bounds(self, name):
        pen = DecomposingRecordingPen(self.font.getGlyphSet())
        self.font.getGlyphSet()[name].draw(pen)
        xs, ys = [], []
        for _, args in pen.value:
            for pt in args:
                xs.append(pt[0])
                ys.append(pt[1])
        return min(xs), min(ys), max(xs), max(ys)

    def add_simple(self, name, advance, draw):
        pen = TTGlyphPen(self.font.getGlyphSet())
        draw(pen)
        self._add(name, pen.glyph(), advance)

    def add_composite(self, name, advance, parts):
        glyph = Glyph()
        glyph.numberOfContours = -1
        glyph.components = []
        for base, x, y in parts:
            component = GlyphComponent()
            component.glyphName = base
            component.x, component.y = int(round(x)), int(round(y))
            component.flags = 0x4 if not glyph.components else 0
            glyph.components.append(component)
        self._add(name, glyph, advance)

    def _add(self, name, glyph, advance):
        self.glyf.glyphs[name] = glyph
        if name not in self.order:
            self.order.append(name)
        glyph.recalcBounds(self.glyf)
        lsb = getattr(glyph, 'xMin', 0)
        self.hmtx.metrics[name] = (int(round(advance)), int(round(lsb)))
        self.font.setGlyphOrder(self.order)
        self.glyf.setGlyphOrder(self.order)

    def draw_glyph(self, pen, name, dx=0, dy=0, mirror_about=None, flip_about=None):
        transform = (1, 0, 0, 1, dx, dy)
        mirrored = mirror_about is not None or flip_about is not None
        if mirror_about is not None:
            transform = (-1, 0, 0, 1, mirror_about + dx, dy)
        if flip_about is not None:
            transform = (1, 0, 0, -1, dx, flip_about + dy)
        target = TransformPen(ReverseContourPen(pen) if mirrored else pen, transform)
        self.font.getGlyphSet()[name].draw(target)

    def map(self, codepoint, name):
        for table in self.font['cmap'].tables:
            if table.isUnicode() and (codepoint <= 0xFFFF or table.format == 12):
                table.cmap[codepoint] = name
        self.cmap[codepoint] = name
        self.added[codepoint] = name


def build_marks(b):
    def brevecomb(pen):
        polygon(pen, [(-100, 740), (-100 + MARK, 740), (-100 + MARK, 640 + MARK, 15), (100 - MARK, 640 + MARK, 15),
                      (100 - MARK, 740), (100, 740), (100, 640, 55), (-100, 640, 55)])

    def hookabovecomb(pen):
        polygon(pen, [(-60, 800 - MARK), (-60, 800), (60, 800, 35), (60, 690, 35), (22, 690), (22, 640),
                      (-23, 640), (-23, 690 + MARK), (60 - MARK, 690 + MARK), (60 - MARK, 800 - MARK)])

    b.add_simple('brevecomb', 0, brevecomb)
    b.add_simple('hookabovecomb', 0, hookabovecomb)
    b.add_composite('dotbelowcomb', 0, [('uni0307', 0, -50 - 722)])


def mark_bounds(b, mark):
    return b.bounds(mark)


def place_marks(b, base, base_is_capital, marks):
    """Components for the marks over and under a base, Orbitron's way, stacking Vietnamese's second mark."""
    xmin, ymin, xmax, ymax = b.bounds(base)
    centre = b.above_x.get(base, (xmin + xmax) / 2)
    raise_by = CAP_RAISE if base_is_capital else 0
    parts, above_top, last_above = [], None, None
    circumflex_x = None
    for mark in marks:
        if mark in ABOVE:
            name = ABOVE[mark]
            mx0, my0, mx1, my1 = mark_bounds(b, name)
            if last_above == 0x0302 and mark in BESIDE_CIRCUMFLEX:
                cx0, _, cx1, _ = mark_bounds(b, 'uni0302')
                x = circumflex_x + cx1 + 20 - mx0
                y = raise_by + 60
                parts.append((name, x, y))
                above_top = max(above_top, my1 + y)
            elif above_top is None:
                parts.append((name, centre, raise_by))
                above_top = my1 + raise_by
            else:
                y = above_top + MARK_GAP - my0
                parts.append((name, centre, y))
                above_top = my1 + y
            if mark == 0x0302:
                circumflex_x = centre
            last_above = mark
        elif mark in BELOW:
            name = BELOW[mark]
            x = (xmin + xmax) / 2 - CEDILLA_CENTRE if mark == 0x0327 else (xmin + xmax) / 2
            parts.append((name, x, 0))
        else:
            return None
    return parts


def attach(b, name, base, mark):
    """A letter with its horn or ogonek drawn on, as one outline."""
    xmin, ymin, xmax, ymax = b.bounds(base)
    advance = b.hmtx[base][0]

    def draw(pen):
        b.draw_glyph(pen, base)
        if mark == 0x031B:
            top = ymax
            polygon(pen, [(xmax - 60, top - MARK), (xmax - 60, top), (xmax + 15, top), (xmax + 15, top + 80),
                          (xmax + 15 + MARK, top + 80), (xmax + 15 + MARK, top - MARK)])
        else:
            right = xmax
            polygon(pen, [(right - 70, -150, 30), (right - 70, 30), (right, 30), (right, -150 + MARK),
                          (right + 40, -150 + MARK), (right + 40, -150)])

    b.add_simple(name, advance + (50 if mark == 0x031B else 0), draw)


def build_strokes(b):
    def l_stroke(base, centre):
        def draw(pen):
            b.draw_glyph(pen, base, dx=60)
            polygon(pen, [(centre + 60 - 130, 270), (centre + 60 - 130, 340), (centre + 60 + 130, 500),
                          (centre + 60 + 130, 430)])
        return draw

    b.add_simple('Lslash', b.hmtx['L'][0] + 60, l_stroke('L', 97))
    b.add_simple('lslash', b.hmtx['l'][0] + 60, l_stroke('l', 93))
    b.map(0x0141, 'Lslash')
    b.map(0x0142, 'lslash')

    def d_capital(pen):
        b.draw_glyph(pen, 'D', dx=40)
        rect(pen, 0 + 20, 319, 290, 401)

    def d_small(pen):
        b.draw_glyph(pen, 'd')
        rect(pen, 440, 650, 700, 710)

    b.add_simple('Dcroat', b.hmtx['D'][0] + 40, d_capital)
    b.add_simple('dcroat', 720, d_small)
    b.map(0x0110, 'Dcroat')
    b.map(0x0111, 'dcroat')


def build_latin(b):
    pending = []
    for block in LATIN_RANGES:
        for cp in block:
            if cp in b.cmap:
                continue
            decomposed = unicodedata.normalize('NFD', chr(cp))
            if len(decomposed) < 2:
                continue
            pending.append(cp)
    for cp in pending:
        decomposed = unicodedata.normalize('NFD', chr(cp))
        base_char, marks = decomposed[0], [ord(c) for c in decomposed[1:]]
        if ord(base_char) not in b.cmap:
            continue
        base = b.cmap[ord(base_char)]
        capital = base_char.isupper()
        if base_char in 'ij' and any(m in ABOVE for m in marks):
            base = 'dotlessi' if base_char == 'i' else b.cmap.get(0x0237, base)
        attached = [m for m in marks if m in ATTACHED]
        if len(attached) > 1:
            continue
        if attached:
            stem = 'horn' if attached[0] == 0x031B else 'ogonek'
            joined = f'{base}.{stem}'
            if joined not in b.glyf.keys():
                attach(b, joined, base, attached[0])
            base = joined
            marks = [m for m in marks if m not in ATTACHED]
        name = f'uni{cp:04X}'
        if not marks:
            b.map(cp, base)
            continue
        parts = place_marks(b, base, capital, marks)
        if parts is None:
            continue
        b.add_composite(name, b.hmtx[base][0], [(base, 0, 0)] + parts)
        b.map(cp, name)


def build_cyrillic(b):
    s = STROKE
    for cyrillic, latin in CYRILLIC_LATIN.items():
        b.map(ord(cyrillic), b.cmap[ord(latin)])
    b.map(ord('Ё'), b.cmap[ord('Ë')])
    b.map(ord('З'), b.cmap[ord('3')])

    def mirrored(name, source):
        xmin, _, xmax, _ = b.bounds(source)
        b.add_simple(name, b.hmtx[source][0], lambda pen: b.draw_glyph(pen, source, mirror_about=xmin + xmax))

    mirrored('uni0418', 'N')
    mirrored('uni042F', 'R')
    b.map(ord('И'), 'uni0418')
    b.map(ord('Я'), 'uni042F')

    def e_reversed(pen):
        b.draw_glyph(pen, 'C', mirror_about=830)
        rect(pen, 250, 319, 700, 401)

    drawn = {
        'Б': (834, lambda pen: soft_sign(pen, 56, 776, top_bar_right=715)),
        'Г': (700, lambda pen: polygon(pen, [(57, 0), (57, CAP), (660, CAP), (660, CAP - s), (57 + s, CAP - s),
                                              (57 + s, 0)])),
        'Д': (917, lambda pen: (arch(pen, 170, 860, 40),
                                 polygon(pen, [(60, -140), (60, s), (860, s), (860, -140), (860 - s, -140),
                                               (860 - s, 0), (60 + s, 0), (60 + s, -140)]))),
        'Ж': (954, lambda pen: zhe(pen, 477)),
        'Л': (848, lambda pen: (arch(pen, 150, 791, 0), rect(pen, 57, 0, 150 + s, s))),
        'П': (851, lambda pen: arch(pen, 57, 795, 0)),
        'У': (852, lambda pen: che(pen, 57, 795, foot=True)),
        'Ф': (954, lambda pen: (box(pen, 57, 110, 897, 610), rect(pen, 436, 0, 436 + s, CAP))),
        'Ц': (828, lambda pen: cup(pen, 54, 774, tail=True)),
        'Ч': (852, lambda pen: che(pen, 57, 795)),
        'Ш': (1135, lambda pen: cup(pen, 54, 1081, middle=567)),
        'Щ': (1135, lambda pen: cup(pen, 54, 1081, tail=True, middle=567)),
        'Ъ': (957, lambda pen: soft_sign(pen, 180, 900, bar_left=40)),
        'Ы': (898, lambda pen: (soft_sign(pen, 56, 640), rect(pen, 760, 0, 760 + s, CAP))),
        'Ь': (834, lambda pen: soft_sign(pen, 56, 776)),
        'Э': (830, e_reversed),
        'Ю': (1034, lambda pen: (rect(pen, 57, 0, 57 + s, CAP), rect(pen, 57 + s, 319, 270, 401),
                                 b.draw_glyph(pen, 'O', dx=206))),
    }
    for letter, (advance, draw) in drawn.items():
        name = f'uni{ord(letter):04X}'
        b.add_simple(name, advance, draw)
        b.map(ord(letter), name)

    b.add_composite('uni0419', b.hmtx['uni0418'][0],
                    [('uni0418', 0, 0), ('brevecomb', b.hmtx['uni0418'][0] / 2, CAP_RAISE)])
    b.map(ord('Й'), 'uni0419')

    for capital in range(0x0410, 0x0430):
        b.map(capital + 0x20, b.cmap[capital])
    b.map(ord('ё'), b.cmap[ord('Ё')])


def rename(font):
    names = font['name']
    for record in list(names.names):
        if record.nameID in (1, 16, 21):
            record.string = FAMILY
        elif record.nameID in (2, 17, 22):
            record.string = 'Regular'
        elif record.nameID == 3:
            record.string = f'{POSTSCRIPT};modified from Orbitron 2.001'
        elif record.nameID == 4:
            record.string = f'{FAMILY} Regular'
        elif record.nameID == 6:
            record.string = POSTSCRIPT
        elif record.nameID == 25:
            names.removeNames(nameID=25)
    names.setName('Orbitron Regular with the letters of Lunar Deploy\'s languages: Latin Extended-A, Vietnamese '
                  'and Cyrillic capitals. A modified version of Orbitron under the SIL Open Font License 1.1.',
                  10, 3, 1, 0x409)


def build(source, output, proof):
    font = TTFont(source)
    font = instantiateVariableFont(font, {'wght': 400}, updateFontNames=False)
    for table in ('STAT', 'DSIG'):
        if table in font:
            del font[table]
    b = Builder(font)
    build_marks(b)
    build_strokes(b)
    build_latin(b)
    build_cyrillic(b)
    rename(font)
    font['post'].formatType = 2.0
    font.recalcTimestamp = False
    font.save(output)
    print(f'{output}: {len(b.added)} code points added, {len(font.getBestCmap())} mapped')
    if proof:
        write_proof(output, sorted(b.added), proof)


def write_proof(path, codepoints, out):
    from PIL import Image, ImageDraw, ImageFont
    font = ImageFont.truetype(path, 64)
    label = ImageFont.truetype(path, 18)
    letters = [chr(c) for c in codepoints if not 0x0430 <= c <= 0x045F]
    rows = [''.join(letters[i:i + 24]) for i in range(0, len(letters), 24)]
    samples = ['ZAŻÓŁĆ GĘŚLĄ JAŹŃ', 'IĞDIR ŞİŞLİ ÇÖĞÜŞ', 'TIẾNG VIỆT: ĐƯỢC NGƯỜI', 'tiếng việt: được người',
               'СЪЕШЬ ЖЕ ЕЩЁ ЭТИХ МЯГКИХ', 'ФРАНЦУЗСКИХ БУЛОК, ДА ВЫПЕЙ ЧАЮ', 'НОВЫЙ РЕКОРД  ЙЦУКЕНГШЩЗХЪ']
    lines = rows + [''] + samples
    image = Image.new('L', (1900, 90 * len(lines) + 40), 0)
    draw = ImageDraw.Draw(image)
    for i, line in enumerate(lines):
        draw.text((20, 20 + i * 90), line, font=font, fill=255)
    draw.text((1600, 10), FAMILY, font=label, fill=160)
    image.save(out)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--source', default=SOURCE)
    parser.add_argument('--output', default=OUTPUT)
    parser.add_argument('--proof', help='also write a PNG sheet of every added letter')
    args = parser.parse_args()
    build(args.source, args.output, args.proof)
