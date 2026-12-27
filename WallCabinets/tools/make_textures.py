"""Draws the wall cabinets' textures: python make_textures.py (needs Pillow).

Each cabinet gets _north (its front, on a wall to the north), _south (only its top edge shows), _east (from the side; the game
mirrors it for west) and _MenuIcon. The outlines sit where VGE's wall tool cabinet has them in its 128x128 textures, so one set
of draw offsets places them all. Everything is drawn here from scratch; no other mod's art is used.
"""
import math
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFilter

OUT = Path(__file__).resolve().parent.parent / "mod/Textures/Things/Building/WallCabinets"
SIZE, S = 128, 8          # texture size, and how much larger it's drawn before scaling down
LINE = (0, 0, 0, 255)
INK = (44, 44, 46)


def shade(c, f):
    return tuple(max(0, min(255, round(v * f))) for v in c[:3])


class Pen:
    """Draws in texture pixels; `at` maps a unit box (0..1) onto a rectangle."""

    def __init__(self):
        self.im = Image.new("RGBA", (SIZE * S, SIZE * S))
        self.d = ImageDraw.Draw(self.im)

    def poly(self, pts, fill, line=None, w=0):
        p = [(x * S, y * S) for x, y in pts]
        self.d.polygon(p, fill=fill)
        if line:
            self.d.line(p + p[:2], fill=line, width=round(w * S), joint="curve")

    def rect(self, x0, y0, x1, y1, fill, line=None, w=0, r=0):
        self.d.rounded_rectangle([x0 * S, y0 * S, x1 * S - 1, y1 * S - 1], r * S, fill, line, round(w * S))

    def oval(self, cx, cy, rx, ry, fill, line=None, w=0):
        self.d.ellipse([(cx - rx) * S, (cy - ry) * S, (cx + rx) * S, (cy + ry) * S], fill, line, round(w * S))

    def stroke(self, pts, colour, w, edge=0.9):
        """A round-ended line with a dark edge."""
        for c, width in ((INK, w + 2 * edge), (colour, w)):
            p = [(x * S, y * S) for x, y in pts]
            self.d.line(p, fill=c, width=round(width * S), joint="curve")
            r = width * S / 2
            for x, y in (p[0], p[-1]):
                self.d.ellipse([x - r, y - r, x + r, y + r], fill=c)

    def glow(self, x0, y0, x1, y1, amount=40):
        """A soft highlight in the middle of a panel, like the vanilla cabinets' sheen."""
        light = Image.new("L", self.im.size)
        ImageDraw.Draw(light).ellipse([(x0 + (x1 - x0) * .2) * S, (y0 - (y1 - y0) * .1) * S,
                                       (x1 - (x1 - x0) * .2) * S, (y1 + (y1 - y0) * .1) * S], fill=amount)
        light = light.filter(ImageFilter.GaussianBlur((x1 - x0) * S / 9))
        panel = Image.new("L", self.im.size)
        ImageDraw.Draw(panel).rectangle([x0 * S, y0 * S, x1 * S - 1, y1 * S - 1], fill=255)
        white = Image.new("RGBA", self.im.size, (255, 255, 255, 0))
        white.putalpha(ImageChops.multiply(light, panel))
        self.im.alpha_composite(white)
        self.d = ImageDraw.Draw(self.im)

    def save(self, name):
        self.im.resize((SIZE, SIZE), Image.LANCZOS).save(OUT / f"{name}.png", optimize=True)


# What hangs on each front. x, y is the panel's top left and k the scale; a panel is 85 x 30 units
def turn(cx, cy, deg, pts):
    a = math.radians(deg)
    return [(cx + x * math.cos(a) - y * math.sin(a), cy + x * math.sin(a) + y * math.cos(a)) for x, y in pts]


def hammer(p, x, y, k, deg, head, shaft):
    p.stroke(turn(x, y, deg, [(0, -4 * k), (0, 11 * k)]), shaft, 2.6 * k)
    p.poly(turn(x, y, deg, [(-6.5 * k, -10 * k), (6.5 * k, -10 * k), (6.5 * k, -3.5 * k), (-6.5 * k, -3.5 * k)]), head, INK, 1.1)


def wrench(p, x, y, k, deg, c):
    p.stroke(turn(x, y, deg, [(0, -6 * k), (0, 11 * k)]), c, 3 * k)
    hx, hy = turn(x, y, deg, [(0, -7 * k)])[0]
    p.oval(hx, hy, 5.2 * k, 5.2 * k, c, INK, 1.1)
    p.poly(turn(x, y, deg, [(-1.9 * k, -13.5 * k), (1.9 * k, -13.5 * k), (1.9 * k, -6.5 * k), (-1.9 * k, -6.5 * k)]), INK)


