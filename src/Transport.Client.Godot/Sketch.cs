using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Collects painted faces and the pen strokes along their edges, and turns them into one mesh each.
internal sealed class Sketch(int seed)
{
    public const string Black = "14090c";
    // The color of what is drawn. Strokes without a color of their own get a dark shade of it.
    public string Own = "6b5a55";
    // Ink is darker and stronger than the paint beside it, and darkest along edges.
    private static Color Shade(string color, int kind)
    {
        var c = new Color(color);
        float gray = c.R * 0.3f + c.G * 0.6f + c.B * 0.1f, dark = kind == 0 ? 0.42f : 0.3f;
        float Part(float v) => Math.Max(0, gray + (v - gray) * 1.4f) * dark;
        return new(Part(c.R), Part(c.G), Part(c.B));
    }
    // Glints have their own chance, so that they do not change the rest of the drawing.
    private readonly Random random = new(seed), sparkle = new(seed + 1000);
    private readonly record struct Line(Vector3 A, Vector3 B, float Width, int Taper, float Bow, Color Color, int Kind, Vector3 N, Vector3 Other, float Seed);
    private readonly List<Vector3> points = [], normals = [];
    private readonly List<Color> colors = [];
    private readonly List<Line> lines = [], glints = [];
    // How many pieces a curved stroke has.
    public int Rows = 4;
    public Transform3D Frame = Transform3D.Identity;
    // How far corners stray from the drawing board. Buildings lean more than vehicles.
    public float Wobble = 0.05f;

    public float Next(float a, float b) => a + random.NextSingle() * (b - a);
    public T Pick<T>(params T[] items) => items[random.Next(items.Length)];
    public bool Chance(double p) => random.NextDouble() < p;

    public void Within(Transform3D local, Action draw)
    {
        var before = Frame;
        Frame = before * local;
        draw();
        Frame = before;
    }

    // Taper 0 is a pen stroke, 1 thins towards the end, 2 swells in the middle and 3 has constant width.
    // Kind 0 is always drawn, 1 is a hard edge, 2 only an outline and 3 a mark on the face that n belongs to.
    public void Stroke(Vector3 a, Vector3 b, float width, int taper = 0, float bow = 0, string? color = null, int kind = 0, Vector3 n = default, Vector3 other = default) =>
        Add(Frame * a, Frame * b, width, taper, bow, color == null ? Shade(Own, kind) : new Color(color), kind, (Frame.Basis * n).Normalized(), (Frame.Basis * other).Normalized());

    private void Add(Vector3 a, Vector3 b, float width, int taper, float bow, Color color, int kind, Vector3 n, Vector3 other) =>
        lines.Add(new(a, b, width, taper, bow, color, kind, n, other, random.NextSingle()));

    private Vector3 Stray(Vector3 p)
    {
        if (Wobble == 0) return p;
        static float Wave(float a, float b) => MathF.Sin(a * 1.7f + b * 1.1f) * 0.6f + MathF.Sin(a * 2.7f + b * 3.1f) * 0.4f;
        return p + new Vector3(Wave(p.Y, p.Z), Wave(p.X, p.Z), Wave(p.Y, p.X)) * Wobble;
    }

