"""Rock parts for ravine cliffs and the cliff of an example picture, stitched only from these parts. Run it to write both as files
for the models concept tool."""
import math, os, random, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE + "/../../.agents/skills/transport-models-concept-tool/scripts")
import concept_kit as kit
from concept_kit import box, ball, on, ground, save
OUT = HERE + "/out/"; os.makedirs(OUT, exist_ok=True)
H = 28                       # height of a full part above the foot
LEAN = 12                    # degrees that the wall leans back
ROCK = ["rock warm", "rock mid", "rock cool", "rock pale"]
PAINT = {"rock warm": "8c7b6d", "rock mid": "81746c", "rock cool": "766f6d", "rock pale": "998774", "crack": "2c2d36",
         "sand": "dba552", "land": "dba552", "drift": "d79f4c", "rubble": "86776b", "flagstone": "94836f", "bush": "a8892c"}

# A part is a list of (shape maker, x along the rim, y middle, z outwards, turn). z = 0 is the rim.
class Part:
    def __init__(self, wide, seed):
        self.wide, self.r, self.all = wide, random.Random(seed), []
    def put(self, name, w, h, d, x, y, z, turn=(0, 0, 0), **more):
        self.all.append((name, w, h, d, x, y, z, turn, more))

def out_at(y, top=H):
    """How far the leaning face stands out at a height."""
    return (top - y) * math.tan(math.radians(LEAN))

def column(p, x, w, top, forward=0, yaw=0, courses=3):
    """One upright slab, often cracked across, on broken courses that splay out."""
    r = p.r
    low = H * r.uniform(.16, .3) if courses else 0
    lean, roll, name, deep = LEAN + r.uniform(-1.5, 1.5), r.uniform(-1, 1), r.choice(ROCK), r.uniform(7, 8.5)
    cuts = [low - 1.5, top]
    if r.random() < .6: cuts.insert(1, low + (top - low) * r.uniform(.35, .75))
    for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
        push = forward + (r.uniform(.2, .8) if i == 0 and len(cuts) == 3 else 0)
        mid = (a + b) / 2
        p.put(name, w * (1 if i else 1.04), (b - a) / math.cos(math.radians(lean)) + .15, deep, x + r.uniform(-.1, .1), mid, out_at(mid) + push - deep / 2,
              (-lean + r.uniform(-.6, .6) - (r.uniform(0, 3) if i else 0), yaw, roll), taper=r.uniform(1, 5), Roundness=r.uniform(7, 14), Facets=1)
    for i in range(courses):
        t = low / courses
        y = low - (i + .5) * t
        z = out_at(y) + forward + .5 + (i + 1) * r.uniform(.7, 1.1)
        p.put(r.choice(ROCK), w * r.uniform(1, 1.12), t * r.uniform(1.05, 1.35), deep + 1, x + r.uniform(-.4, .4), y - .2, z - deep / 2, (-LEAN - 5 * i + r.uniform(-4, 4), yaw + r.uniform(-4, 4), roll + r.uniform(-2.5, 2.5)), taper=r.uniform(4, 14))

def slabs(wide, seed, top=H, rough=1.0, broken=False):
    p = Part(wide, seed); r = p.r
    widths = []
    while sum(widths) < wide - 2: widths.append(r.choice([2.2, 3.2, 4.4, 5.6, 6.8]) * r.uniform(.9, 1.1))
    s = wide / sum(widths); x = -wide / 2; ahead = 0; left = 0
    for i, w in enumerate(widths):
        w *= s
        t = top + r.uniform(-.7, .7) * rough
        if broken: t = top * r.uniform(.6, 1.12) if i % 2 else top * r.uniform(.8, 1.15)
        # Two or three slabs stand flush, then the face jumps.
        if left == 0: ahead, left = (r.uniform(.3, 1.3) if ahead <= 0 else r.uniform(-1.3, -.3)), r.choice([1, 2, 2, 3])
        left -= 1
        column(p, x + w / 2, w * 1.0, t, ahead + r.uniform(-.15, .15), r.uniform(-2.5, 2.5))
        x += w
    # The dark that is seen between two slabs.
    p.put("crack", wide * .94, top * .9, 2, 0, top * .43, out_at(top * .43) - 2.6, (-LEAN, 0, 0))
    for _ in range(max(1, int(wide / 9))):
        p.put("flagstone", r.uniform(2, 3.6), .7, r.uniform(1.6, 2.6), r.uniform(-.4, .4) * wide, top + .1, -r.uniform(2, 5), (r.uniform(-9, 9), r.uniform(-90, 90), r.uniform(-9, 9)), taper=18) if not broken else None
    return p

