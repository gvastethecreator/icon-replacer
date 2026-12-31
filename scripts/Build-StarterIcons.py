"""Draw the starter collections: src/IconReplacer.App/Assets/Starter/<Collection>/<name>.ico

Every shape here is drawn from scratch. Pass --sheet <file.png> to also write a contact sheet.
"""
import argparse
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

SIZE = 1024  # drawing grid; every output is a reduction of it
SIZES = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
ROOT = Path(__file__).resolve().parents[1] / "src/IconReplacer.App/Assets/Starter"

COLORS = {
    "red": (226, 60, 58), "orange": (240, 128, 44), "amber": (244, 180, 60), "lime": (158, 196, 60),
    "purple": (146, 92, 206), "magenta": (204, 72, 164), "pink": (240, 146, 184), "brown": (150, 102, 70),
    "sand": (214, 190, 150), "silver": (194, 196, 200), "graphite": (104, 106, 112), "black": (52, 53, 57),
}
SYMBOLS = {
    "star": "amber", "heart": "red", "document": "silver", "image": "orange", "music": "purple",
    "download": "lime", "code": "graphite", "lock": "pink", "home": "sand", "video": "magenta",
    "game": "purple", "book": "brown", "briefcase": "brown", "camera": "graphite", "people": "orange",
    "money": "lime", "check": "lime", "clock": "sand", "cloud": "silver", "archive": "amber",
}


def bezier(p0, p1, p2, p3, steps=28):
    for i in range(steps + 1):
        t = i / steps
        u = 1 - t
        yield tuple(u**3 * a + 3 * u * u * t * b + 3 * u * t * t * c + t**3 * d for a, b, c, d in zip(p0, p1, p2, p3))


def rounded(points, radius):
    """Round each corner of a closed polygon with a curve that starts `radius` before it."""
    out = []
    count = len(points)
    for i, corner in enumerate(points):
        before, after = points[i - 1], points[(i + 1) % count]

        def toward(other):
            dx, dy = other[0] - corner[0], other[1] - corner[1]
            length = math.hypot(dx, dy)
            r = min(radius, length / 2)
            return corner[0] + dx / length * r, corner[1] + dy / length * r

        start, end = toward(before), toward(after)
        k = 0.55
        out += bezier(start, *[tuple(p + (c - p) * k for p, c in zip(e, corner)) for e in (start, end)], end)
    return out


def shade(color, amount):
    target = 255 if amount > 0 else 0
    return tuple(round(c + (target - c) * abs(amount)) for c in color)


def gradient(mask, top, bottom):
    ramp = Image.new("RGB", (1, SIZE))
    for y in range(SIZE):
        t = min(1, max(0, (y - 250) / 620))
        ramp.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    layer = ramp.resize((SIZE, SIZE)).convert("RGBA")
    layer.putalpha(mask)
    return layer


def polygon(points):
    mask = Image.new("L", (SIZE, SIZE))
    ImageDraw.Draw(mask).polygon([tuple(p) for p in points], fill=255)
    return mask


def folder(color):
    back = polygon(rounded([(64, 176), (404, 176), (492, 272), (960, 272), (960, 820), (64, 820)], 64))
    front_shape = rounded([(64, 396), (404, 396), (492, 340), (960, 340), (960, 868), (64, 868)], 68)
    front = polygon(front_shape)
    image = gradient(back, shade(color, -0.24), shade(color, -0.36))

    # The front sheet casts a soft shadow on the back one.
    shadow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    shadow.putalpha(front.filter(ImageFilter.GaussianBlur(22)).point(lambda v: v * 0.42))
    shadow.putalpha(Image.composite(shadow.getchannel("A"), Image.new("L", (SIZE, SIZE)), back))
    image = Image.alpha_composite(image, shadow)
    image = Image.alpha_composite(image, gradient(front, shade(color, 0.16), shade(color, -0.06)))

    lower = polygon([(x, y + 20) for x, y in front_shape])
    rim = Image.composite(front, Image.new("L", (SIZE, SIZE)), lower.point(lambda v: 255 - v))
    light = Image.new("RGBA", (SIZE, SIZE), shade(color, 0.55) + (0,))
    light.putalpha(rim)
    return Image.alpha_composite(image, light)