def drug(p, x, y, k):
    p.rect(x + 8 * k, y + 15 * k, x + 45 * k, y + 27 * k, (176, 180, 182), INK, 1.1, 1.5)
    for i, c in enumerate([(112, 158, 128), (110, 126, 170), (112, 158, 128)]):
        cx = x + (15 + 11.5 * i) * k
        p.rect(cx - 3.6 * k, y + 3 * k, cx + 3.6 * k, y + 23 * k, (214, 222, 224), INK, 1.1, 3.4 * k)
        p.rect(cx - 2.6 * k, y + 10 * k, cx + 2.6 * k, y + 22 * k, c, r=2.4 * k)
    cx = x + 64 * k
    p.poly([(cx - 3 * k, y + 4 * k), (cx + 3 * k, y + 4 * k), (cx + 3 * k, y + 12 * k), (cx + 11 * k, y + 27 * k),
            (cx - 11 * k, y + 27 * k), (cx - 3 * k, y + 12 * k)], (214, 222, 224), INK, 1.2)
    p.poly([(cx - 5.4 * k, y + 18 * k), (cx + 5.4 * k, y + 18 * k), (cx + 9.4 * k, y + 26 * k), (cx - 9.4 * k, y + 26 * k)], (178, 140, 92))
    p.rect(cx - 4.2 * k, y + 2.5 * k, cx + 4.2 * k, y + 5.5 * k, (150, 154, 156), INK, 0.9, 1)


def fabrication(p, x, y, k):
    p.rect(x + 7 * k, y + 4 * k, x + 39 * k, y + 27 * k, (96, 98, 102), INK, 1.2, 2)
    p.rect(x + 10 * k, y + 7 * k, x + 36 * k, y + 24 * k, (24, 40, 44))
    p.d.line([((x + a * k) * S, (y + b * k) * S) for a, b in [(12, 19), (17, 19), (20, 11), (24, 21), (27, 15), (34, 15)]],
             fill=(104, 206, 190), width=round(1.4 * S), joint="curve")
    cx, cy = x + 60 * k, y + 15.5 * k
    for i in (-6, 0, 6):
        p.rect(cx - 13 * k, cy + i * k - 1.2, cx + 13 * k, cy + i * k + 1.2, (190, 164, 92))
        p.rect(cx + i * k - 1.2, cy - 13 * k, cx + i * k + 1.2, cy + 13 * k, (190, 164, 92))
    p.rect(cx - 9.5 * k, cy - 9.5 * k, cx + 9.5 * k, cy + 9.5 * k, (74, 92, 78), INK, 1.2, 1.2)
    p.rect(cx - 4.5 * k, cy - 4.5 * k, cx + 4.5 * k, cy + 4.5 * k, (138, 142, 144), INK, 0.9, 0.6)


def sink(p, x, y, k):
    for cx in (22, 63):
        p.rect(x + (cx - 16) * k, y + 11 * k, x + (cx + 16) * k, y + 28 * k, (150, 154, 157), INK, 1.2, 6 * k)
        p.rect(x + (cx - 13) * k, y + 14.5 * k, x + (cx + 13) * k, y + 26.5 * k, (206, 210, 212), r=4.5 * k)
        p.oval(x + cx * k, y + 21 * k, 2.4 * k, 1.8 * k, (84, 86, 88))
    p.stroke([(x + 42.5 * k, y + 24 * k), (x + 42.5 * k, y + 6 * k), (x + 33 * k, y + 6 * k), (x + 33 * k, y + 11 * k)], (112, 116, 120), 3 * k)
    p.oval(x + 49 * k, y + 8 * k, 2.8 * k, 2.8 * k, (176, 72, 64), INK, 0.9)


def machining(p, x, y, k):
    steel = (150, 154, 158)
    wrench(p, x + 14 * k, y + 16.5 * k, k, -18, steel)
    hammer(p, x + 34 * k, y + 15 * k, k, 14, steel, (142, 104, 70))
    cx, cy = x + 62 * k, y + 15.5 * k
    p.poly([(cx + r * k * math.cos(math.radians(a)), cy + r * k * math.sin(math.radians(a)))
            for i in range(8) for a, r in ((i * 45 - 14, 9), (i * 45 - 9, 13), (i * 45 + 9, 13), (i * 45 + 14, 9))], steel, INK, 1.2)
    p.oval(cx, cy, 4.2 * k, 4.2 * k, (52, 74, 86), INK, 1.1)


def smithy(p, x, y, k):
    iron = (132, 134, 136)
    hammer(p, x + 15 * k, y + 15.5 * k, 1.05 * k, -12, iron, (128, 92, 62))
    cx = x + 39 * k
    p.stroke([(cx - 5 * k, y + 27 * k), (cx + 1.5 * k, y + 13 * k), (cx - 5 * k, y + 8 * k), (cx - 1 * k, y + 3.5 * k)], iron, 2.2 * k)
    p.stroke([(cx + 5 * k, y + 27 * k), (cx - 1.5 * k, y + 13 * k), (cx + 5 * k, y + 8 * k), (cx + 1 * k, y + 3.5 * k)], iron, 2.2 * k)
    ax = x + 65 * k
    p.poly([(ax - 15 * k, y + 8 * k), (ax + 12 * k, y + 8 * k), (ax + 12 * k, y + 14 * k), (ax + 5 * k, y + 17 * k), (ax + 5 * k, y + 21 * k),
            (ax + 10 * k, y + 27 * k), (ax - 9 * k, y + 27 * k), (ax - 4 * k, y + 21 * k), (ax - 4 * k, y + 17 * k)], (106, 108, 112), INK, 1.2)