def leant(lean, yaw, roll=0):
    """The three angles for a shape that is turned by yaw and then leans back towards the land."""
    a, y = math.radians(lean), math.radians(yaw)
    ca, sa, cy, sy = math.cos(a), math.sin(a), math.cos(y), math.sin(y)
    # Rx(a) * Ry(y), read back in the order that Godot uses.
    m02, m12, m22, m10, m11 = sy, -sa * cy, ca * cy, sa * sy, ca
    return (math.degrees(math.asin(-m12)), math.degrees(math.atan2(m02, m22)), math.degrees(math.atan2(m10, m11)) + roll)

def prow(seed, size=9):
    """A corner that sticks out. Its sharp edge points outwards."""
    p = Part(size * 1.3, seed); r = p.r
    cuts = [H * .24, H * r.uniform(.5, .7), H + .8]
    for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
        mid = (a + b) / 2; s = size - i * .5
        p.put(ROCK[i], s, b - a + 1, s, 0, mid, out_at(mid) + .6 - s * .707, leant(-LEAN, 45), taper=3, Roundness=7, Facets=1)
    # Slabs along both sides of the edge. t goes from the edge back along the side.
    for side in (-1, 1):
        for t, w, more in ((size * .45, r.uniform(2.6, 3.6), .5), (size * .95, r.uniform(3.2, 4.4), .8)):
            top = H + r.uniform(-.8, .3); mid = top / 2; z = out_at(mid) + .6 - t * .707
            p.put(r.choice(ROCK), w, top, 5, side * (t * .707 + (more - 2.5) * .707), mid, z + (more - 2.5) * .707, leant(-LEAN, side * 45), taper=3, Roundness=12, Facets=1)
    for i in range(5):
        t = H * .27 / 5; y = H * .27 - (i + .5) * t; s = size + .7 + i * .75
        p.put(r.choice(ROCK), s, t * 1.12, s, r.uniform(-.25, .25), y, out_at(y) + 1 + i * .75 - s * .707, leant(-LEAN - 2 * i + r.uniform(-2, 2), 45 + r.uniform(-4, 4), r.uniform(-1.5, 1.5)), taper=5)
    return p

def fold(seed, wide=9):
    """A corner that folds in: narrow slabs that turn from one side to the other."""
    p = Part(wide, seed); r = p.r; n = 5
    for i in range(n):
        a = (i - 2) / 2
        column(p, a * wide * .42, wide / n * 1.35, H + r.uniform(-1.2, .8), abs(a) * 2.6 - 1.2, -a * 30, courses=2)
    p.put("crack", wide, H * .9, 2, 0, H * .43, out_at(H * .43) - 3.4, (-LEAN, 0, 0))
    return p

def rubble(seed, wide=14, big=2):
    p = Part(wide, seed); r = p.r
    for i in range(big + 7):
        s = r.uniform(5, 8) if i < big else r.uniform(1, 2.6)
        p.put("rubble", s * r.uniform(1, 1.6), s * r.uniform(.5, .8), s * r.uniform(.7, 1.1), r.uniform(-.5, .5) * wide, s * .16, r.uniform(-3, 5), (r.uniform(-28, 28), r.uniform(-180, 180), r.uniform(-28, 28)), taper=r.uniform(20, 55), **(dict(Roundness=14, Facets=1) if i < big else {}))
    return p

PARTS = {
    "wide 1": slabs(24, 11), "wide 2": slabs(20, 23), "wide 3": slabs(17, 35, rough=1.6),
    "narrow 1": slabs(12, 41), "narrow 2": slabs(9, 52, rough=1.5), "narrow 3": slabs(6.5, 63),
    "broken 1": slabs(17, 71, top=17, broken=True), "broken 2": slabs(12, 84, top=12, broken=True),
    "prow 1": prow(91), "prow 2": prow(97, 11), "fold 1": fold(103), "rubble 1": rubble(113), "rubble 2": rubble(127, 9, 1)}

