"""Rebuild the three neon pickup sprites with a bold rim and a legible centre at phone size."""
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter


SCALE = 16
RIM = 6.25


def stroke(mask, points, width, closed=True):
    draw = ImageDraw.Draw(mask)
    path = [(round(x * SCALE), round(y * SCALE)) for x, y in points]
    if closed:
        # Draw through the first corner so its join matches the other corners.
        path.extend(path[:2])
    pixels = round(width * SCALE)
    draw.line(path, 255, width=pixels, joint="curve")
    if not closed:
        r = pixels / 2
        for x, y in (path[0], path[-1]):
            draw.ellipse((x - r, y - r, x + r, y + r), 255)


def hexagon(x, y):
    return [(32, 32 - y), (32 + x, 32 - y / 2), (32 + x, 32 + y / 2),
            (32, 32 + y), (32 - x, 32 + y / 2), (32 - x, 32 - y / 2)]


def save(name, *paths):
    mask = Image.new("L", (64 * SCALE, 64 * SCALE))
    for path in paths:
        stroke(mask, *path)
    # Keep the halo low enough to leave the negative space inside the symbols open.
    halo = mask.filter(ImageFilter.GaussianBlur(3.2 * SCALE)).point(lambda a: a * 0.31)
    sprite = Image.new("RGBA", (64, 64), "white")
    sprite.putalpha(ImageChops.lighter(mask, halo).resize(sprite.size, Image.Resampling.BOX))
    sprite.save(Path("Assets/Art/Neon") / f"{name}Pickup.png")


if __name__ == "__main__":
    cross = [(26, 8), (38, 8), (38, 26), (56, 26), (56, 38), (38, 38),
             (38, 56), (26, 56), (26, 38), (8, 38), (8, 26), (26, 26)]
    arrow = [(22, 38), (32, 26), (42, 38)]
    ship = [(32, 19), (42.5, 40), (32, 38.5), (21.5, 40)]
    save("Health", (cross, RIM))
    save("Power", (hexagon(20.75, 23.75), RIM), (arrow, 6.75, False))
    save("Shield", (hexagon(21.75, 25.5), RIM), (ship, 5))
