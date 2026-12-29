"""Solid shapes of the parts, and the land that hides their backs."""
import numpy as np, math
from manifold3d import Manifold
import parts as C
from concept_kit import _axes

def solid(w, h, d, x, y, z, turn, more):
    """The same convex shape that ConceptMesh.cs makes for a box, with or without a bevel."""
    half = np.array([w, h, d]) / 2; r = half.min() * more.get("Roundness", 0) / 100; pts = []
    for s in np.ndindex(2, 2, 2):
        side = np.array(s) * 2 - 1
        for a in range(3):
            p = half - r; p = p.copy(); p[a] += r; p = p * side
            k = 1 - more.get("taper", 0) / 100 * (p[1] / half[1] + 1) / 2
            pts.append([p[0] * k, p[1], p[2] * k])
    pts = np.array(pts) @ np.array(_axes(turn)).T + [x, y, z]
    return Manifold.hull_points(pts)

def cutter(part, name):
    """The land behind and below a part, which hides everything in it."""
    big = 90; below = Manifold.cube([200, 50, 200], True).translate([0, -50 / 2 - .35, 0])
    if name.startswith("rubble"): return [below]
    top = {"broken 1": 9, "broken 2": 6.5}.get(name, C.H - 2.5)
    plan = [(0, -5.2), (-big, -5.2 - big), (big, -5.2 - big)] if name.startswith("prow") else [(-big, -3.4), (big, -3.4), (big, -big), (-big, -big)]
    return [below, Manifold.hull_points(np.array([[x, y, z + C.out_at(y)] for y in (-20., top) for x, z in plan]))]