    // Triangles with outward normals by winding. Edges between nearly flat faces stay without ink.
    public void Faces(IReadOnlyList<Vector3> corners, string color, Stuff stuff = Stuff.Plain, float width = 0.1f, float inked = 1, bool round = false, float cut = 3.2f)
    {
        var paint = new Color(color) { A = (int)stuff / 10f };
        var edges = new Dictionary<((int, int, int), (int, int, int)), (Vector3 A, Vector3 B, Vector3 N, Vector3? Other)>();
        static (int, int, int) Key(Vector3 v) => (Mathf.RoundToInt(v.X * 80), Mathf.RoundToInt(v.Y * 80), Mathf.RoundToInt(v.Z * 80));
        for (int i = 0; i < corners.Count; i += 3)
        {
            var t = new[] { Stray(Frame * corners[i]), Stray(Frame * corners[i + 1]), Stray(Frame * corners[i + 2]) };
            var n = (t[1] - t[0]).Cross(t[2] - t[0]);
            if (n.LengthSquared() < 1e-9f) continue;
            n = n.Normalized();
            // Godot draws clockwise faces as front.
            foreach (int k in new[] { 0, 2, 1 }) { points.Add(t[k]); normals.Add(n); colors.Add(paint); }
            for (int j = 0; j < 3 && inked > 0; j++)
            {
                var (a, b) = (t[j], t[(j + 1) % 3]);
                var key = Key(a).CompareTo(Key(b)) < 0 ? (Key(a), Key(b)) : (Key(b), Key(a));
                edges[key] = edges.TryGetValue(key, out var known) ? known with { Other = n } : (a, b, n, null);
            }
        }
        foreach (var (a, b, n, other) in edges.Values)
        {
            var m = other ?? -n;
            float bend = n.Dot(m), length = a.DistanceTo(b);
            if (other != null && bend > 0.96f || length < 0.08f || !Chance(inked)) continue;
            int kind = other != null && round && bend > 0.4f ? 2 : 1;
            int pieces = Math.Max(1, Mathf.RoundToInt(length / Next(cut * 0.6f, cut * 1.4f)));
            float from = 0;
            for (int i = 0; i < pieces; i++)
            {
                float to = i == pieces - 1 ? 1 : (i + Next(0.8f, 1.05f)) / pieces, gap = length > 1.4f ? Next(-0.02f, 0.05f) / pieces : 0;
                Add(a.Lerp(b, from + gap), a.Lerp(b, Math.Min(1.02f, to)), width * Next(0.75f, 1.3f), 0, Next(-0.012f, 0.012f), Shade(color, kind), kind, n, m);
                from = to + (length > 2.4f && Chance(0.3) ? Next(0.02f, 0.1f) / pieces : 0);
            }
            if (stuff is Stuff.Metal or Stuff.Rust && kind == 1 && other != null && bend < 0.5f && length > 0.3f && width >= 0.06f) Glint(a, b, n, m);
            if (kind != 1 || other == null || length < 1.2f || width < 0.08f) continue;
            Finish(a, b, n, m, length, color);
        }
    }

    // Light strokes just inside an edge, on either face. The shader shows those that catch the sun.
    private void Glint(Vector3 a, Vector3 b, Vector3 n, Vector3 m)
    {
        float length = a.DistanceTo(b);
        foreach (var (face, beside) in new[] { (n, m), (m, n) })
        {
            var into = face * face.Dot(beside) - beside;
            var shift = into.Normalized() * 0.07f + face * 0.02f;
            for (float at = sparkle.NextSingle() * 0.8f; at < length - 0.25f;)
            {
                float piece = Math.Min(length - at - 0.05f, 0.3f + sparkle.NextSingle() * 1.1f);
                glints.Add(new(a.MoveToward(b, at) + shift, a.MoveToward(b, at + piece) + shift, 0.08f + sparkle.NextSingle() * 0.06f, 0, 0, Colors.White, 4, face, (n + m).Normalized(), sparkle.NextSingle()));
                at += piece + 0.4f + sparkle.NextSingle() * 2.2f;
            }
        }
    }

    // Shine along the top of a rail.
    public void Streak(Vector3 a, Vector3 b, float width) => glints.Add(new(a, b, width, 3, 0, Colors.White, 5, Vector3.Up, Vector3.Up, 0));

    // A few light strokes below sunlit edges, and hatching that runs from an edge into the shade.
    private void Finish(Vector3 a, Vector3 b, Vector3 n, Vector3 m, float length, string color)
    {
        var wall = n.Y > 0.7f ? m : m.Y > 0.7f ? n : (Vector3?)null;
        if (wall is { } w && Chance(0.45))
        {
            var drop = w * 0.02f + Vector3.Down * 0.14f;
            float at = Next(0, 0.5f);
            Add((a + drop).Lerp(b + drop, at), (a + drop).Lerp(b + drop, at + Next(0.2f, 0.5f)), 0.055f, 0, 0, new("f0cdb4"), 3, w, w);
        }
        var shaded = n.Dot(Ink.Sun) < m.Dot(Ink.Sun) ? n : m;
        if (shaded.Dot(Ink.Sun) >= 0.1f || length < 1.6f || !Chance(0.5)) return;
        var run = (b - a).Normalized();
        var into = shaded.Cross(run);
        if (into.Dot(n + m) > 0) into = -into;
        float start = Next(0.02f, 0.6f);
        for (int i = 0, count = random.Next(3, 8); i < count; i++)
        {
            var p = a.Lerp(b, Math.Min(0.98f, start + i * 0.19f / length)) + shaded * 0.02f;
            Add(p, p + into * Next(0.25f, 0.8f) + run * 0.15f, 0.07f, 1, 0, Shade(color, 3), 3, shaded, shaded);
        }
    }

