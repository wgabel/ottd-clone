using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

// Turns a concept into one combined model that Blender can open. Shapes that cross are joined into one skin, so nothing is left inside,
// and small details are smoothed away.
internal static class ConceptExport
{
    // Metres. The usual size of details that disappear, and the largest.
    public const double Smoothing = 0.02, Most = 1;

    // Writes a .glb file and says how many triangles it has.
    public static async Task<string> Write(Node host, Concept concept, string file, double smoothing, bool openBelow)
    {
        if (!file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The name of the file must end with .glb.");
        var (points, colors, materials, before) = await Join(host, concept);
        // This can take a while and needs nothing from the engine.
        var skin = await Task.Run(() => Skin.Smooth(points, colors, smoothing));
        // The land hides what lies on it.
        if (openBelow) skin.RemoveAll(t => t.A.Y < 0.001f && t.B.Y < 0.001f && t.C.Y < 0.001f && Skin.Across(t.A, t.B, t.C).Y > 0);
        if (skin.Count == 0) throw new InvalidDataException("Nothing of this concept can be seen.");

        var model = new MeshInstance3D { Name = Path.GetFileNameWithoutExtension(file), Mesh = Shape(skin, materials) };
        var root = new Node3D { Name = "Concept" };
        root.AddChild(model);
        try
        {
            var (document, state) = (new GltfDocument(), new GltfState());
            var error = document.AppendFromScene(root, state);
            if (error == Error.Ok) error = document.WriteToFilesystem(state, file);
            if (error != Error.Ok) throw new IOException($"Could not write {Path.GetFileName(file)}. {error}");
        }
        finally { root.Free(); }
        return FormattableString.Invariant($"Exported {Path.GetFileName(file)}. {before} triangles before, {skin.Count} after");
    }

    // The outer skin of all shapes together, with the material of every triangle.
    private static async Task<(Vector3[] Points, int[] Colors, List<StandardMaterial3D> Materials, int Before)> Join(Node host, Concept concept)
    {
        var colors = ConceptPaint.Colors(concept);
        var layers = concept.All().ToDictionary(l => l.Layer.Id, l => l.Layer);
        Dictionary<(Color, bool, double), StandardMaterial3D> known = [];
        var all = new CsgCombiner3D { Visible = false };
        int before = 0;
        foreach (var mesh in ConceptMesh.Build(concept))
        {
            var layer = layers[mesh.Id];
            var key = (colors[mesh.Id], layer.Light, layer.Light ? layer.Strength : 0);
            if (!known.TryGetValue(key, out var material)) known[key] = material = Named(key.Item1, key.Item2, key.Item3);
            before += mesh.Points.Count / 3;
            for (int i = 0; i < mesh.Copies.Count; i++)
            {
                int from = mesh.Copies[i], to = i + 1 < mesh.Copies.Count ? mesh.Copies[i + 1] : mesh.Points.Count;
                var points = Skin.Closed(mesh.Points.GetRange(from, to - from));
                if (points == null)
                {
                    all.Free();
                    throw new InvalidDataException($"{layer.Title} is not a closed shape and cannot be joined.");
                }
                if (points.Length > 0) all.AddChild(new CsgMesh3D { Mesh = Plain(points), Material = material });
            }
        }
        host.AddChild(all);
        // The engine joins them at the end of a frame.
        for (int i = 0; i < 2; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var joined = all.BakeStaticMesh();
        all.Free();
        if (joined == null || joined.GetSurfaceCount() == 0) throw new InvalidDataException("The shapes could not be joined.");
        List<Vector3> skin = [];
        List<int> paint = [];
        List<StandardMaterial3D> materials = [.. known.Values];
        for (int s = 0; s < joined.GetSurfaceCount(); s++)
        {
            var arrays = joined.SurfaceGetArrays(s);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            skin.AddRange(index.Length == 0 ? points : index.Select(i => points[i]));
            int color = materials.IndexOf((StandardMaterial3D)joined.SurfaceGetMaterial(s));
            while (paint.Count < skin.Count / 3) paint.Add(color);
        }
        return ([.. skin], [.. paint], materials, before);
    }

    // Blender lists materials by name.
    private static StandardMaterial3D Named(Color color, bool light, double strength)
    {
        var made = ConceptPaint.Material(color, light, strength);
        string digits = color.ToHtml(false);
        string name = ConceptPaint.Swatches.FirstOrDefault(s => s.Color == digits).Name ?? (color == ConceptPaint.Clay ? "Clay" : $"Color {digits}");
        made.ResourceName = light ? FormattableString.Invariant($"{name}, light {strength:0}") : name;
        return made;
    }

    private static ArrayMesh Plain(Vector3[] points)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return made;
    }

    // One surface for every material. Triangles of one flat face share corners and different faces do not, which keeps edges crisp.
    private static ArrayMesh Shape(List<Skin.Face> skin, List<StandardMaterial3D> materials)
    {
        var made = new ArrayMesh();
        foreach (var part in skin.GroupBy(t => t.Color).OrderBy(g => g.Key))
        {
            Dictionary<(Vector3, Vector3I), int> known = [];
            List<Vector3> points = [], normals = [];
            List<int> index = [];
            foreach (var t in part)
            {
                // Godot goes clockwise around a triangle seen from outside.
                var normal = -Skin.Across(t.A, t.B, t.C).Normalized();
                foreach (var p in new[] { t.A, t.B, t.C })
                {
                    var key = (p, (Vector3I)(normal * 500).Round());
                    if (!known.TryGetValue(key, out int at))
                    {
                        known[key] = at = points.Count;
                        points.Add(p);
                        normals.Add(normal);
                    }
                    index.Add(at);
                }
            }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
            made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            made.SurfaceSetMaterial(made.GetSurfaceCount() - 1, materials[part.Key]);
        }
        return made;
    }
}

// The surface of a model as triangles that share their corners. Smoothing moves one corner after another onto a neighbor, as long as no
// face that was there at the beginning ends up farther away than the size of the smallest detail.
internal sealed class Skin
{
    public readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, int Color);
    // Metres. Points this close are the same, and thinner triangles have no direction of their own.
    private const double Same = 1e-5, Thin = 1e-4;