class Pen:
    """Marks are drawn on a 100 x 100 field centred on the front of the folder."""

    def __init__(self, ink):
        self.image = Image.new("RGBA", (SIZE, SIZE), ink + (0,))
        self.mask = Image.new("L", (SIZE, SIZE))
        self.draw = ImageDraw.Draw(self.mask)

    def at(self, x, y):
        return 512 + (x - 50) * 4.1, 618 + (y - 50) * 4.1

    def line(self, *points, width=9, fill=255):
        placed = [self.at(*p) for p in points]
        w = width * 4.1
        self.draw.line(placed, fill=fill, width=round(w), joint="curve")
        for x, y in placed:
            self.draw.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=fill)

    def shape(self, *points, radius=5, fill=255):
        self.draw.polygon(rounded([self.at(*p) for p in points], radius * 4.1), fill=fill)

    def box(self, x0, y0, x1, y1, radius=8, fill=255):
        self.draw.rounded_rectangle((*self.at(x0, y0), *self.at(x1, y1)), radius=radius * 4.1, fill=fill)

    def disc(self, x, y, r, fill=255):
        self.draw.ellipse((*self.at(x - r, y - r), *self.at(x + r, y + r)), fill=fill)

    def curve(self, *points, fill=255):
        path = [self.at(*points[0])]
        for i in range(1, len(points), 3):
            path += bezier(path[-1], *[self.at(*p) for p in points[i:i + 3]])
        self.draw.polygon(path, fill=fill)

    def finish(self):
        self.image.putalpha(self.mask)
        return self.image


def star(p):
    p.shape(*[(50 + math.sin(math.pi * i / 5) * r, 52 - math.cos(math.pi * i / 5) * r)
              for i in range(10) for r in [46 if i % 2 == 0 else 20]], radius=5)


def heart(p):
    p.curve((50, 92), (20, 70), (6, 52), (6, 34), (6, 18), (18, 8), (31, 8), (39, 8), (46, 12), (50, 20),
            (54, 12), (61, 8), (69, 8), (82, 8), (94, 18), (94, 34), (94, 52), (80, 70), (50, 92))


def document(p):
    p.shape((20, 6), (60, 6), (82, 28), (82, 94), (20, 94), radius=8)
    for y, right in ((46, 68), (62, 68), (78, 52)):
        p.line((34, y), (right, y), width=7, fill=0)


def image(p):
    p.box(6, 14, 94, 86, 12)
    p.disc(32, 38, 9, fill=0)
    p.shape((16, 77), (40, 53), (52, 64), (68, 44), (85, 66), (85, 77), radius=3, fill=0)


def music(p):
    p.line((36, 78), (36, 20), (84, 11), (84, 68), width=10)
    p.line((36, 28), (84, 19), width=14)
    p.disc(25, 79, 15)
    p.disc(73, 70, 15)


def download(p):
    p.line((50, 10), (50, 60), width=13)
    p.line((27, 40), (50, 63), (73, 40), width=13)
    p.line((14, 88), (86, 88), width=13)


def code(p):
    p.line((30, 24), (6, 50), (30, 76), width=12)
    p.line((70, 24), (94, 50), (70, 76), width=12)
    p.line((58, 14), (42, 86), width=11)


def lock(p):
    p.disc(50, 32, 27)
    p.disc(50, 32, 15, fill=0)
    p.box(35, 32, 65, 46, 0, fill=0)
    p.box(23, 30, 34, 50, 0)
    p.box(66, 30, 77, 50, 0)
    p.box(14, 44, 86, 94, 12)
    p.disc(50, 65, 8, fill=0)
    p.line((50, 67), (50, 78), width=7, fill=0)


def home(p):
    p.line((8, 50), (50, 13), (92, 50), width=12)
    p.shape((22, 48), (50, 24), (78, 48), (78, 92), (22, 92), radius=5)
    p.box(41, 62, 59, 94, 3, fill=0)


def video(p):
    p.box(4, 22, 68, 78, 13)
    p.shape((72, 44), (96, 27), (96, 73), (72, 56), radius=5)


