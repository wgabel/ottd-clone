using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

// The form of one shape around its middle: a box with rounded edges and a narrower top, a flowing shape, a
// pitched roof with its ridge from left to right, or an arch that opens to the front.
internal readonly record struct Body(Vector3 Half, float Radius, float Taper, bool Upright, Flow? Flow = null, Form Form = Form.Box, float Opening = 0, float Pointed = 0)
{
    // Thinner edges are sharp.
    private const float Sharp = 1e-5f;

    public static Body Of(Layer layer, Vector3 half, double round, Flow? flow)
    {
        if (flow != null) return new(half, 0, 0, false, flow, Form.Flowing);
        if (layer.Form != Form.Box) return new(half, 0, layer.Form == Form.Roof ? (float)layer.Taper / 100 : 0, false, null, layer.Form, (float)layer.Opening / 100, (float)layer.Pointed / 100);
        float least = layer.Upright ? Math.Min(half.X, half.Z) : Math.Min(half.X, Math.Min(half.Y, half.Z)), radius = least * (float)Math.Clamp(round / 100, 0, 1);
        return new(half, radius < Sharp ? 0 : radius, (float)layer.Taper / 100, layer.Upright);
    }

    // How many triangles one shape of a layer has at most.
    public static int Faces(Layer layer)
    {
        int n = (int)layer.Facets;
        if (layer.Form == Form.Flowing) return Flow.Faces(layer);
        if (layer.Form == Form.Roof) return 12;
        if (layer.Form == Form.Arch) return 8 * (2 * n + 2) + 4;
        return layer.Roundness <= 0 && layer.StrayRound <= 0 ? 12 : layer.Upright ? 16 * (n + 1) : 8 * n * n + 24 * n + 12;
    }

    // Moves a point of the sharp box to the same place of the finished shape. Points on its surface stay on the surface.
    public Vector3 Skin(Vector3 p)
    {
        if (Flow != null) return Flow.Skin(p, Half);
        if (Form == Form.Arch) return p with { X = p.X * Width(p.Y) };
        var flat = new Vector3(Half.X - Radius, Upright ? Half.Y : Half.Y - Radius, Half.Z - Radius);
        var inner = p.Clamp(-flat, flat);
        var d = p - inner;
        float far = Math.Max(Math.Abs(d.X), Math.Max(Math.Abs(d.Y), Math.Abs(d.Z)));
        return Narrow(far > 0 ? inner + d * (far / d.Length()) : p);
    }

    private Vector3 Narrow(Vector3 p)
    {
        float up = Math.Clamp(p.Y / Half.Y + 1, 0, 2) / 2, s = 1 - Taper * up;
        if (Form == Form.Roof) return new(p.X * s, p.Y, p.Z * (1 - up));
        return new(p.X * s, p.Y, p.Z * s);
    }

    // The upper part of an arch from one side to the middle, as shares of its half width and its rise.
    private Vector2 Bow(float share)
    {
        float round = share * Mathf.Pi / 2, sharp = share * Mathf.Pi / 3;
        return new Vector2(MathF.Cos(round), MathF.Sin(round)).Lerp(new(2 * MathF.Cos(sharp) - 1, MathF.Sin(sharp) * 2 / MathF.Sqrt(3)), Pointed);
    }
    private float Rise => Math.Min(2 * Half.Y, Half.X * (1 + 0.7f * Pointed));

    // How wide an arch is at a height, compared with its foot.
    private float Width(float y)
    {
        float above = (y - Half.Y + Rise) / Rise;
        if (above <= 0) return 1;
        float low = 0, high = 1;
        for (int i = 0; i < 12; i++) { float middle = (low + high) / 2; if (Bow(middle).Y < above) low = middle; else high = middle; }
        return Bow(low).X;
    }

    private List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> Arch(int facets)
    {
        List<(Vector3, Vector3, Vector3, Vector3)> all = [];
        // From the right foot over the top to the left foot, and the same around the opening.
        float start = Half.Y - Rise, foot = -Half.Y, deep = Half.Z;
        List<Vector2> outer = [new(Half.X, foot)];
        for (int i = 0; i <= facets; i++) { var b = Bow((float)i / facets); outer.Add(new(b.X * Half.X, start + b.Y * Rise)); }
        for (int i = outer.Count - 2; i >= 0; i--) outer.Add(new(-outer[i].X, outer[i].Y));
        float open = Opening;
        var inner = outer.Select(p => new Vector2(p.X * open, p.Y <= start ? p.Y : start + (p.Y - start) * open)).ToList();
        for (int i = 0; i + 1 < outer.Count; i++)
        {
            Vector2 a = outer[i], b = outer[i + 1], c = inner[i + 1], d = inner[i];
            foreach (int side in new[] { -1, 1 }) Quad(At(a, side), At(b, side), At(c, side), At(d, side), new(0, 0, side));
            var away = (a + b) / 2 - new Vector2(0, Math.Min(start, (a.Y + b.Y) / 2));
            Quad(At(a, -1), At(b, -1), At(b, 1), At(a, 1), new(away.X, away.Y, 0));
            if (open > 0) Quad(At(d, -1), At(c, -1), At(c, 1), At(d, 1), new(-away.X, -away.Y, 0));
        }
        foreach (int i in new[] { 0, outer.Count - 1 }) Quad(At(outer[i], -1), At(outer[i], 1), At(inner[i], 1), At(inner[i], -1), Vector3.Down);
        return all;

        Vector3 At(Vector2 p, int side) => new(p.X, p.Y, side * deep);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outside) { Triangle(a, b, c, outside); Triangle(a, c, d, outside); }
        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outside)
        {
            var across = (b - a).Cross(c - a);
            float size = across.Length();
            if (size < 1e-12f) return;
            if (across.Dot(outside) < 0) (b, c, across) = (c, b, -across);
            all.Add((a, c, b, across / size));
        }
    }

    // Three corners and the direction of each triangle. Godot wants corners clockwise when seen from outside.
    public List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> Triangles(int facets)
    {
        if (Flow != null) return Flow.Triangles(Half);
        if (Form == Form.Arch) return Arch(facets);
        List<(Vector3, Vector3, Vector3, Vector3)> all = [];
        var body = this;
        var half = Half;
        float r = Radius;
        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            (a, b, c) = (body.Narrow(a), body.Narrow(b), body.Narrow(c));
            var across = (b - a).Cross(c - a);
            float size = across.Length();
            if (size < 1e-12f) return;
            // The middle lies inside, so this tells which side is outside.
            if (across.Dot(a + b + c) < 0) (b, c, across) = (c, b, -across);
            all.Add((a, c, b, across / size));
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Triangle(a, b, c); Triangle(a, c, d); }

        if (r <= 0)
        {
            for (int axis = 0; axis < 3; axis++)
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 P(int u, int v) { var p = Vector3.Zero; p[axis] = side * half[axis]; p[(axis + 1) % 3] = u * half[(axis + 1) % 3]; p[(axis + 2) % 3] = v * half[(axis + 2) % 3]; return p; }
                    Quad(P(-1, -1), P(1, -1), P(1, 1), P(-1, 1));
                }
            return all;
        }

        if (Upright)
        {
            var ring = new List<Vector3>();
            for (int corner = 0; corner < 4; corner++)
                for (int i = 0; i <= facets; i++)
                {
                    float angle = (corner + (float)i / facets) * Mathf.Pi / 2;
                    ring.Add(new((corner is 0 or 3 ? 1 : -1) * (half.X - r) + MathF.Cos(angle) * r, 0, (corner < 2 ? 1 : -1) * (half.Z - r) + MathF.Sin(angle) * r));
                }
            var up = new Vector3(0, half.Y, 0);
            for (int i = 0; i < ring.Count; i++)
            {
                var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
                Quad(a - up, b - up, b + up, a + up);
                Triangle(up, a + up, b + up);
                Triangle(-up, a - up, b - up);
            }
            return all;
        }

        // Where the rounding of a corner begins, and a step on it. The three steps add up to the number of facets.
        var flat = half - new Vector3(r, r, r);
        float Bow(int step) => MathF.Sin(Mathf.Pi / 2 * step / facets);
        Vector3 At(Vector3I side, Vector3I step) => side * (flat + new Vector3(Bow(step.X), Bow(step.Y), Bow(step.Z)).Normalized() * r);
        foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    Vector3 P(int i, int j) => At(new(x, y, z), new(i, j, facets - i - j));
                    for (int i = 0; i < facets; i++)
                        for (int j = 0; j < facets - i; j++)
                        {
                            Triangle(P(i, j), P(i + 1, j), P(i, j + 1));
                            if (i + j < facets - 1) Triangle(P(i + 1, j), P(i + 1, j + 1), P(i, j + 1));
                        }
                }
        for (int axis = 0; axis < 3; axis++)
        {
            int next = (axis + 1) % 3, last = (axis + 2) % 3;
            Vector3 P(int along, int u, int v, int stepAlong, int stepU, int stepV)
            {
                Vector3I side = default, step = default;
                (side[axis], side[next], side[last]) = (along, u, v);
                (step[axis], step[next], step[last]) = (stepAlong, stepU, stepV);
                return At(side, step);
            }
            foreach (int u in new[] { -1, 1 })
            {
                Quad(P(u, -1, -1, facets, 0, 0), P(u, 1, -1, facets, 0, 0), P(u, 1, 1, facets, 0, 0), P(u, -1, 1, facets, 0, 0));
                foreach (int v in new[] { -1, 1 })
                    for (int i = 0; i < facets; i++)
                        Quad(P(-1, u, v, 0, i, facets - i), P(1, u, v, 0, i, facets - i), P(1, u, v, 0, i + 1, facets - i - 1), P(-1, u, v, 0, i + 1, facets - i - 1));
            }
        }
        return all;
    }
}