PLACED = []
def place(anchor, part, x, z, yaw=0, wide=1, tall=1, foot=0, name=None):
    """Puts a part with its rim at a place. yaw 0 faces the front."""
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    for n, w, h, d, px, py, pz, t, more in part.all:
        px *= wide
        PLACED.append((n, w * wide, h * tall, d, x + px * c + pz * s, foot + py * tall, z - px * s + pz * c, (t[0], t[1] + yaw, t[2]), more))
        on(anchor, box(n, w * wide, h * tall, d, **more), x + px * c + pz * s - anchor["_at"][0], foot + py * tall - anchor["_at"][1], z - px * s + pz * c - anchor["_at"][2], (t[0], t[1] + yaw, t[2]))

_ground = ground
def ground(shape, x, foot, z, turn=(0, 0, 0)):
    """The first level reaches only 40 m, so what lies farther out is glued to a small plate below the land."""
    if abs(x) <= 40 and abs(z) <= 40: return _ground(shape, x, foot, z, turn)
    global _plate
    if _plate not in kit._roots: _plate = _ground(box("below", 180, 20, 90), 0, -20.7, 0); _plate["_at"] = (0, -10.7, 0)
    return on(_plate, shape, x, foot + shape["_half"][1] + 10.7, z, turn)
_plate = None

def lump(w, h, d, x, foot, z):
    """A block of land that others can be glued to."""
    b = ground(box("sand", w, h, d), x, foot, z); b["_at"] = (x, foot + h / 2, z)
    return b

def fresh():
    kit._roots.clear(); kit._count = 0; kit._random.seed(1)

def sheet():
    fresh()
    rows = [["wide 1", "wide 2", "wide 3", "narrow 1"], ["narrow 2", "narrow 3", "broken 1", "broken 2"], ["prow 1", "prow 2", "fold 1", "rubble 1", "rubble 2"]]
    for i, names in enumerate(rows):
        z, x = -46 + i * 50, -48
        a = lump(98, H - 1 if i != 1 else 11, 9, 0, 0, z - 8)
        for n in names:
            p = PARTS[n]; place(a, p, x + p.wide / 2, z); x += p.wide + 6
    ground(box("land", 112, .6, 142), 0, -.6, 4)
    save(OUT + "parts.concept.json", PAINT)
    for n in ("wide 1", "prow 2", "broken 1"):
        fresh(); a = lump(PARTS[n].wide, 11 if n[0] == "b" else 26, 6, 0, 0, -6.5); place(a, PARTS[n], 0, 0); save(OUT + n.replace(" ", "-") + ".concept.json", PAINT)
    for n, p in PARTS.items(): print(n, round(p.wide, 1), "m,", sum(44 if m.get("Facets") else 12 for *_, m in p.all), "triangles")

