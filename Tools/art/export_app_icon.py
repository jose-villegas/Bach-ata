"""Export the Unity icons and web favicon. Requires resvg-py and Pillow."""
from io import BytesIO
from pathlib import Path
from xml.etree import ElementTree as ET

from PIL import Image
import resvg_py


SOURCE = Path(__file__).with_name("AppIcon.svg")
ASSETS = SOURCE.parents[2] / "Assets"
ICONS = ASSETS / "Art" / "AppIcon"


def render(size, layer=None):
    svg = ET.parse(SOURCE).getroot()
    if layer:
        # Keep the ship and wingtips inside Android's 66 dp safe circle on a 108 dp layer.
        svg.set("viewBox", "-304 -304 1632 1632")
        for group in svg.findall("{*}g"):
            if group.get("id") != layer:
                svg.remove(group)
    png = resvg_py.svg_to_bytes(svg_string=ET.tostring(svg, encoding="unicode"), width=size * 2)
    image = Image.open(BytesIO(png)).resize((size, size), Image.Resampling.LANCZOS)
    return image if layer == "foreground" else image.convert("RGB")


if __name__ == "__main__":
    ICONS.mkdir(exist_ok=True)
    icon = render(1024)
    icon.save(ICONS / "Bach-ata.png")
    for layer in ("background", "foreground"):
        render(432, layer).save(ICONS / f"{layer.capitalize()}.png")
    icon.resize((64, 64), Image.Resampling.LANCZOS).save(ASSETS / "WebGLTemplates/Portrait/favicon.png")
