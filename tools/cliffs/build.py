"""Makes the optimized rock parts for the game and for Blender. See docs/superpowers/plans/2026-12-29-stitched-cliffs.md.

Usage: python build.py            parts for the game, in src/Transport.Client.Godot/cliffs
       python build.py --blend    also out/cliffs.blend with the parts and soft limestone
Needs: pip install bpy numpy manifold3d pillow
"""
import math, os, random, sys
import bpy, bmesh, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import parts as C, solids as X
GAME = C.HERE + "/../../src/Transport.Client.Godot/cliffs/"
TILE = 14.0   # metres that one texture covers
# The camera of the game looks down at 48.5 degrees from every side, and the sun of textured land stands at 34.5.
WAYS = [Vector((math.cos(e) * math.cos(a), math.sin(e), math.cos(e) * math.sin(a))) for e in map(math.radians, (48.5, 34.5)) for a in [2 * math.pi * i / 48 for i in range(48)]]

def soup(solids):
    v, f, o = [], [], 0
    for s in solids: g = s.to_mesh(); p = np.array(g.vert_properties)[:, :3]; v.append(p); f.append(np.array(g.tri_verts) + o); o += len(p)
    return np.concatenate(v), np.concatenate(f)

def seen(v, f, land):
    """Which triangles the camera or the sun can reach. Land hides them too."""
    lv, lf = land; tree = BVHTree.FromPolygons([Vector(p) for p in np.concatenate([v, lv])], [tuple(map(int, t)) for t in np.concatenate([f, lf + len(v)])], all_triangles=True); keep = np.zeros(len(f), bool)
    for i, t in enumerate(f):
        a, b, c = v[t]; n = np.cross(b - a, c - a); size = np.linalg.norm(n)
        if size < 1e-9: continue
        n = Vector(n / size); area = size / 2; m = 5 if area < .5 else 8 if area < 6 else 14 if area < 40 else 22
        spots = [Vector(a + (b - a) * (x + .33) / m + (c - a) * (y + .33) / m) + n * .004 for x in range(m) for y in range(m - x)]
        keep[i] = any(d.dot(n) > .02 and any(tree.ray_cast(p, d)[0] is None for p in spots) for d in WAYS)
    return keep

def part(name, p):
    """One part as a Blender object, with z up and one material for each color."""
    shapes = [(*s[:8], {k: v for k, v in s[8].items() if k != "Roundness"}) for s in p.all]   # bevels cannot be seen from the camera
    solids = [X.solid(*s[1:]) for s in shapes]; colors = [C.PAINT[s[0]] for s, g in zip(shapes, solids) for _ in range(g.num_tri())]
    v, f = soup(solids); keep = seen(v, f, soup(X.cutter(p, name))); f, colors = f[keep], [c for c, k in zip(colors, keep) if k]
    me = bpy.data.meshes.new(name); me.from_pydata([(x, -z, y) for x, y, z in v], [], f.tolist()); names = sorted(set(colors))
    for c in names:
        m = bpy.data.materials.get("rock " + c)
        if not m:
            m = bpy.data.materials.new("rock " + c); m.use_nodes = True; m.diffuse_color = (*[((int(c[i:i + 2], 16) / 255 + .055) / 1.055) ** 2.4 for i in (0, 2, 4)], 1)
            b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = m.diffuse_color; b.inputs["Roughness"].default_value = 1
        me.materials.append(m)
    me.polygons.foreach_set("material_index", [names.index(c) for c in colors])
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.01); lay(bm, name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name.replace(" ", "-"), me); bpy.context.collection.objects.link(o); return o

def lay(bm, name):
    """Texture layout: flat on each face, with up on the rock up in the picture. Every rock has its own piece of the texture."""
    uv = bm.loops.layers.uv.new("UVMap"); bm.faces.ensure_lookup_table(); done = set(); luck = random.Random(name.replace(" ", "-"))
    for first in bm.faces:
        if first.index in done: continue
        o = (luck.random(), luck.random()); todo = [first]; done.add(first.index)
        while todo:
            q = todo.pop(); n = q.normal; up = Vector((0, 0, 1)) if abs(n.z) < .9 else Vector((0, 1, 0)); v = (up - n * up.dot(n)).normalized(); u = v.cross(n)
            for l in q.loops: l[uv].uv = (l.vert.co.dot(u) / TILE + o[0], l.vert.co.dot(v) / TILE + o[1])
            for e in q.edges:
                for r in e.link_faces:
                    if r.index not in done: done.add(r.index); todo.append(r)

def write(o):
    """The file that Cliffs.cs reads: for every corner of every triangle 11 floats, which are place, direction, color and texture."""
    me, uv, out = o.data, o.data.uv_layers[0].data, []
    for f in me.polygons:
        c = [int(me.materials[f.material_index].name[5 + i:7 + i], 16) / 255 for i in (0, 2, 4)]; n = f.normal
        for l in reversed(f.loop_indices):   # Godot winds the other way.
            p = me.vertices[me.loops[l].vertex_index].co; t = uv[l].uv; out.append([p.x, p.z, -p.y, n.x, n.z, -n.y, *c, t.x, -t.y])
    np.array(out, "<f4").tofile(GAME + o.name + ".rock"); print(o.name, len(out) // 3, "triangles"); return len(out) // 3

def wear(name):
    """Gives the materials a soft texture that the color of the rock multiplies."""
    for m in bpy.data.materials:
        if not m.name.startswith("rock "): continue
        t = m.node_tree; b = t.nodes["Principled BSDF"]; pics = [bpy.data.images.load(os.path.abspath(GAME + name + k + ".webp"), check_existing=True) for k in ("-soft", "-soft-normal")]; pics[1].colorspace_settings.name = "Non-Color"
        c = t.nodes.new("ShaderNodeTexImage"); c.image = pics[0]; x = t.nodes.new("ShaderNodeMix"); x.data_type = "RGBA"; x.blend_type = "MULTIPLY"; x.inputs[0].default_value = 1; x.inputs[7].default_value = (*[min(1, v / .6) for v in m.diffuse_color[:3]], 1)
        t.links.new(c.outputs[0], x.inputs[6]); t.links.new(x.outputs[2], b.inputs["Base Color"])
        k = t.nodes.new("ShaderNodeTexImage"); k.image = pics[1]; q = t.nodes.new("ShaderNodeNormalMap"); t.links.new(k.outputs[0], q.inputs[1]); t.links.new(q.outputs[0], b.inputs["Normal"])

if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True); all = [part(n, p) for n, p in C.PARTS.items()]
    print("all", sum(map(write, all)))
    if "--blend" in sys.argv:
        for i, o in enumerate(all): o.location = ((i % 7 - 3) * 32, i // 7 * 50, 0)
        wear("limestone"); bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=C.OUT + "cliffs.blend", compress=True)
