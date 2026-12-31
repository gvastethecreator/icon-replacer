"""Turns captures of the app into the pictures of the README and the site.

python scripts/Build-SiteImages.py <captures>

<captures> holds the PNG files of scripts/ui-capture: panel, es-panel, library, es-library, changes, es-changes.
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
SITE = ROOT / "docs" / "assets"
PAGE, INK, QUIET = "#111111", "#f2f2f2", "#a8a8a8"


def rounded(picture: Image.Image, radius: int) -> Image.Image:
    # Drawn large and reduced, so the corners are smooth.
    mask = Image.new("L", (picture.width * 4, picture.height * 4))
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, mask.width - 1, mask.height - 1), radius * 4, fill=255)
    result = picture.convert("RGBA")
    result.putalpha(mask.resize(picture.size, Image.Resampling.LANCZOS))
    return result


def font(size: int, name: str) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(f"{name}.ttf", size)


def main(captures: Path) -> None:
    screenshots = SITE / "screenshots"
    screenshots.mkdir(parents=True, exist_ok=True)
    for name in ("panel", "library", "changes"):
        for source, suffix in ((name, ""), (f"es-{name}", ".es")):
            picture = Image.open(captures / f"{source}.png").convert("RGB")
            picture.save(screenshots / f"{name}{suffix}.webp", quality=88, method=6)
            print(name + suffix, picture.size)

    social = Image.new("RGB", (1200, 630), PAGE)
    draw = ImageDraw.Draw(social)
    original = Image.open(ROOT / "assets" / "icon.png").convert("RGBA")
    original.resize((192, 192), Image.Resampling.LANCZOS).save(SITE / "app-icon.webp", lossless=True)
    icon = original.resize((76, 76), Image.Resampling.LANCZOS)
    social.paste(icon, (80, 96), icon)
    draw.text((174, 109), "Icon Replacer", INK, font(36, "seguisb"))
    draw.multiline_text((78, 214), "Change the icon\nof any folder.", INK, font(76, "seguisb"), spacing=4)
    draw.text((82, 446), "Right-click, pick one, done.", QUIET, font(32, "segoeui"))
    panel = Image.open(captures / "panel.png").convert("RGB")
    height = 570
    panel = rounded(panel.resize((round(panel.width * height / panel.height), height), Image.Resampling.LANCZOS), 14)
    social.paste(panel, (1200 - panel.width - 64, 30), panel)
    social.save(SITE / "social.png", optimize=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
