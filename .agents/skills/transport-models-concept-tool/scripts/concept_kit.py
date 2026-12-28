"""Builds concept files for the models concept tool. Everything is in metres and degrees.

X goes right, Y up and Z to the front. Make a shape with box, drum, ball, roof or arch, then place it once with
ground, stand, on, row or sloped. All of them return the shape, so that others can be glued to it.
Other numbers of a layer can be given by the names in Concept.cs, such as StraySize=12.
"""
import json
import math
import random
import sys

_roots = []
_random = random.Random(1)
_count = 0


# --- Shapes ---------------------------------------------------------------------------------------------------------

def box(name, w, h, d, taper=0, **more):
    """A box. taper makes the top narrower in percent. Roundness and Facets round all edges."""
    global _count
    _count += 1
    unit = max(w, h, d)
    layer = dict(Id=_count, Name=name[:40], Seed=_random.randrange(1 << 30), Unit=round(unit, 4))
    for axis, size in zip("XYZ", (w, h, d)):
        layer["Size" + axis] = _within(size / unit * 100, .1, 300, name, "size")
    if taper:
        layer["Taper"] = taper
    layer.update(more, Children=[], _half=(w / 2, h / 2, d / 2))
    return layer


def drum(name, wide, h, faces=3, taper=0, **more):
    """An upright cylinder. More faces make it rounder, from 1 to 8."""
    return box(name, wide, h, wide, taper, Roundness=100, Upright=True, Facets=faces, **more)


def ball(name, w, h=None, d=None, faces=3, **more):
    """A ball, or an egg with three sizes."""
    return box(name, w, h or w, d or w, Roundness=100, Facets=faces, **more)


def roof(name, w, h, d, taper=0, **more):
    """A pitched roof with its ridge from left to right. taper slants both ends."""
    return box(name, w, h, d, taper, Form="Roof", **more)


def arch(name, w, h, d, opening=60, pointed=0, faces=4, **more):
    """An arch that opens to the front. With opening 0 it is solid."""
    return box(name, w, h, d, Form="Arch", Opening=opening, Pointed=pointed, Facets=faces, **more)


# --- Places ---------------------------------------------------------------------------------------------------------

def ground(shape, x, foot, z, turn=(0, 0, 0), count=1, dx=0, dy=0, dz=0):
    """Puts a shape on the first level. x and z are its middle, and foot its height above the ground."""
    _turned(shape, turn)
    _offset(shape, (x * 10, foot * 10, z * 10))
    if count > 1:
        _line(shape, count, (dx * 10, dy * 10, dz * 10))
    _roots.append(shape)
    return shape


def on(parent, shape, x, y, z, turn=(0, 0, 0)):
    """Glues a shape to a parent. x, y and z go from the middle of the parent to the middle of the shape."""
    _turned(shape, turn)
    _offset(shape, [v * 100 for v in _solve(parent, shape, (x, y, z), turn)])
    parent["Children"].append(shape)
    return shape


def stand(parent, shape, x, foot, z, turn=(0, 0, 0)):
    """Like on, but foot is the height of its foot above the foot of the parent."""
    return on(parent, shape, x, foot + shape["_half"][1] - parent["_half"][1], z, turn)


def row(parent, shape, count, x, foot, z, dx=0, dy=0, dz=0, turn=(0, 0, 0)):
    """Glues several equal shapes to a parent. x and z are the middle of the row, and foot that of the lowest one."""
    stand(parent, shape, x, foot, z, turn)
    if count > 1:
        reach = [p + s for p, s in zip(parent["_half"], shape["_half"])]
        _line(shape, count, [step / r * 100 for step, r in zip((dx, dy, dz), reach)])
    return shape


def mirror(shape, way="X"):
    """Repeats a placed shape on the other side of its parent: X left and right, Z front and back, Y all four corners."""
    shape.update(Pattern="Mirror", Along=way)
    return shape


def sloped(parent, name, w, thick, low, high, x=0, out=.05):
    """A panel whose outer face runs from low to high, both as (z, y) from the middle of the parent. It faces the front
    and stands out a little from the slope between these points."""
    dz, dy = high[0] - low[0], high[1] - low[1]
    long = math.hypot(dz, dy)
    y = (low[1] + high[1]) / 2 - dz / long * (out - thick / 2)
    z = (low[0] + high[0]) / 2 + dy / long * (out - thick / 2)
    return on(parent, box(name, w, long, thick), x, y, z, (math.degrees(math.atan2(dz, dy)), 0, 0))


# --- Parts that come back in many models ----------------------------------------------------------------------------

def windows(parent, name, w, h, nx=0, nz=0, foot=1, out=.05):
    """Rows of windows on all four walls of a box, nx on the front and back and nz on the sides."""
    x, _, z = parent["_half"]
    for side in (1, -1):
        if nx:
            row(parent, box(name, w, h, .2), nx, 0, foot, side * (z - .1 + out), dx=2 * x / nx)
        if nz:
            row(parent, box(name, .2, h, w), nz, side * (x - .1 + out), foot, 0, dz=2 * z / nz)


