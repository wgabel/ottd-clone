"""Writes the example designs of the linework tool: python3 make.py

Each design is one half that is mirrored. See ../FORMAT.md for the files.
"""
import json
import math
from pathlib import Path

COPPER = "#b5765f"
LIGHT = "#e3ac8f"
HERE = Path(__file__).resolve().parent
# The game reads the drawings that lie here.
GAME = HERE.parents[2] / "src" / "Transport.Client.Godot" / "linework"


def p(x, y, i=None, o=None):
    r = {"x": round(x, 3), "y": round(y, 3)}
    for key, h in (("i", i), ("o", o)):
        if h:
            r[key] = {"x": round(h[0], 3), "y": round(h[1], 3)}
    return r


def line(name, *pts, **style):
    return {"name": name, "line": {**style, "pts": [q if isinstance(q, dict) else p(*q) for q in pts]}}


def shape(name, *pts, **style):
    return line(name, *pts, closed=True, **style)


def solid(name, *pts, **style):
    return shape(name, *pts, fill=True, width=1, **style)


def group(name, *kids):
    return {"name": name, "kids": [k for kid in kids for k in (kid if isinstance(kid, list) else [kid])]}


def polar(cx, cy, r, degrees):
    a = math.radians(degrees)
    return cx + r * math.cos(a), cy + r * math.sin(a)


def arc(cx, cy, r, a0, a1):
    """Points along a circle. 0 degrees is right and 270 is up."""
    n = max(1, math.ceil(abs(a1 - a0) / 45))
    step = (a1 - a0) / n
    k = 4 / 3 * math.tan(math.radians(step) / 4) * r
    pts = []
    for j in range(n + 1):
        a = math.radians(a0 + step * j)
        t = (-math.sin(a) * k, math.cos(a) * k)
        pts.append(p(cx + r * math.cos(a), cy + r * math.sin(a), (-t[0], -t[1]) if j else None, t if j < n else None))
    return pts


def circle(name, cx, cy, r, **style):
    pts = arc(cx, cy, r, 0, 360)
    pts[0]["i"] = pts.pop()["i"]
    return shape(name, *pts, **style)


def polygon(cx, cy, r, n, turn=0.0):
    return [polar(cx, cy, r, turn + 360 / n * k) for k in range(n)]


def diamond(cx, cy, w, h):
    return [(cx, cy - h), (cx + w, cy), (cx, cy + h), (cx - w, cy)]


def spark(name, cx, cy, r):
    """A star with four points and hollow sides."""
    c = r * 0.8
    return shape(name, p(cx, cy - r, (0, c), (0, c)), p(cx + r, cy, (-c, 0), (-c, 0)),
                 p(cx, cy + r, (0, -c), (0, -c)), p(cx - r, cy, (c, 0), (c, 0)), fill=True, width=.5)


def flip(node, x=True, y=False):
    n = json.loads(json.dumps(node))
    if "line" in n:
        for q in n["line"]["pts"]:
            for v in (q, q.get("i"), q.get("o")):
                if v:
                    v["x"] = -v["x"] if x else v["x"]
                    v["y"] = -v["y"] if y else v["y"]
    n["kids"] = [flip(k, x, y) for k in n.get("kids", [])]
    return n


def both(right):
    left = flip(right)
    right["name"], left["name"] = right["name"] + " right", left["name"] + " left"
    return [left, right]


def save(name, *layers, folder=None, **style):
    text = json.dumps({"format": "linework", "version": 1, "style": {"color": COPPER, "width": 2, **style},
                       "layers": [k for l in layers for k in (l if isinstance(l, list) else [l])]}, separators=(",", ":"))
    ((folder or HERE) / (name + ".json")).write_text(text.replace('{"name"', '\n{"name"') + "\n")