def game(p):
    p.box(2, 26, 98, 78, 26)
    p.line((20, 52), (40, 52), width=8, fill=0)
    p.line((30, 42), (30, 62), width=8, fill=0)
    p.disc(66, 59, 6, fill=0)
    p.disc(79, 45, 6, fill=0)


def book(p):
    p.shape((4, 18), (26, 13), (47, 22), (47, 90), (26, 81), (4, 86), radius=5)
    p.shape((96, 18), (74, 13), (53, 22), (53, 90), (74, 81), (96, 86), radius=5)


def briefcase(p):
    p.box(32, 8, 68, 40, 9)
    p.box(41, 17, 59, 40, 3, fill=0)
    p.box(4, 26, 96, 88, 11)
    p.box(4, 54, 96, 60, 0, fill=0)
    p.box(42, 48, 58, 66, 3)


def camera(p):
    p.shape((30, 12), (70, 12), (78, 32), (22, 32), radius=5)
    p.box(4, 24, 96, 86, 12)
    p.disc(50, 55, 22, fill=0)
    p.disc(50, 55, 13)


def people(p):
    p.disc(68, 30, 14)
    p.curve((50, 88), (50, 62), (56, 52), (70, 52), (86, 52), (96, 64), (96, 82), (96, 86), (94, 88), (90, 88), (76, 88), (64, 88), (50, 88))
    p.disc(35, 28, 24, fill=0)
    p.disc(35, 28, 18)
    p.curve((-3, 96), (-3, 62), (12, 44), (35, 44), (58, 44), (73, 62), (73, 96), (50, 96), (20, 96), (-3, 96), fill=0)
    p.curve((3, 82), (3, 62), (16, 51), (35, 51), (54, 51), (67, 62), (67, 82), (67, 86), (65, 88), (61, 88), (44, 88), (26, 88), (9, 88), (5, 88), (3, 86), (3, 82))


def money(p):
    p.box(2, 20, 98, 80, 10)
    p.disc(50, 50, 17, fill=0)
    p.disc(50, 50, 9)
    p.disc(18, 50, 5, fill=0)
    p.disc(82, 50, 5, fill=0)


def check(p):
    p.line((12, 54), (39, 80), (88, 24), width=16)


def clock(p):
    p.disc(50, 50, 45)
    p.line((50, 24), (50, 52), (68, 62), width=9, fill=0)


def cloud(p):
    p.disc(28, 60, 22)
    p.disc(50, 42, 27)
    p.disc(75, 60, 20)
    p.box(26, 52, 76, 82, 8)


def archive(p):
    p.box(4, 12, 96, 36, 7)
    p.box(11, 42, 89, 90, 9)
    p.line((38, 58), (62, 58), width=9, fill=0)


def save(picture, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    frames = [picture.resize((s, s), Image.Resampling.LANCZOS) for s in SIZES]
    frames[-1].save(path, format="ICO", sizes=[(s, s) for s in SIZES], append_images=frames[:-1])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sheet", type=Path)
    args = parser.parse_args()
    made = []
    for name, color in COLORS.items():
        made.append(folder(color))
        save(made[-1], ROOT / "Colors" / f"{name}.ico")
    for name, color in SYMBOLS.items():
        base = COLORS[color]
        pen = Pen(shade(base, -0.62) if sum(base) > 330 else shade(base, 0.72))
        globals()[name](pen)
        made.append(Image.alpha_composite(folder(base), pen.finish()))
        save(made[-1], ROOT / "Symbols" / f"{name}.ico")
    if args.sheet:
        sheet = Image.new("RGB", (8 * 150, 4 * 150 + 4 * 44), (17, 17, 17))
        for i, picture in enumerate(made):
            x, y = i % 8 * 150, i // 8 * 194
            for size, dx, dy in ((128, 11, 6), (32, 30, 146), (16, 84, 154)):
                small = picture.resize((size, size), Image.Resampling.LANCZOS)
                sheet.paste(small, (x + dx, y + dy), small)
        sheet.save(args.sheet)
    print(len(made), "icons,", sum(f.stat().st_size for f in ROOT.rglob("*.ico")) // 1024, "KB")


if __name__ == "__main__":
    main()