def railing(parent, foot, w, d, name="railing", high=1.1, gap=2):
    """A railing around a deck of this size. foot is the height of the deck above the foot of the parent."""
    for way, long, x, z in (("Z", w, 0, d / 2), ("X", d, w / 2, 0)):
        along = way == "Z"
        def bar(t): return box(name, long, t, t) if along else box(name, t, t, long)
        top = mirror(stand(parent, bar(.13), x, foot + high, z), way)
        mirror(stand(parent, bar(.09), x, foot + high / 2, z), way)
        posts = min(40, max(2, round(long / gap) + 1))
        step = (long - .12) / (posts - 1)
        row(top, box(name, .12, high, .12), posts, 0, -high, 0, dx=step if along else 0, dz=0 if along else step)


def lattice(parent, x, foot, z, w, h, d, bays, name="lattice", thick=.18):
    """A mast or shaft of four posts with braces. Returns its core, for gluing dishes or lamps to it."""
    core = stand(parent, box(name, w * .3, h, d * .3), x, foot, z)
    mirror(on(core, box(name, thick * 1.7, h, thick * 1.7), w / 2, 0, d / 2), "Y")
    row(core, box(name, w + thick, thick, d + thick), bays + 1, 0, 0, 0, dy=(h - thick) / bays)
    bay = h / bays
    for i in range(bays):
        lean, y = 1 if i % 2 else -1, (i + .5) * bay - h / 2
        on(core, box(name, thick, math.hypot(bay, d), thick), w / 2, y, 0, (lean * math.degrees(math.atan2(d, bay)), 0, 0))
        on(core, box(name, thick, math.hypot(bay, w), thick), 0, y, d / 2, (0, 0, lean * math.degrees(math.atan2(w, bay))))
    return core


# --- Files ----------------------------------------------------------------------------------------------------------

def save(path, paint=None, lights=None, only=None):
    """Writes the file. paint gives colors as six digits and lights a strength from 0 to 100, both by name.
    only keeps the first levels with these names, for looking at one part up close."""
    paint, lights = paint or {}, lights or {}
    names = set()

    def clean(layer):
        name = layer["Name"]
        names.add(name)
        made = {k: v for k, v in layer.items() if k not in ("Children", "_half")}
        if name in paint:
            made["Color"] = paint[name]
        if name in lights:
            made.update(Light=True, Strength=lights[name])
        made["Children"] = [clean(child) for child in layer["Children"]]
        return made

    made = [clean(layer) for layer in _roots if only is None or layer["Name"] in only]
    if not made:
        raise ValueError("There is nothing to save.")
    if only is None:
        for name in sorted((set(paint) | set(lights)) - names):
            _warn(f"no layer is called {name}")
    with open(path, "w", encoding="utf-8") as file:
        json.dump({"Layers": made}, file, indent=1)


# --- Inner workings -------------------------------------------------------------------------------------------------

def _warn(text):
    print("concept_kit:", text, file=sys.stderr)


def _within(value, low, high, name, what):
    if not low <= value <= high:
        _warn(f"the {what} of {name} is {value:.1f} percent and was cut to {low} to {high}")
    return round(min(high, max(low, value)), 3)


def _offset(shape, percent):
    for axis, value in zip("XYZ", percent):
        shape["Offset" + axis] = _within(value, -400, 400, shape["Name"], "offset")


def _turned(shape, turn):
    for axis, value in zip("XYZ", turn):
        if value:
            shape["Turn" + axis] = round((value + 180) % 360 - 180, 2)


def _line(shape, count, percent):
    if count > 40:
        raise ValueError(f"{shape['Name']} has {count} copies. A row has at most 40.")
    shape.update(Pattern="Line", Count=count)
    for axis, value in zip("XYZ", percent):
        shape["Spacing" + axis] = _within(value, -400, 400, shape["Name"], "spacing")


def _axes(turn):
    """The rotation that Godot makes of three angles, as rows."""
    x, y, z = (math.radians(v) for v in turn)
    sx, cx, sy, cy, sz, cz = math.sin(x), math.cos(x), math.sin(y), math.cos(y), math.sin(z), math.cos(z)
    return ((cy * cz + sy * sx * sz, sy * sx * cz - cy * sz, sy * cx),
            (cx * sz, cx * cz, -sx),
            (cy * sx * sz - sy * cz, sy * sz + cy * sx * cz, cy * cx))


def _solve(parent, shape, target, turn):
    """The offset that puts the middle of a shape at the target. It follows Place in ConceptMesh.cs, for box parents."""
    big, small = parent["_half"], shape["_half"]
    reach = [a + b for a, b in zip(big, small)]
    offset = [t / r for t, r in zip(target, reach)]
    if not any(turn):
        return offset
    # A turned shape touches its parent with the place that faces it, so this comes closer step by step.
    m, miss = _axes(turn), 0
    for _ in range(600):
        inside = [min(1, max(-1, o)) for o in offset]
        facing = [-sum(m[r][c] * inside[r] for r in range(3)) for c in range(3)]
        most, far = max(map(abs, facing)), max(map(abs, inside))
        touch = [f * (far / most if most else 0) * s for f, s in zip(facing, small)]
        middle = [inside[i] * big[i] + (offset[i] - inside[i]) * reach[i] - sum(m[i][c] * touch[c] for c in range(3)) for i in range(3)]
        miss = max(abs(t - at) for t, at in zip(target, middle))
        offset = [o + (t - at) / r * .3 for o, t, at, r in zip(offset, target, middle, reach)]
    if miss > .05:
        _warn(f"{shape['Name']} misses its place by {miss:.2f} m. Glue it to a thicker parent")
    return offset