def fan():
    cy, n = 40, 10
    angles = [180 + 180 / n * k for k in range(n + 1)]
    reach = [52 + 44 * math.sin(math.radians(a - 180)) for a in angles]
    tips = []
    for k, a in enumerate(angles):
        x, y = polar(0, cy, reach[k], a)
        out = (math.cos(math.radians(a)) * 13, math.sin(math.radians(a)) * 13)
        tips.append(p(x, y, out if k else None, out if k < n else None))
    rays = [line(f"Ray {k + 1}", polar(0, cy, 18, a), polar(0, cy, reach[k], a), width=1.5) for k, a in enumerate(angles)]
    centre = group("Fan", line("Shell", *tips), rays,
                   shape("Sun", *arc(0, cy, 11, 180, 360), fill=True, width=1), line("Sun ring", *arc(0, cy, 18, 180, 360)), line("Base", (-52, cy), (52, cy)))
    side = group("Side",
                 line("Outline", (72, -20), (300, -20), (330, 10), (300, cy), (52, cy)), line("Upper rail", (84, -12), (270, -12), width=1),
                 line("Lower rail", (84, 32), (270, 32), width=1),
                 shape("Diamond", *diamond(112, 10, 16, 16)), solid("Diamond heart", *diamond(112, 10, 8, 8)),
                 line("Post 1", (84, -12), (84, 32), width=1), line("Post 2", (140, -12), (140, 32), width=1),
                 [line(f"Step {k + 1}", (152, y), (x, y), dots="end", dot=6) for k, (y, x) in enumerate([(-2, 236), (10, 268), (22, 236)])],
                 line("Inner tail", (286, -12), (308, 10), (286, 32), width=1),
                 solid("Arrow", (338, -8), (356, 10), (338, 28)), solid("Tip", *diamond(368, 10, 5, 5)))
    save("fan-divider", both(side), centre)


def hexagon():
    r = 46
    outer = polygon(0, 0, r, 6, 30)
    inner = polygon(0, 0, r * .5, 6, 0)
    facets = [line(f"Facet {k + 1}", outer[k], inner[k], (0, 0), width=1.5) for k in range(6)]
    facets += [line(f"Edge {k + 1}", outer[k], inner[(k + 1) % 6], width=1.5) for k in range(6)]
    centre = group("Gem", shape("Rim", *polygon(0, 0, r + 7, 6, 30), width=1), shape("Hexagon", *outer), shape("Table", *inner, width=1.5), facets)
    wing = [line(f"Rib {k}", (56, 24 * k / 3), (134, 11 * k / 3), width=1.5) for k in range(-3, 4)]
    side = group("Side", wing,
                 line("Wing", (52, -30), (138, -12), (138, 12), (52, 30)),
                 solid("Upper fin", (52, -37), (84, -30), (52, -46)), solid("Lower fin", (52, 37), (84, 30), (52, 46)),
                 solid("Wedge", (146, -14), (162, 0), (146, 14)),
                 line("Upper guard", (150, -24), (174, 0), (150, 24)),
                 line("Upper arm", (166, -20), (182, -8), (250, -8), (262, 0), (250, 8), (182, 8), (166, 20), dots="both", dot=6),
                 line("Axis", (182, 0), (290, 0)),
                 shape("Seal", *polygon(306, 0, 16, 6, 30)), solid("Seal heart", *polygon(306, 0, 9, 6, 30)))
    save("hexagon-divider", both(side), centre)


def sunrise():
    base = 30
    rays = []
    for k in range(1, 18):
        a = 180 + 10 * k
        rays.append(line(f"Ray {k}", polar(0, base, 22, a), polar(0, base, 74 if k % 2 else 56, a), width=1.5,
                         **({} if k % 2 else {"dots": "end", "dot": 5})))
    centre = group("Sun", rays, shape("Disc", *arc(0, base, 14, 180, 360), fill=True, width=1), line("Halo", *arc(0, base, 21, 180, 360)))
    peak = (128, -22)
    hatch = [line(f"Slope {k}", peak, (128 + 12 * k, base), width=1) for k in range(1, 6)]
    side = group("Side",
                 shape("Peak", peak, (84, base), (200, base)), hatch,
                 solid("Lit slope", peak, (84, base), (128, base)),
                 spark("Spark", 166, -26, 11), spark("Small spark", 92, -34, 7),
                 line("Horizon", (0, base), (330, base)), line("Under horizon", (0, base + 8), (318, base + 8), width=1),
                 [line(f"Bar {k + 1}", (170 + 15 * k, 12 - 12 * (2 - k) + 0), (300 - 12 * (2 - k), 12 - 12 * (2 - k)), dots="end", dot=5) for k in range(3)],
                 [solid(f"Slash {k + 1}", (318 + 14 * k, 22), (326 + 14 * k, 22), (342 + 14 * k - 4 * k, -12 + 8 * k), (334 + 14 * k - 4 * k, -12 + 8 * k)) for k in range(3)])
    save("sunrise-divider", both(side), centre)


