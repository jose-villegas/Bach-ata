"""Draws Assets/Art/UI/Cog.png: the options button's cog.

An outline in white over a soft glow in alpha, like the other UI icons (LifeShip.png); the
material tints it. Eight teeth around a ring with a hole, drawn as a signed distance at 4x and
averaged down.

    python Tools/art/cog.py
"""
import math
import sys
from pathlib import Path

from PIL import Image

SIZE = 64
SUPERSAMPLE = 4
TEETH = 8
OUTER = 0.40       # tooth tips, as a fraction of the icon
BODY = 0.30        # the ring between the teeth
HOLE = 0.13        # the hole in the middle
TOOTH = 0.42       # a tooth's share of its slice of the circle
STROKE = 0.028     # the outline's half-width
GLOW = 0.35
GLOW_FALLOFF = 0.022


def outline_distance(x, y):
    """Distance from (x, y), centred, to the cog's outline."""
    r = math.hypot(x, y)
    angle = math.atan2(y, x) % (2 * math.pi / TEETH) / (2 * math.pi / TEETH)
    on_tooth = abs(angle - 0.5) < TOOTH / 2
    rim = OUTER if on_tooth else BODY
    edge = abs(r - rim)
    # The tooth's flanks: radial lines between the body and the tip.
    if BODY <= r <= OUTER:
        for side in (0.5 - TOOTH / 2, 0.5 + TOOTH / 2):
            arc = abs(angle - side) * 2 * math.pi / TEETH * r
            edge = min(edge, arc)
    return min(edge, abs(r - HOLE))


def alpha(x, y):
    d = outline_distance(x, y)
    core = 1.0 if d < STROKE else max(0.0, 1.0 - (d - STROKE) / 0.01)
    glow = GLOW * math.exp(-max(d - STROKE, 0.0) / GLOW_FALLOFF)
    return min(1.0, max(core, glow))


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("Assets/Art/UI/Cog.png")
    image = Image.new("RGBA", (SIZE, SIZE), (255, 255, 255, 0))
    pixels = image.load()
    n = SUPERSAMPLE
    for py in range(SIZE):
        for px in range(SIZE):
            total = 0.0
            for sy in range(n):
                for sx in range(n):
                    x = (px + (sx + 0.5) / n) / SIZE - 0.5
                    y = (py + (sy + 0.5) / n) / SIZE - 0.5
                    total += alpha(x, y)
            pixels[px, py] = (255, 255, 255, round(255 * total / (n * n)))
    image.save(out)
    print(out)


if __name__ == "__main__":
    main()