    public static Transform3D At(float x, float y, float z, float turn = 0, float tilt = 0, float roll = 0) =>
        new(Basis.FromEuler(new(tilt, turn, roll)), new(x, y, z));

    public void Box(Transform3D pose, Vector3 size, string color, Stuff stuff = Stuff.Plain, float width = 0.1f, float inked = 1)
    {
        var h = size / 2;
        var corners = new List<Vector3>();
        void Side(Vector3 n, Vector3 u)
        {
            var v = n.Cross(u);
            Vector3 P(int a, int b) => pose * ((n + u * a + v * b) * h);
            corners.AddRange([P(-1, -1), P(1, -1), P(1, 1), P(-1, -1), P(1, 1), P(-1, 1)]);
        }
        foreach (int s in new[] { -1, 1 })
        {
            Side(Vector3.Right * s, Vector3.Up);
            Side(Vector3.Up * s, Vector3.Back);
            Side(Vector3.Back * s, Vector3.Right);
        }
        Faces(corners, color, stuff, width, inked);
    }

    public void Box(float x, float y, float z, float w, float h, float d, string color, Stuff stuff = Stuff.Plain, float width = 0.1f, float inked = 1) =>
        Box(At(x, y, z), new(w, h, d), color, stuff, width, inked);

    // Stands on its own y axis.
    public void Tube(Transform3D pose, float bottom, float top, float height, string color, Stuff stuff = Stuff.Plain, int sides = 12, float width = 0.1f, float inked = 1, bool caps = true)
    {
        var corners = new List<Vector3>();
        Vector3 P(int i, bool up)
        {
            float a = Mathf.Tau * i / sides, r = up ? top : bottom;
            return pose * new Vector3(MathF.Cos(a) * r, up ? height / 2 : -height / 2, MathF.Sin(a) * r);
        }
        for (int i = 0; i < sides; i++)
        {
            corners.AddRange([P(i, false), P(i, true), P(i + 1, true), P(i, false), P(i + 1, true), P(i + 1, false)]);
            if (!caps) continue;
            corners.AddRange([pose * new Vector3(0, height / 2, 0), P(i + 1, true), P(i, true)]);
            corners.AddRange([pose * new Vector3(0, -height / 2, 0), P(i, false), P(i + 1, false)]);
        }
        Faces(corners, color, stuff, width, inked, true);
    }