def chevron():
    centre = group("Heart", shape("Diamond", *diamond(0, 0, 58, 58)), shape("Inner diamond", *diamond(0, 0, 49, 49), width=1),
                   [line(f"Bow {k + 1}", p(0, -42, None, (x, 24)), p(0, 42, (x, -24)), width=1.5) for k, x in enumerate([-38, -19, 19, 38])],
                   solid("Core", *diamond(0, 0, 6, 15)))
    chevrons = []
    for k, h in enumerate([30, 23, 16]):
        x = 98 + 17 * k
        chevrons.append(solid(f"Chevron {k + 1}", (x - h, -h), (x - h + 9, -h), (x + 9, 0), (x - h + 9, h), (x - h, h), (x, 0)))
    rails = []
    for k, (y, a, b) in enumerate([(-30, 90, 236), (-22, 114, 264), (-14, 138, 292), (14, 138, 292), (22, 114, 264), (30, 90, 236)]):
        rails.append(line(f"Rail {k + 1}", (a, y), (b, y), width=1.5 if abs(y) != 30 else 2, dots="end", dot=5))
    side = group("Side", chevrons, rails,
                 line("Axis", (150, 0), (300, 0), width=1.5),
                 [solid(f"Bead {k + 1}", *diamond(172 + 26 * k, 0, 7 - k, 7 - k)) for k in range(4)],
                 solid("Arrow", (300, -12), (322, 0), (300, 12)), solid("Tip", (320, -9), (337, 0), (320, 9)))
    save("chevron-divider", both(side), centre)


def frame():
    w, h = 320, 210

    def notched(name, d, c, **style):
        x, y = w - d, h - d
        return shape(name, (-x + c, -y), (x - c, -y), (x - c, -y + c), (x, -y + c), (x, y - c), (x - c, y - c), (x - c, y),
                     (-x + c, y), (-x + c, y - c), (-x, y - c), (-x, -y + c), (-x + c, -y + c), **style)

    cx, cy = w - 12, -h + 12
    corner = group("Corner top",
                   shape("Block", (w - 22, -h), (w, -h), (w, -h + 22), (w - 22, -h + 22)),
                   solid("Block heart", *diamond(w - 11, -h + 11, 6, 6)),
                   [line(f"Ray {k + 1}", polar(w - 30, -h + 30, 8, 90 + 15 * k), polar(w - 30, -h + 30, 44 if k % 2 else 34, 90 + 15 * k), width=1.5) for k in range(7)],
                   line("Bow", *arc(w - 30, -h + 30, 50, 90, 180)),
                   solid("Quarter", *arc(w - 30, -h + 30, 8, 90, 180), (w - 30, -h + 30)),
                   line("Upper rail", (w - 92, -h + 38), (w - 170, -h + 38), dots="both", dot=5, width=1.5),
                   line("Side rail", (w - 38, -h + 92), (w - 38, -h + 140), dots="both", dot=5, width=1.5))
    top = group("Crest top", solid("Crest diamond", *diamond(0, -h, 9, 13)), shape("Crest rim", *diamond(0, -h, 17, 22)),
                *[solid(f"Crest wedge {s}", (s * 24, -h - 7), (s * 40, -h), (s * 24, -h + 7)) for s in (-1, 1)])
    bottom = flip(group("Corner bottom", *corner["kids"]), x=False, y=True)
    foot = flip(group("Crest bottom", *top["kids"]), x=False, y=True)
    save("window-frame", group("Border", notched("Outer", 0, 22), notched("Inner", 7, 23, width=1)), both(corner), both(bottom), top, foot)


