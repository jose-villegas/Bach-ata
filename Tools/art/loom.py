"""Draw the Loom's crossed outline as white with a soft alpha halo, like the other neon sprites."""
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter


def main():
    scale = 8
    corners = [(10, 32), (21, 17), (43, 47), (54, 32), (43, 17), (21, 47)]
    path = [(x * scale, y * scale) for x, y in corners + corners[:2]]
    mask = Image.new("L", (64 * scale, 64 * scale))
    ImageDraw.Draw(mask).line(path, 255, width=2 * scale, joint="curve")
    glow = mask.filter(ImageFilter.GaussianBlur(3.2 * scale)).point(lambda a: a * 0.72)
    sprite = Image.new("RGBA", (64, 64), "white")
    sprite.putalpha(ImageChops.lighter(mask, glow).resize(sprite.size, Image.Resampling.BOX))
    sprite.save(Path("Assets/Art/Neon/Loom.png"))


if __name__ == "__main__":
    main()