def tailor(p, x, y, k):
    for i, c in enumerate([(204, 84, 72), (92, 150, 88), (90, 120, 172)]):
        cx = x + (13 + 13.5 * i) * k
        p.rect(cx - 4.2 * k, y + 7 * k, cx + 4.2 * k, y + 24 * k, c, INK, 1.1, 1)
        for j in (11, 15, 19):
            p.rect(cx - 3.2 * k, y + j * k, cx + 3.2 * k, y + j * k + 0.9, shade(c, 0.74))
        for j in (4.5, 23):
            p.rect(cx - 5.6 * k, y + j * k, cx + 5.6 * k, y + (j + 3.6) * k, (176, 140, 98), INK, 1, 1)
    cx, cy = x + 65 * k, y + 14 * k
    steel = (208, 212, 214)
    p.stroke([(cx + 13 * k, cy - 7 * k), (cx - 4 * k, cy + 3.5 * k)], steel, 2.8 * k)
    p.stroke([(cx + 13 * k, cy + 8 * k), (cx - 4 * k, cy - 2.5 * k)], steel, 2.8 * k)
    for dy in (-6, 7):
        p.oval(cx - 9 * k, cy + dy * k, 5.6 * k, 4.8 * k, (72, 74, 78), INK, 0.8)
        p.oval(cx - 9 * k, cy + dy * k, 2.7 * k, 2.1 * k, BODY["TailorCabinet"])


BODY = {
    "DrugCabinet": (190, 194, 196),
    "FabricationCabinet": (108, 106, 106),
    "KitchenSinkCabinet": (182, 184, 188),
    "MachiningCabinet": (62, 102, 118),
    "SmithyCabinet": (96, 74, 74),
    "TailorCabinet": (166, 160, 152),
}
MOTIF = {"DrugCabinet": drug, "FabricationCabinet": fabrication, "KitchenSinkCabinet": sink,
         "MachiningCabinet": machining, "SmithyCabinet": smithy, "TailorCabinet": tailor}


def front(name, x0, y0, x1, y1):
    """The front in a box: a panel with the motif over two drawers."""
    p, c, k = Pen(), BODY[name], (x1 - x0) / 91
    p.rect(x0, y0, x1, y1, c)
    split = y1 - 23 * k
    p.glow(x0, y0, x1, split, 90)
    MOTIF[name](p, x0 + 3 * k, y0 + 2.5 * k, k)
    p.rect(x0, split, x1, y1, shade(c, 0.86))
    for i in range(2):
        t = split + (1.5 + 9.5 * i) * k
        p.rect(x0 + 5 * k, t, x1 - 5 * k, t + 8.3 * k, shade(c, 0.95), shade(c, 0.6), 1.2)
        p.rect((x0 + x1) / 2 - 13 * k, t + 2.6 * k, (x0 + x1) / 2 + 13 * k, t + 5.4 * k, shade(c, 1.25))
        p.rect((x0 + x1) / 2 - 13 * k, t + 4.6 * k, (x0 + x1) / 2 + 13 * k, t + 5.8 * k, shade(c, 0.6))
    p.d.rectangle([x0 * S, y0 * S, x1 * S - 1, y1 * S - 1], outline=LINE, width=3 * S)
    return p


def make(name):
    c = BODY[name]
    front(name, 19, 70, 110, 128).save(f"{name}_north")
    front(name, 15, 28, 113, 100).save(f"{name}_MenuIcon")

    p = Pen()
    p.rect(19, 12, 109, 43, c)
    p.glow(19, 12, 109, 43, 90)
    p.d.rectangle([19 * S, 12 * S, 109 * S - 1, 43 * S - 1], outline=LINE, width=3 * S)
    p.save(f"{name}_south")

    p = Pen()
    p.rect(12, 3, 42, 77, shade(c, 1.08))                                                # top
    p.glow(12, 3, 42, 77, 80)
    p.poly([(2.5, 30), (13, 3.5), (13, 76), (2.5, 102.5)], shade(c, 0.86))               # front, seen edge on
    for t in (0.3, 0.62):
        x = 2.5 + 10.5 * t
        dy = -26.5 * t
        p.d.line([(x * S, (30 + dy) * S), (x * S, (102.5 + dy) * S)], fill=shade(c, 0.6), width=round(1.1 * S))
    p.poly([(13, 76), (41.5, 76), (31, 102.5), (2.5, 102.5)], shade(c, 0.66))            # near side
    p.poly([(2.5, 30), (13, 3.5), (41.5, 3.5), (41.5, 76), (31, 102.5), (2.5, 102.5)], None, LINE, 3)
    p.save(f"{name}_east")


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for cabinet in BODY:
        make(cabinet)