def goods(kind, x, y):
    """A small picture of a good, about 16 units wide."""
    def at(*pts):
        return [(x + a, y + b) for a, b in pts]

    def full(name, *pts, color=LIGHT):
        return solid(name, *at(*pts), color=color, join="round")

    def box(name, a, b, w, h, color=LIGHT):
        return full(name, (a, b), (a + w, b), (a + w, b + h), (a, b + h), color=color)

    parts = {
        "Food": lambda: [line("Stalk", *at((0, 8), (0, -4)), width=1.5, color=LIGHT), full("Tip", (0, -9), (2, -6), (0, -3), (-2, -6)),
                         *[full(f"Grain {k}{s}", (s * 1, b), (s * 5.5, b - 4.5), (s * 5, b - .5), (s * 1, b + 3)) for k, b in enumerate([-2, 2.5]) for s in (-1, 1)]],
        "Lumber": lambda: [c for k, (a, b) in enumerate([(-4.4, 3.4), (4.4, 3.4), (0, -4.2)])
                           for c in (circle(f"Log {k + 1}", x + a, y + b, 3.7, width=1.5, color=LIGHT), circle(f"Heart {k + 1}", x + a, y + b, 1, fill=True, width=.5, color=LIGHT))],
        "Clay": lambda: [full("Top layer", (-3, -5), (3, -5), (5, -1.5), (-5, -1.5)), full("Middle layer", (-5.8, 0), (5.8, 0), (7.2, 3), (-7.2, 3), color=COPPER),
                         full("Bottom layer", (-7.8, 4.5), (7.8, 4.5), (8.6, 7), (-8.6, 7))],
        "Coal": lambda: [shape("Lump", *at((-7, 1), (-4, -6), (3, -7), (8, -1), (5, 6), (-4, 7)), width=1.5, color=LIGHT, join="round"),
                         full("Lit face", (-4, -6), (3, -7), (1, -1), (-7, 1)), line("Edge 1", *at((1, -1), (8, -1)), width=1, color=LIGHT), line("Edge 2", *at((1, -1), (-4, 7)), width=1, color=LIGHT)],
        "Iron": lambda: [full("Middle crystal", (-2.5, 7), (-2.5, -5), (0, -9), (2.5, -5), (2.5, 7)),
                         *[full(f"Crystal {s}", (s * 4, 7), (s * 4, -1), (s * 6.5, -3.5), (s * 8.5, 0), (s * 7, 7), color=COPPER) for s in (-1, 1)]],
        "Bricks": lambda: [box("Brick 1", -7.5, -6.5, 7, 3.5), box("Brick 2", 1, -6.5, 6.5, 3.5, COPPER), box("Brick 3", -7.5, -1.5, 3, 3.5, COPPER),
                           box("Brick 4", -3, -1.5, 6.5, 3.5), box("Brick 5", 5, -1.5, 2.5, 3.5, COPPER), box("Brick 6", -7.5, 3.5, 7, 3.5, COPPER), box("Brick 7", 1, 3.5, 6.5, 3.5)],
        "Steel": lambda: [full("Beam", (-7, -7), (7, -7), (7, -4), (2, -3), (2, 3), (7, 4), (7, 7), (-7, 7), (-7, 4), (-2, 3), (-2, -3), (-7, -4))],
        "Energy": lambda: [full("Bolt", (2, -9), (-5.5, 1.5), (-.5, 1.5), (-2, 9), (5.5, -2), (.5, -2))],
    }
    return group(kind, *parts[kind]())


