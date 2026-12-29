using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.World;

// A trial: rock parts side by side along the walls of one ravine, see docs/superpowers/plans/2026-12-29-stitched-cliffs.md. It looks for
// the ravine closest to the middle of the map. tools/cliffs/build.py makes the parts and textures.py their textures.
public sealed partial class Cliffs : Node3D
{
    private const string Folder = "res://cliffs/";
    // How far around its middle a ravine gets rocks, in metres.
    private const double Room = 700;
    // Metres that a part covers along the wall. Its slabs reach a little farther, which hides the seams.
    private static readonly (string Name, float Wide)[] kinds =
        [("wide-1", 18), ("wide-2", 18), ("wide-3", 18), ("broken-1", 14), ("narrow-1", 9.5f), ("narrow-2", 7), ("rubble-1", 0), ("rubble-2", 0)];

    private sealed record Part(ArrayMesh Mesh, float Wide, int Triangles)
    {
        public List<(Transform3D Place, Color Own)> At { get; } = [];
    }

    private readonly Dictionary<string, Part> parts;
    private readonly CliffLand land;
    // Where the ravine is, or none if the map has no deep one.
    public (int X, int Y)? Middle { get; }

    public Cliffs(Relief relief, string texture)
    {
        land = new(relief);
        var paint = Paint(texture);
        parts = kinds.ToDictionary(k => k.Name, k => Load(k.Name, k.Wide, paint));
        Middle = Find(relief);
        if (Middle is not var (x, y)) { GD.Print("There is no deep ravine for cliffs."); return; }
        foreach (var line in Trace(CliffLand.Edge, x, y)) Stand(line);
        foreach (var part in parts.Values.Where(p => p.At.Count > 0))
        {
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = part.Mesh, InstanceCount = part.At.Count };
            for (int i = 0; i < part.At.Count; i++)
            {
                many.SetInstanceTransform(i, part.At[i].Place);
                many.SetInstanceCustomData(i, part.At[i].Own);
            }
            AddChild(new MultiMeshInstance3D { Multimesh = many });
        }
        GD.Print($"Cliffs around {x} {y}: {parts.Values.Sum(p => p.At.Count)} parts, {parts.Values.Sum(p => p.At.Count * p.Triangles)} triangles.");
    }

    private static ShaderMaterial Paint(string texture)
    {
        var paint = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cliff.gdshader") };
        // Only this style has textured land so far.
        paint.SetShaderParameter("daytime", Palette.Paint(Palette.Textured(MapStyle.AutumnSteppe)!.Daytime));
        // The rocks were made too dark for the sun of the game, which stands behind the walls that face the camera.
        paint.SetShaderParameter("dye", new Vector3(1.75f, 1.55f, 1.3f));
        paint.SetShaderParameter("worn", texture != "plain");
        if (texture != "plain")
            foreach (var (slot, name) in new[] { ("rock", "soft"), ("bump", "soft-normal") })
            {
                var image = new Image();
                if (image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"{Folder}{texture}-{name}.webp")) != Error.Ok) throw new ArgumentException($"Cliffs have no texture {texture}.");
                image.GenerateMipmaps();
                paint.SetShaderParameter(slot, ImageTexture.CreateFromImage(image));
            }
        return paint;
    }

    // Every corner of every triangle has 11 numbers: place, direction, color and place in the texture.
    private static Part Load(string name, float wide, Material paint)
    {
        var bytes = FileAccess.GetFileAsBytes($"{Folder}{name}.rock");
        var n = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, n, 0, n.Length * 4);
        var corners = Enumerable.Range(0, n.Length / 11).Select(k => k * 11).ToArray();
        Vector3 At(int k) => new(n[k], n[k + 1], n[k + 2]);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners.Select(k => At(k)).ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = corners.Select(k => At(k + 3)).ToArray();
        arrays[(int)Mesh.ArrayType.Color] = corners.Select(k => new Color(n[k + 6], n[k + 7], n[k + 8])).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = corners.Select(k => new Vector2(n[k + 9], n[k + 10])).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, paint);
        return new(mesh, wide, corners.Length / 3);
    }

    // The deep place closest to the middle of the map.
    private (int X, int Y)? Find(Relief relief)
    {
        for (int ring = 0; ring < 60; ring++)
        for (int j = -ring; j <= ring; j++)
        for (int i = -ring; i <= ring; i++)
        {
            var (x, y) = (i * 100, j * 100);
            if (Math.Max(Math.Abs(i), Math.Abs(j)) == ring && relief.InRavine(x, y) && relief.At(x, y).Height < -36 && land.Depth(x, y) > 42) return (x, y);
        }
        return null;
    }

    // Lines along the walls at one share of the way down. Local right of a rock leads along them, and it faces the floor.
    private List<List<(double X, double Y)>> Trace(double share, double middleX, double middleY)
    {
        var lines = new List<List<(double, double)>>();
        var been = new HashSet<(int, int)>();
        (double X, double Y) Slope(double x, double y) => ((land.Share(x + 2, y) - land.Share(x - 2, y)) / 4, (land.Share(x, y + 2) - land.Share(x, y - 2)) / 4);
        bool Inside(double x, double y) => Math.Abs(x - middleX) < Room && Math.Abs(y - middleY) < Room && land.Depth(x, y) > 24;
        static (int, int) Square((double X, double Y) p) => ((int)Math.Floor(p.X / 6), (int)Math.Floor(p.Y / 6));
        for (double startY = middleY - Room; startY < middleY + Room; startY += 24)
        for (double startX = middleX - Room; startX < middleX + Room; startX += 6)
        {
            if (!Inside(startX, startY) || !Inside(startX + 6, startY) || land.Share(startX, startY) > share == land.Share(startX + 6, startY) > share) continue;
            var ways = new List<(double, double)>[2];
            for (int way = 0; way < 2; way++)
            {
                var (x, y) = (startX + 3, startY);
                var line = ways[way] = [];
                for (int n = 0; n < 1500; n++)
                {
                    // Back onto the line.
                    for (int k = 0; k < 3; k++)
                    {
                        var (gx, gy) = Slope(x, y);
                        double g = gx * gx + gy * gy, most = 3 / Math.Sqrt(Math.Max(g, 1e-12));
                        if (g < 1e-7) break;
                        double d = Math.Clamp((share - land.Share(x, y)) / g, -most, most);
                        (x, y) = (x + gx * d, y + gy * d);
                    }
                    if (!Inside(x, y)) break;
                    // Another line, or the beginning of this one.
                    if (been.Contains(Square((x, y))) && (line.Count < 2 ? way == 0 : line.Count > 3 && !line.TakeLast(4).Any(p => Square(p) == Square((x, y))))) break;
                    line.Add((x, y));
                    been.Add(Square((x, y)));
                    var (sx, sy) = Slope(x, y);
                    double steep = Math.Sqrt(sx * sx + sy * sy), step = (way == 0 ? 2.5 : -2.5) / steep;
                    if (steep < 1e-5) break;
                    (x, y) = (x + step * sy, y - step * sx);
                }
            }
            ways[1].Reverse();
            if (ways[0].Count + ways[1].Count > 14) lines.Add([.. ways[1], .. ways[0]]);
        }
        return lines;
    }

    // Sets parts side by side along a line.
    private void Stand(List<(double X, double Y)> raw)
    {
        // Small bends disappear, so that rocks stand in calm fronts.
        var line = raw.Select((_, i) => raw[Math.Max(0, i - 2)..Math.Min(raw.Count, i + 3)]).Select(near => (X: near.Average(p => p.X), Y: near.Average(p => p.Y))).ToArray();
        var far = new double[line.Length];
        for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + Math.Sqrt(Math.Pow(line[i].X - line[i - 1].X, 2) + Math.Pow(line[i].Y - line[i - 1].Y, 2));
        (double X, double Y) At(double d)
        {
            int i = Array.BinarySearch(far, d);
            if (i < 0) i = ~i;
            if (i <= 0) return line[0];
            if (i >= far.Length) return line[^1];
            double t = (d - far[i - 1]) / Math.Max(1e-6, far[i] - far[i - 1]);
            return (line[i - 1].X + (line[i].X - line[i - 1].X) * t, line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t);
        }
        double Turn(double d)
        {
            var (a, b, c) = (At(d - 9), At(d), At(d + 9));
            return Math.IEEERemainder(Math.Atan2(c.Y - b.Y, c.X - b.X) - Math.Atan2(b.Y - a.Y, b.X - a.X), 2 * Math.PI);
        }
        var luck = new Random((int)far[^1]);
        string last = "";
        for (double d = 0; d < far[^1];)
        {
            // Parts are 28 m high.
            double deep = land.Depth(At(d).X, At(d).Y), high = CliffLand.Foot + 0.02, size = high * deep / 28 * (0.96 + 0.09 * luck.NextDouble()), broad = Math.Clamp(size * 0.9, 0.7, 1.25);
            // Narrow parts go around corners.
            bool corner = Enumerable.Range(0, 5).Any(k => Math.Abs(Turn(d + 2 + 3 * k)) > 0.55);
            string name;
            do name = corner ? luck.Next(3) == 0 ? "narrow-1" : "narrow-2" : luck.NextDouble() switch { < 0.24 => "wide-1", < 0.48 => "wide-2", < 0.7 => "wide-3", < 0.8 => "broken-1", < 0.9 => "narrow-1", _ => "narrow-2" };
            while (name == last && !corner);
            last = name;
            double wide = parts[name].Wide * broad * 0.93;
            var (from, to, middle) = (At(d), At(d + wide), At(d + wide / 2));
            d += wide;
            double alongX = to.X - from.X, alongY = to.Y - from.Y, length = Math.Sqrt(alongX * alongX + alongY * alongY);
            if (length < wide * 0.4) continue;
            var along = new Vector3((float)(alongX / length), 0, (float)(alongY / length));
            Put(name, (from.X + to.X + 2 * middle.X) / 4, (from.Y + to.Y + 2 * middle.Y) / 4, 0.01 * deep - high * deep - 0.6, along, (float)broad, (float)size, 0.2 + luck.NextDouble() * 1.6, luck);
            // Rubble on the slope at the foot.
            if (luck.NextDouble() < 0.42) Put(luck.Next(2) == 0 ? "rubble-1" : "rubble-2", middle.X, middle.Y, -deep * (CliffLand.Foot + 0.05), along, 0.8f + 0.4f * luck.NextSingle(), 0.9f, 9 + luck.NextDouble() * 9, luck);
        }
    }

    private void Put(string name, double x, double y, double height, Vector3 along, float broad, float high, double away, Random luck)
    {
        var ahead = new Vector3(-along.Z, 0, along.X);
        var place = new Transform3D(new(along * broad, new Vector3(0, high, 0), ahead * broad), new Vector3((float)x, (float)height, (float)y) + ahead * (float)away);
        // Every part is a little lighter or darker and has another piece of the texture.
        parts[name].At.Add((place, new(luck.NextSingle(), luck.NextSingle(), luck.NextSingle())));
    }
}