    public void Limb(Vector3 a, Vector3 b, float from, float to, string color, Stuff stuff = Stuff.Plain, int sides = 5, float width = 0.08f)
    {
        var d = b - a;
        var up = d.Normalized();
        var x = up.Cross(MathF.Abs(up.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        Tube(new(new Basis(x, up, x.Cross(up)), (a + b) / 2), from, to, d.Length(), color, stuff, sides, width, 1, false);
    }

    // A corrugated sheet, w wide and h high in its own plane, with a torn lower edge.
    public void Sheet(Transform3D pose, float w, float h, string color, float torn = 0.08f)
    {
        int ribs = Math.Max(2, Mathf.RoundToInt(w / 0.34f));
        var cut = Enumerable.Range(0, ribs + 1).Select(_ => Next(0, torn)).ToArray();
        Vector3 P(int i, float v) => pose * new Vector3(((float)i / ribs - 0.5f) * w, (0.5f - v) * h, i % 2 == 0 ? -0.03f : 0.09f);
        var corners = new List<Vector3>();
        for (int i = 0; i < ribs; i++)
            corners.AddRange([P(i, 0), P(i, 1 - cut[i]), P(i + 1, 0), P(i + 1, 0), P(i, 1 - cut[i]), P(i + 1, 1 - cut[i + 1])]);
        Faces(corners, color, Stuff.Rust, 0.07f, 0.7f);
    }

    public ArrayMesh? Painted(Material material) => points.Count == 0 ? null : Paint(new(), material);
    public ArrayMesh? Inked(Material material) => lines.Count == 0 ? null : Shiny(Pen(new(), material, lines, Rows));
    private ArrayMesh Shiny(ArrayMesh mesh) => glints.Count == 0 ? mesh : Pen(mesh, Ink.Glints(), glints, Rows);

    // For a whole model. The second mesh is for views from far away and has only the main edges as plain lines.
    public (ArrayMesh Near, ArrayMesh Far) Both(bool standing)
    {
        var (paint, ink) = (standing ? Ink.Paint(true) : Ink.Carried(), Ink.Strokes(standing));
        var main = lines.Where(l => l.Kind is 1 or 2 && l.Width >= 0.085f).Select(l => l with { Taper = 3 }).ToList();
        return (Shiny(Pen(Paint(new(), paint), ink, lines, Rows)), Pen(Paint(new(), paint), ink, main, 1));
    }

    private ArrayMesh Paint(ArrayMesh mesh, Material material)
    {
        var arrays = Arrays();
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        return Surface(mesh, arrays, material, 0);
    }

    // The layout is described in ink.gdshader.
    private static ArrayMesh Pen(ArrayMesh mesh, Material material, List<Line> lines, int curved) => Surface(mesh, Strokes(lines, curved), material, PenFormat);

    // A stroke along a fold of the land. Its color comes from the material, because the land changes colors with the map.
    public void Fold(Vector3 a, Vector3 b, float width, Vector3 n, Vector3 other) => Add(a, b, width, 0, Next(-0.02f, 0.02f), Colors.Black, 1, n, other);
    // Prepared on a worker. Land turns it into a mesh.
    public Godot.Collections.Array? Strokes() => lines.Count == 0 ? null : Strokes(lines, 2);
    public static ArrayMesh Drawn(Godot.Collections.Array strokes, Material material) => Surface(new(), strokes, material, PenFormat);

    private static Godot.Collections.Array Strokes(List<Line> lines, int curved)
    {
        List<Vector3> starts = [];
        List<Color> inks = [];
        List<float> ends = [], left = [], right = [];
        List<Vector2> along = [], shape = [];
        List<int> order = [];
        foreach (var l in lines)
        {
            int first = starts.Count, rows = l.Taper == 3 ? 1 : curved;
            for (int row = 0; row <= rows; row++)
                foreach (int side in new[] { -1, 1 })
                {
                    starts.Add(l.A);
                    ends.AddRange([l.B.X, l.B.Y, l.B.Z, l.Seed]);
                    left.AddRange([l.N.X, l.N.Y, l.N.Z, l.Kind]);
                    right.AddRange([l.Other.X, l.Other.Y, l.Other.Z, l.Width]);
                    along.Add(new((float)row / rows, side));
                    shape.Add(new(l.Bow, l.Taper));
                    inks.Add(l.Color);
                }
            for (int row = 0; row < rows; row++)
            {
                int i = first + row * 2;
                order.AddRange([i, i + 2, i + 1, i + 1, i + 2, i + 3]);
            }
        }
        var arrays = Arrays();
        arrays[(int)Mesh.ArrayType.Vertex] = starts.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = inks.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = along.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = shape.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = ends.ToArray();
        arrays[(int)Mesh.ArrayType.Custom1] = left.ToArray();
        arrays[(int)Mesh.ArrayType.Custom2] = right.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = order.ToArray();
        return arrays;
    }

    private static readonly long PenFormat = new[] { Mesh.ArrayFormat.FormatCustom0Shift, Mesh.ArrayFormat.FormatCustom1Shift, Mesh.ArrayFormat.FormatCustom2Shift }
        .Aggregate(0L, (format, shift) => format | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)shift);

    public static Godot.Collections.Array Arrays()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        return arrays;
    }

    public static ArrayMesh Surface(ArrayMesh mesh, Godot.Collections.Array arrays, Material material, long format)
    {
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)format);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        return mesh;
    }
}