    // The flat faces that a corner must stay on, as a direction and a distance.
    private readonly record struct Plane(double X, double Y, double Z, double D)
    {
        public double Off(in Spot p) => Math.Abs(X * p.X + Y * p.Y + Z * p.Z - D);
    }
    private readonly record struct Spot(double X, double Y, double Z)
    {
        public static Spot operator -(Spot a, Spot b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public Spot Cross(Spot o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
        public double Dot(Spot o) => X * o.X + Y * o.Y + Z * o.Z;
        public double Length => Math.Sqrt(Dot(this));
    }

    private readonly List<Vector3> corners = [];
    private readonly List<Spot> spots = [];
    private readonly List<int[]> faces = [];
    private readonly List<int> colors = [];
    private readonly List<HashSet<int>> around = [];
    private readonly List<List<Plane>> planes = [];
    private readonly List<int> changed = [];

    public static Vector3 Across(Vector3 a, Vector3 b, Vector3 c) => (b - a).Cross(c - a);

    // The same triangles with exactly equal corners, or nothing if there is a hole in the shape.
    public static Vector3[]? Closed(List<Vector3> points)
    {
        var skin = new Skin(points, null);
        Dictionary<(int, int), int> edges = [];
        foreach (var f in skin.faces)
            for (int i = 0; i < 3; i++) edges[(f[i], f[(i + 1) % 3])] = edges.GetValueOrDefault((f[i], f[(i + 1) % 3])) + 1;
        if (edges.Any(e => edges.GetValueOrDefault((e.Key.Item2, e.Key.Item1)) != e.Value)) return null;
        return [.. skin.faces.SelectMany(f => f).Select(i => skin.corners[i])];
    }

    public static List<Face> Smooth(Vector3[] points, int[] colors, double small)
    {
        var skin = new Skin(points, colors);
        // Without any smoothing only corners that change nothing disappear.
        skin.Collapse(Math.Max(small, 1e-4));
        List<Face> all = [];
        for (int i = 0; i < skin.faces.Count; i++)
            if (skin.faces[i] is { Length: 3 } f) all.Add(new(skin.corners[f[0]], skin.corners[f[1]], skin.corners[f[2]], skin.colors[i]));
        return all;
    }

    private Skin(IReadOnlyList<Vector3> points, int[]? paint)
    {
        Dictionary<(long, long, long), int> known = [];
        for (int i = 0; i + 2 < points.Count; i += 3)
        {
            int a = At(points[i]), b = At(points[i + 1]), c = At(points[i + 2]);
            if (a == b || b == c || c == a) continue;
            foreach (int v in new[] { a, b, c }) around[v].Add(faces.Count);
            faces.Add([a, b, c]);
            colors.Add(paint?[i / 3] ?? 0);
        }

        // Points on both sides of a rounding border are the same too.
        int At(Vector3 p)
        {
            long x = (long)Math.Floor(p.X / Same), y = (long)Math.Floor(p.Y / Same), z = (long)Math.Floor(p.Z / Same);
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    for (int k = -1; k <= 1; k++)
                        if (known.TryGetValue((x + i, y + j, z + k), out int old) && corners[old].DistanceTo(p) <= Same) return old;
            known.TryAdd((x, y, z), corners.Count);
            corners.Add(p);
            spots.Add(new(p.X, p.Y, p.Z));
            around.Add([]);
            planes.Add([]);
            changed.Add(0);
            return corners.Count - 1;
        }
    }

    private Spot Normal(int a, int b, int c, out double height)
    {
        Spot u = spots[b] - spots[a], v = spots[c] - spots[a], n = u.Cross(v);
        double size = n.Length, longest = Math.Max(u.Length, Math.Max(v.Length, (v - u).Length));
        height = longest > 0 ? size / longest : 0;
        return size > 0 ? new(n.X / size, n.Y / size, n.Z / size) : default;
    }

    private void Collapse(double small)
    {
        for (int i = 0; i < faces.Count; i++)
        {
            var f = faces[i];
            var n = Normal(f[0], f[1], f[2], out double height);
            if (height < Thin) continue;
            foreach (int v in f) Keep(v, new(n.X, n.Y, n.Z, n.Dot(spots[f[0]])));
            // The border between two colors must stay where it is, also in the middle of a flat face.
            for (int k = 0; k < 3; k++)
            {
                int a = f[k], b = f[(k + 1) % 3];
                if (around[a].All(t => t == i || colors[t] == colors[i] || !faces[t].Contains(b))) continue;
                var side = (spots[b] - spots[a]).Cross(n);
                double size = side.Length;
                if (size < Same) continue;
                var wall = new Plane(side.X / size, side.Y / size, side.Z / size, side.Dot(spots[a]) / size);
                Keep(a, wall);
                Keep(b, wall);
            }
        }

        // The cheapest first. Equal ones go by length and number, so that a concept always gives the same model.
        var queue = new PriorityQueue<(int From, int To, int Stamp), (double, double, int, int)>();
        for (int v = 0; v < corners.Count; v++) Ask(v);
        while (queue.TryDequeue(out var next, out _))
        {
            var (from, to, stamp) = next;
            if (stamp != changed[from] + changed[to] || around[from].Count == 0 || around[to].Count == 0 || !Fits(from, to)) continue;
            foreach (int t in around[from].ToArray())
            {
                if (faces[t].Contains(to))
                {
                    foreach (int v in faces[t]) around[v].Remove(t);
                    faces[t] = [];
                    continue;
                }
                faces[t][Array.IndexOf(faces[t], from)] = to;
                around[to].Add(t);
            }
            around[from].Clear();
            foreach (var p in planes[from]) Keep(to, p);
            // Everything next to it may have another answer now.
            var near = Neighbors(to);
            changed[to]++;
            foreach (int v in near) changed[v]++;
            Ask(to);
            foreach (int v in near) Ask(v);
        }

        void Keep(int v, Plane p)
        {
            foreach (var o in planes[v]) if (o.X * p.X + o.Y * p.Y + o.Z * p.Z > 0.999999 && Math.Abs(o.D - p.D) < 1e-4) return;
            planes[v].Add(p);
        }

        void Ask(int v)
        {
            foreach (int to in Neighbors(v))
            {
                One(v, to);
                One(to, v);
            }
        }

        void One(int from, int to)
        {
            double worst = 0;
            foreach (var p in planes[from]) if ((worst = Math.Max(worst, p.Off(spots[to]))) > small) return;
            queue.Enqueue((from, to, changed[from] + changed[to]), (Math.Round(worst, 6), (spots[from] - spots[to]).Length, from, to));
        }
    }

    private SortedSet<int> Neighbors(int v)
    {
        SortedSet<int> all = [.. around[v].SelectMany(t => faces[t])];
        all.Remove(v);
        return all;
    }

    // Whether the surface stays whole and no triangle turns over.
    private bool Fits(int from, int to)
    {
        int shared = 0;
        foreach (int t in around[from]) if (faces[t].Contains(to)) shared++;
        if (shared != 2) return false;
        var near = Neighbors(from);
        near.IntersectWith(Neighbors(to));
        if (near.Count != 2) return false;
        foreach (int t in around[from])
        {
            var f = faces[t];
            if (f.Contains(to)) continue;
            var old = Normal(f[0], f[1], f[2], out double before);
            var now = Normal(f[0] == from ? to : f[0], f[1] == from ? to : f[1], f[2] == from ? to : f[2], out double after);
            // Thin triangles have no clear direction, but none may get thinner than it was.
            if (after < Thin && after < before) return false;
            if (before >= Thin && old.Dot(now) < 0.5) return false;
        }
        return true;
    }
}