def cliff():
    fresh(); r = random.Random(5); top = 0
    a = lump(150, 25, 22, -8, 0, -14)
    # The rim of the example, from left to right. Each run is a straight piece between two corners.
    rim = [(-94, -14), (-101, 14), (-73, 25), (-68, 17), (-44, 31), (-24, 9), (-4, 3), (6, 8), (24, 9), (44, 31), (66, 19), (82, -2), (84, -22)]
    corner = {1: "prow 1", 3: "fold 1", 4: "prow 2", 5: "fold 1", 8: "fold 1", 9: "prow 1"}
    fill = ["wide 1", "narrow 2", "wide 3", "narrow 1", "wide 2", "narrow 3"]
    last, slices = None, []
    for i, ((ax, az), (bx, bz)) in enumerate(zip(rim, rim[1:])):
        long = math.hypot(bx - ax, bz - az); yaw = math.degrees(math.atan2(-(bz - az), bx - ax))
        room, chosen = long, []
        while room > 3.5:
            fits = [n for n in fill if PARTS[n].wide <= room * 1.15 and n != last] or ["narrow 3"]
            last = max(r.sample(fits, min(2, len(fits))), key=lambda n: PARTS[n].wide)
            chosen.append(last); room -= PARTS[last].wide * .95
        s = long / sum(PARTS[n].wide * .95 for n in chosen); at = 0
        # The wall gets lower towards both ends, where the sand covers it.
        for n in chosen:
            w = PARTS[n].wide * .95 * s; t = (at + w / 2) / long; at += w
            place(a, PARTS[n], ax + (bx - ax) * t, az + (bz - az) * t, yaw + r.uniform(-3, 3), wide=s, tall=r.uniform(.96, 1.03), foot=-r.uniform(0, .8))
        # Land behind the rim.
        nx, nz = -(bz - az) / long, (bx - ax) / long
        mx, mz = (ax + bx) / 2 - nx * 13, (az + bz) / 2 - nz * 13
        slices.append((long - 1, 30, mx - nx * 3.6, mz - nz * 3.6, yaw))
    for i, n in corner.items():
        if not n: continue
        (px, pz), (qx, qz), (sx, sz) = rim[i - 1], rim[i], rim[i + 1]
        u, v = math.atan2(qx - px, qz - pz), math.atan2(sx - qx, sz - qz)
        yaw = (math.degrees(math.atan2(-(qz - pz), qx - px)) + math.degrees(math.atan2(-(sz - qz), sx - qx))) / 2
        nudge = 1.5 if n[0] == "p" else .5
        place(a, PARTS[n], qx + nudge * math.sin(math.radians(yaw)), qz + nudge * math.cos(math.radians(yaw)), yaw)
    # The top of the land. It is cut off behind, because the real land goes on there.
    def put(name, w, h, d, x, y, z, turn=(0, 0, 0), **more):
        PLACED.append((name, w, h, d, x, y, z, turn, more))
        on(a, box(name, w, h, d, **more), x - a["_at"][0], y - a["_at"][1], z - a["_at"][2], turn)
    for i, (w, d, x, z, yaw) in enumerate(slices): put("sand", w, H + .1 - i * .02, d, x, (H + .1 - i * .02) / 2, z, (0, yaw, 0))
    put("sand", 164, H + .05, 24, -8, (H + .05) / 2, -14)
    put("sand", 60, H + .07, 24, -56, (H + .07) / 2, 1)
    # The wedge of land behind each corner that folds in.
    for i, n in corner.items():
        if n and n[0] == "f":
            (px, pz), (qx, qz), (sx, sz) = rim[i - 1], rim[i], rim[i + 1]
            y = (math.atan2(-(qz - pz), qx - px) + math.atan2(-(sz - qz), sx - qx)) / 2
            put("sand", 17, H + .12, 24, qx - 14 * math.sin(y), (H + .12) / 2, qz - 14 * math.cos(y), (0, math.degrees(y), 0))
    put("sand", 60, H + .03, 26, 50, (H + .03) / 2, -12)
    ground(box("land", 216, .6, 92), -4, -.6, 20)
    ground(box("rubble", 1, .5, 1), 60, 0, 44)
    for n, x, z, y, t in (("rubble 1", -13, 19, 0, 1), ("rubble 1", 14, 19, 110, 1.1), ("rubble 2", 1, 25, 60, .9), ("rubble 2", -61, 35, 20, .8), ("rubble 2", 28, 33, 200, .8), ("rubble 2", 62, 36, 70, .7), ("rubble 2", 92, 8, 130, .8)):
        place(_plate, PARTS[n], x, z, y, wide=t, tall=t)
    for x, z, w, d, h in ((0, 18, 52, 30, 2.6), (-68, 33, 40, 20, 2), (66, 30, 38, 24, 1.8), (90, -8, 26, 36, 2)):
        ground(box("drift", w, h, d, Form="Flowing", Facets=8, Uneven=35), x, -.4, z)
    for _ in range(26):
        s = r.uniform(.7, 1.8); ground(box("rubble", s * 1.5, s * .7, s, taper=30), r.uniform(-90, 92), 0, r.uniform(38, 60), (r.uniform(-15, 15), r.uniform(-90, 90), 0))
    for x, z in ((3, 38), (6, 40), (4.6, 41), (-34, 47)): ground(ball("bush", 2.6, 2, 2.4, faces=1), x, 0, z, (0, x * 9, 0))
    save(OUT + "cliff.concept.json", PAINT)

if __name__ == "__main__": sheet(); PLACED.clear(); cliff()