def city():
    """The goods and the city at the top of the screen. CityPlate.cs in the game draws it and knows some layers by name.

    "Progress" is the full ring, of which the game draws a part from the left. Each level has a "Lit" layer. The hidden
    layers in "Places" say where the game writes and what the player can click.
    """
    dark, plate, dim, empty = "#10141f", "#1b2233", "#5a4038", "#2c3448"
    # The middle of all circles lies on the lower edge of the plate, so the ring is exactly one half.
    cy, r, ring, orbit, back, level = -9, 53, 58, 71, 80, 2
    top, bottom = -35, cy
    m = (top + bottom) / 2
    # Everything stands on dark ground, because the land behind it can have any color.
    ground = shape("Ground", *arc(0, cy, back, 0, 180), fill=True, fcolor=dark, width=2)
    disc = [circle("Disc", 0, cy, r, fill=True, fcolor=dark, width=3), circle("Inner rim", 0, cy, r - 4.5, width=1)]
    rays = group("Rays", *[line(f"Ray {a}", polar(0, cy, 32, 270 + a), polar(0, cy, r - 7, 270 + a), width=1, color=dim) for a in range(-48, 49, 12)])
    towers = []
    for k, (a, b, y) in enumerate([(21, 29, -41), (13, 21, -45), (5.5, 13, -49)]):
        towers.append(solid(f"Tower {k + 1}", (a, top), (a, y), (b, y), (b, top), color=dark, fcolor=COPPER))
    skyline = group("Skyline", both(group("Towers", towers)),
                    solid("Main tower", (-5.5, top), (-5.5, -51), (-2.5, -51), (0, -56), (2.5, -51), (5.5, -51), (5.5, top), color=dark, fcolor=LIGHT))
    base = arc(0, cy, ring, 180, 0)
    progress = group("Progress ring", line("Track", *base, width=7.5, color=empty),
                     line("Progress", *base, width=7.5, color=LIGHT, grad=True, color2="#fbe6d6", dir="along"),
                     *[line(f"Mark {n}", polar(0, cy, ring - 4, a), polar(0, cy, ring + 4, a), width=1.5, color=dark) for n, a in ((25, 135), (50, 90), (75, 45))],
                     line("Track edge", *arc(0, cy, ring + 4.5, 180, 0), width=1.5))
    beads = []
    for k in range(5):
        x, y = polar(0, cy, orbit, 90 + 21 * (2 - k))
        # The file shows level 2 as an example.
        lit = circle("Lit", x, y, 3, fill=True, width=1, color=LIGHT)
        beads.append(group(f"Level {k + 1}", circle("Rim", x, y, 5.2, fill=True, fcolor=empty, width=1.5), lit if k < level else {**lit, "hidden": True}))
    name = group("Name plate",
                 shape("Plate", (-118, top), (118, top), (131, m), (118, bottom), (-118, bottom), (-131, m), fill=True, fcolor=plate),
                 shape("Plate line", (-116, top + 4), (116, top + 4), (125, m), (116, bottom - 4), (-116, bottom - 4), (-125, m), width=1, color=dim))
    # A thin dark bar joins the plate with the bar at the top.
    side = group("Wing", shape("Wing ground", (110, top), (262, top), (249, m), (110, m), fill=True, fcolor=dark, width=1.5),
                 line("Axis", (131, top + 6.5), (240, top + 6.5), dots="end", dot=5, width=1.5),
                 solid("Diamond", *diamond(146, top + 6.5, 4, 4)),
                 solid("End diamond", *diamond(*polar(0, cy, orbit, 26), 3.5, 3.5)))
    # The bars with goods, behind the disc. The game writes the amount to the right of each picture
    high, low, start, end = -61, -35, 58, 383
    middle = (high + low) / 2
    rail = group("Goods bar", shape("Bar", (0, high), (end, high), (end + 13, middle), (end, low), (0, low), fill=True, fcolor=plate, width=1.5),
                 line("Bar line", (end - 1, high + 4), (end + 7.5, middle), (end - 1, low - 4), width=1, color=dim),
                 solid("Bar tip", *diamond(end + 20, middle, 4, 4)))
    left = group("Basic goods", *[goods(k, -end + 65 * n + 14, middle) for n, k in enumerate(["Food", "Lumber", "Clay", "Coal", "Iron"])],
                 *[line(f"Divider {n}", (-end + 65 * n, high + 6), (-end + 65 * n, low - 6), width=1, color=dim) for n in range(1, 5)])
    right = group("Made goods and energy", *[goods(k, start + x + 14, middle) for k, x in (("Bricks", 0), ("Steel", 68), ("Energy", 136))],
                  *[line(f"Divider {n + 1}", (start + x, high + 6), (start + x, low - 6), width=1, color=dim) for n, x in enumerate((68, 136))])
    def place(name, x0, y0, x1, y1):
        return {**shape(name, (x0, y0), (x1, y0), (x1, y1), (x0, y1), width=1, color="#5fd0f5"), "hidden": True}

    places = group("Places", *[place(k, -end + 65 * n, high + 1, -end + 65 * n + 65, low - 1) for n, k in enumerate(["Food", "Lumber", "Clay", "Coal", "Iron"])],
                   *[place(k, start + a, high + 1, start + b, low - 1) for k, a, b in (("Bricks", 0, 68), ("Steel", 68, 136), ("Energy", 136, end - start))],
                   place("Title", -118, top, 118, bottom), place("Level", -40, bottom, 40, cy + r - 6), place("City", -back, cy - back, back, cy + back))
    save("city-indicator", ground, both(rail), left, right, both(side), group("Medallion", disc, rays, skyline), progress, name, group("Levels", *beads), places, folder=GAME)


for design in (fan, hexagon, sunrise, chevron, frame, city):
    design()
