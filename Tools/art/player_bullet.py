"""Draws Assets/Art/Neon/PlayerBullet.png: the player's tracer.

A rounded, bright head at the top (the end that leads) that narrows and fades toward the tail, in
white over a soft glow in alpha; the material tints it. Drawn in world units over the prefab's
quad (0.25 x 0.6) at 4x and averaged down, so the taper is smooth.

    python Tools/art/player_bullet.py
"""
import math
import sys
from pathlib import Path

from PIL import Image

WIDTH, HEIGHT = 32, 128
SUPERSAMPLE = 4
QUAD = (0.25, 0.6)

HEAD = 0.14            # the head's centre, down from the top (fraction of the length)
TAIL = 0.97            # where the tail thins to nothing
CORE = 0.021           # the head's half-width, world units
TAPER = 0.75           # how fast the core narrows: higher holds the width longer, then pinches
FADE = 1.2             # how fast the core dims toward the tail
GLOW = 0.42            # the glow's strength at the core's edge
GLOW_FALLOFF = 0.016   # its falloff, world units
HALO = 0.22            # an extra glow around the head
HALO_FALLOFF = 0.035
EDGE = 0.004           # the core's soft edge
MARGIN = 0.03          # the glow fades out over this much inside the quad's edges, so no edge shows


def smoothstep(e0, e1, x):
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def alpha(x, y):
    """x across from the centre line, y down from the top, both in world units."""
    head_y = HEAD * QUAD[1]
    tail_y = TAIL * QUAD[1]
    t = min(max((y - head_y) / (tail_y - head_y), 0.0), 1.0)
    if y < head_y:
        distance = math.hypot(x, head_y - y) - CORE
        strength = 1.0
    else:
        distance = abs(x) - CORE * (1 - t) ** TAPER
        strength = (1 - t) ** FADE
    core = 1 - smoothstep(-EDGE, EDGE, distance)
    glow = GLOW * math.exp(-max(distance, 0.0) / GLOW_FALLOFF) * (1 - t) ** (FADE + 0.5)
    halo = HALO * math.exp(-math.hypot(x, y - head_y) / HALO_FALLOFF)
    inside = min(QUAD[0] / 2 - abs(x), y, QUAD[1] - y)
    return min(1.0, max(core * strength, glow) + halo) * smoothstep(0.0, MARGIN, inside)


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("Assets/Art/Neon/PlayerBullet.png")
    image = Image.new("RGBA", (WIDTH, HEIGHT), (255, 255, 255, 0))
    pixels = image.load()
    n = SUPERSAMPLE
    for py in range(HEIGHT):
        for px in range(WIDTH):
            total = 0.0
            for sy in range(n):
                for sx in range(n):
                    u = (px + (sx + 0.5) / n) / WIDTH - 0.5
                    v = (py + (sy + 0.5) / n) / HEIGHT
                    total += alpha(u * QUAD[0], v * QUAD[1])
            pixels[px, py] = (255, 255, 255, round(255 * total / (n * n)))
    image.save(out)
    print(out)


if __name__ == "__main__":
    main()