// All shapes of one layer as triangles, for drawing and for finding what is under the mouse.
internal sealed class LayerMesh(int id)
{
    public int Id { get; } = id;
    public List<Vector3> Points { get; } = [];
    public List<Vector3> Normals { get; } = [];
    // Where the points of each copy begin.
    public List<int> Copies { get; } = [];

    // How far along the ray the first triangle lies.
    public float? Hit(Vector3 from, Vector3 along)
    {
        float? best = null;
        for (int i = 0; i < Points.Count; i += 3)
        {
            var a = Points[i];
            Vector3 u = Points[i + 1] - a, v = Points[i + 2] - a, p = along.Cross(v), s = from - a;
            float size = u.Dot(p);
            if (size == 0) continue;
            float b = s.Dot(p) / size;
            if (b < 0 || b > 1) continue;
            var q = s.Cross(u);
            float c = along.Dot(q) / size, far = v.Dot(q) / size;
            if (c >= 0 && b + c <= 1 && far > 0 && !(far >= best)) best = far;
        }
        return best;
    }
}

// Turns the layers of a concept into shapes. The same concept always gives the same shapes.
internal sealed class ConceptMesh
{
    private readonly Dictionary<int, LayerMesh> meshes = [];
    private readonly Dictionary<(Body, int), List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)>> bodies = [];
    private readonly int levels;

    private ConceptMesh(int levels) => this.levels = levels;

    public static IReadOnlyCollection<LayerMesh> Build(Concept concept, int levels = int.MaxValue)
    {
        var mesh = new ConceptMesh(levels);
        mesh.Grow(concept.Layers, 1, Transform3D.Identity, null, 1);
        return mesh.meshes.Values;
    }

    private void Grow(ImmutableArray<Layer> layers, int level, Transform3D frame, Body? parent, ulong path)
    {
        if (level > levels) return;
        foreach (var layer in layers)
        {
            if (!meshes.TryGetValue(layer.Id, out var mesh)) meshes[layer.Id] = mesh = new(layer.Id);
            var flow = layer.Form == Form.Flowing ? new Flow(layer) : null;
            var spots = layer.Pattern == Pattern.Scatter ? Scatter(layer, parent, path) : null;
            for (int i = 0; i < layer.Copies; i++)
            {
                // Each copy has random numbers of its own, so more copies never change the others.
                ulong own = Mix(path ^ Mix((ulong)(uint)layer.Seed << 32 | (uint)i));
                float Stray(int channel) => (float)(Mix(own + (ulong)channel) >> 11) / (1ul << 52) - 1;
                float size = (float)layer.StraySize / 100 * 0.9f, turn = (float)layer.StrayTurn / 100;
                var body = Body.Of(layer, layer.Half * new Vector3(1 + size * Stray(1), 1 + size * Stray(2), 1 + size * Stray(3)), layer.Roundness + layer.StrayRound * Stray(4), flow);
                var triangles = Triangles(body, (int)layer.Facets);
                var place = Place(layer, i, body, triangles, parent, new Vector3(Stray(5), Stray(6), Stray(7)) * (float)layer.StrayPosition / 200, spots?[i] ?? Vector3.Zero);
                if (turn > 0) place.Basis *= Basis.FromEuler(new(Stray(8) * turn * 0.45f, Stray(9) * turn * Mathf.Pi / 2, Stray(10) * turn * 0.45f));
                // Copies in a mirror are reflections with everything glued to them.
                var side = Vector3.One;
                if (layer.Pattern == Pattern.Mirror)
                {
                    if (layer.Along != Vector3.Axis.Z && i % 2 == 1) side.X = -1;
                    if (layer.Along == Vector3.Axis.Z && i == 1 || i >= 2) side.Z = -1;
                }
                var pose = frame * new Transform3D(Basis.FromScale(side), Vector3.Zero) * place;
                Draw(mesh, pose, triangles);
                Grow(layer.Children, level + 1, pose, body, own);
            }
        }
    }

    private List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> Triangles(Body body, int facets)
    {
        if (!bodies.TryGetValue((body, facets), out var triangles)) bodies[(body, facets)] = triangles = body.Triangles(facets);
        return triangles;
    }

    // The lowest point of a flowing shape, or the lowest above something of this half size. A hat rests on a thin stem with the
    // hollow side and on a wide floor with its rim.
    private static float Lowest(List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> triangles, Vector3 within)
    {
        float low = float.MaxValue;
        foreach (var (a, b, c, _) in triangles)
        {
            Look(a);
            Look(b);
            Look(c);
        }
        return low == float.MaxValue ? 0 : low;
        void Look(Vector3 p) { if (p.Y < low && Math.Abs(p.X) <= within.X && Math.Abs(p.Z) <= within.Z) low = p.Y; }
    }

    private static void Draw(LayerMesh mesh, Transform3D pose, List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> triangles)
    {
        // A reflection turns the order of corners around.
        bool reflected = pose.Basis.Determinant() < 0;
        mesh.Copies.Add(mesh.Points.Count);
        foreach (var (a, b, c, normal) in triangles)
        {
            mesh.Points.Add(pose * a);
            mesh.Points.Add(pose * (reflected ? c : b));
            mesh.Points.Add(pose * (reflected ? b : c));
            var up = pose.Basis * normal;
            for (int i = 0; i < 3; i++) mesh.Normals.Add(up);
        }
    }

    private readonly Dictionary<int, float> widths = [];

    // How far a shape reaches from its middle with everything glued to it, in metres.
    private float WidthOf(Layer layer)
    {
        if (widths.TryGetValue(layer.Id, out float known)) return known;
        var alone = new ConceptMesh(int.MaxValue);
        alone.Grow([layer with { Pattern = Pattern.None, OffsetX = 0, OffsetY = 0, OffsetZ = 0, StrayPosition = 0 }], 1, Transform3D.Identity, null, 1);
        return widths[layer.Id] = alone.meshes.Values.SelectMany(m => m.Points).Select(p => new Vector2(p.X, p.Z).Length()).DefaultIfEmpty(0).Max();
    }

    // Random places that keep room between them. Each is chosen after the ones before it, so more copies never move the others. If there
    // is no room left, a copy goes where it is least crowded.
    private Vector3[] Scatter(Layer layer, Body? parent, ulong path)
    {
        const int tries = 60;
        // On the side of a parent they spread over that side, and otherwise over the ground or the top.
        var offset = layer.Offset;
        int up = parent == null || Math.Abs(offset.Y) >= 0.99f ? 1 : Math.Abs(offset.X) >= 0.99f ? 0 : Math.Abs(offset.Z) >= 0.99f ? 2 : 1;
        var metres = parent is { } on ? on.Half + layer.Half : Vector3.One * (float)Layer.Cube;
        float room = WidthOf(layer) * 2 * (float)layer.Room / 100, spread = (float)layer.Radius / 100;
        var spots = new Vector3[layer.Copies];
        for (int i = 0; i < spots.Length; i++)
        {
            float widest = -1;
            for (int t = 0; t < tries && widest < room; t++)
            {
                ulong roll = Mix(path ^ Mix((ulong)(uint)layer.Seed << 32 | (uint)(i * tries + t)) ^ 77);
                float angle = (roll & 0xFFFF) / 65536f * Mathf.Tau, far = MathF.Sqrt(((roll >> 16) & 0xFFFF) / 65536f) * spread;
                var spot = Vector3.Zero;
                spot[(up + 1) % 3] = MathF.Cos(angle) * far;
                spot[(up + 2) % 3] = MathF.Sin(angle) * far;
                float near = float.MaxValue;
                for (int j = 0; j < i; j++) near = Math.Min(near, ((spots[j] - spot) * metres).Length());
                if (near > widest) (widest, spots[i]) = (near, spot);
            }
        }
        return spots;
    }

    // Where a copy stands on its parent, or on the ground.
    private static Transform3D Place(Layer layer, int index, Body body, List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> triangles, Body? parent, Vector3 stray, Vector3 spot)
    {
        // Copies go up from the offset. To the sides the offset is in their middle.
        float middle = index - (layer.Copies - 1) / 2f;
        var at = layer.Offset + spot;
        if (layer.Pattern is Pattern.Line or Pattern.Circle) at += layer.Step * new Vector3(middle, index, middle);
        var turn = Basis.Identity;
        var own = layer.Turn;
        bool tipped = own != Basis.Identity;
        int axis = (int)layer.Along;
        bool standing = layer.Along == Vector3.Axis.Y;
        float radius = (float)layer.Radius / 100;
        if (layer.Pattern == Pattern.Circle)
        {
            float angle = Mathf.Tau * index / layer.Copies, c = MathF.Cos(angle), s = MathF.Sin(angle);
            // Copies turn with the circle, so that it looks the same from each of them.
            var (way, spin) = layer.Along switch
            {
                Vector3.Axis.Y => (new Vector3(c, 0, s), new Basis(Vector3.Up, -angle)),
                Vector3.Axis.Z => (new Vector3(c, s, 0), new Basis(Vector3.Back, angle)),
                _ => (new Vector3(0, c, s), new Basis(Vector3.Right, angle))
            };
            turn = spin;
            // Around the sides of a parent a circle follows its outline. On top of it, it is a plain circle.
            float hug = parent == null ? 0 : 1 - Mathf.SmoothStep(0.9f, 1, Math.Abs(at[axis]));
            float longest = Math.Max(Math.Abs(way.X), Math.Max(Math.Abs(way.Y), Math.Abs(way.Z)));
            at += way * (Math.Min(radius, 1) * Mathf.Lerp(1, 1 / longest, hug) + Math.Max(radius - 1, 0));
        }

        turn *= own;
        if (parent is not { } on)
        {
            at += new Vector3(stray.X, 0, stray.Z);
            // The lowest shape of a standing circle touches the ground.
            float lift = (tipped ? -triangles.Min(t => Math.Min((turn * t.A).Y, Math.Min((turn * t.B).Y, (turn * t.C).Y))) : body.Flow == null ? body.Half.Y : -Lowest(triangles, Vector3.Inf)) + (layer.Pattern == Pattern.Circle && !standing ? radius * (float)Layer.Cube : 0);
            return new(turn, at * (float)Layer.Cube + new Vector3(0, lift, 0));
        }
        // Shapes stray along the surface that they touch and never away from it.
        for (int i = 0; i < 3; i++)
            if (Math.Abs(at[i]) < 0.99f) at[i] = Math.Clamp(at[i] + stray[i], -0.99f, 0.99f);
        var inside = at.Clamp(-Vector3.One, Vector3.One);
        // The point of the parent, and the point of this shape that touches it. In the middle both are the middle.
        // Beyond the surface, distances go on as they were on it, so that steps stay even where they hang over an edge. Copies in a
        // circle are turned, so for them this holds only along its axis.
        var reach = on.Half;
        if (layer.Pattern != Pattern.Circle) reach += layer.Half; else reach[axis] += layer.Half[axis];
        var point = on.Skin(inside * on.Half) + (at - inside) * reach;
        var facing = turn.Inverse() * -inside;
        // A tipped shape touches with the place that faces its parent, so a slanted beam sinks in a little and leaves no gap.
        float most = Largest(facing);
        facing = (tipped && most > 0 ? facing * (Largest(inside) / most) : facing.Clamp(-Vector3.One, Vector3.One)) * body.Half;
        var touch = body.Flow != null && !tipped && inside.Y > 0.99f ? new Vector3(facing.X, Lowest(triangles, on.Half), facing.Z) : body.Skin(facing);
        return new(turn, point - turn * touch);
    }

    private static float Largest(Vector3 v) => Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));

    private static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EB;
        return x ^ (x >> 31);
    }
}
