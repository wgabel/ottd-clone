using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// A drawing of the linework tool, drawn by the game itself so that it is sharp at every size. tools/linework/FORMAT.md
// describes the files. Knows lines, curves, fills, dots and gradients along a line. Borders, bevels, other gradients and
// the shapes of ends and corners are left out.
internal sealed class LineArt
{
    // Path holds the names of the layers around the line and its own, with slashes between them. Along has the length from the start to each point.
    private sealed record Stroke(string Path, bool Hidden, bool Closed, Vector2[] Points, float[] Along, float Width, Color Color, Color End, Color? Fill, string Dots, float Dot);

    private readonly List<Stroke> strokes = [];

    public LineArt(string name)
    {
        using var file = JsonDocument.Parse(FileAccess.GetFileAsString($"res://linework/{name}.json"));
        var root = file.RootElement;
        JsonElement? style = root.TryGetProperty("style", out var own) ? own : null;
        foreach (var layer in root.GetProperty("layers").EnumerateArray()) Read(layer, style, "", false);
    }

    private void Read(JsonElement layer, JsonElement? style, string above, bool hidden)
    {
        string path = above + (layer.TryGetProperty("name", out var name) ? name.GetString() : "");
        hidden |= layer.TryGetProperty("hidden", out var off) && off.GetBoolean();
        if (layer.TryGetProperty("line", out var line) && line.ValueKind == JsonValueKind.Object) strokes.Add(Stroked(line, style, path, hidden));
        if (layer.TryGetProperty("kids", out var kids)) foreach (var kid in kids.EnumerateArray()) Read(kid, style, path + "/", hidden);
    }

    private static Stroke Stroked(JsonElement line, JsonElement? style, string path, bool hidden)
    {
        JsonElement? Find(string key) => line.TryGetProperty(key, out var own) ? own : style is { } all && all.TryGetProperty(key, out var shared) ? shared : null;
        float Number(string key, float otherwise) => Find(key)?.GetSingle() ?? otherwise;
        bool Is(string key) => Find(key)?.GetBoolean() ?? false;
        Color Paint(string key, string otherwise) => new(Find(key)?.GetString() ?? otherwise);
        static Vector2 At(JsonElement p) => new(p.GetProperty("x").GetSingle(), p.GetProperty("y").GetSingle());
        static Vector2? Handle(JsonElement p, string key) => p.TryGetProperty(key, out var h) && h.ValueKind == JsonValueKind.Object ? At(h) : null;

        JsonElement[] pts = [.. line.GetProperty("pts").EnumerateArray()];
        bool closed = Is("closed");
        List<Vector2> points = [At(pts[0])];
        for (int i = 1; i < pts.Length + (closed ? 1 : 0); i++)
        {
            var (from, to) = (pts[i - 1], pts[i % pts.Length]);
            var (a, b) = (At(from), At(to));
            var (leaving, coming) = (Handle(from, "o"), Handle(to, "i"));
            if (leaving != null || coming != null)
            {
                // Short curves need few points, and too many of them make thin lines blotchy.
                int steps = Mathf.Clamp(2 + Mathf.CeilToInt(a.DistanceTo(b) / 3), 3, 24);
                for (int k = 1; k < steps; k++) points.Add(a.BezierInterpolate(a + (leaving ?? Vector2.Zero), b + (coming ?? Vector2.Zero), b, k / (float)steps));
            }
            points.Add(b);
        }
        var along = new float[points.Count];
        for (int i = 1; i < along.Length; i++) along[i] = along[i - 1] + points[i].DistanceTo(points[i - 1]);
        var color = Paint("color", "#b5765f");
        bool fades = Is("grad") && (Find("dir")?.GetString() ?? "along") == "along";
        return new(path, hidden, closed, [.. points], along, Number("width", 2), color, fades ? Paint("color2", "#f3cdb4") : color,
            closed && Is("fill") ? Find("fcolor") is { } fill ? new Color(fill.GetString()!) : color : null, closed ? "none" : Find("dots")?.GetString() ?? "none", Number("dot", 4));
    }

    // The space that a layer with this path takes, without the width of its line. Works for hidden layers, which can stand for places.
    public Rect2 Bounds(string path)
    {
        Vector2[] all = [.. strokes.Where(s => s.Path == path).SelectMany(s => s.Points)];
        if (all.Length == 0) throw new ArgumentException($"The drawing has no layer {path}");
        return all.Aggregate(new Rect2(all[0], Vector2.Zero), (space, p) => space.Expand(p));
    }

    // Origin is where 0, 0 of the drawing lies. Share says how much of a line shows from its start, from 0 to 1, or null to leave it as it is in the file.
    public void Draw(CanvasItem on, Vector2 origin, float scale, Func<string, float?> share)
    {
        foreach (var s in strokes)
        {
            float shown = share(s.Path) ?? (s.Hidden ? 0 : 1);
            if (shown <= 0) continue;
            var (points, colors) = Part(s, Mathf.Min(1, shown));
            if (points.Length < 2) continue;
            for (int i = 0; i < points.Length; i++) points[i] = origin + points[i] * scale;
            // The first point comes again at the end of a closed line.
            if (s.Fill is { } fill) on.DrawColoredPolygon(points[..^1], fill);
            if (s.Closed)
            {
                // It begins in the middle of a piece, so that its first corner is drawn like the others.
                var middle = points[0].Lerp(points[1], 0.5f);
                points = [middle, .. points[1..], middle];
                on.DrawPolyline(points, s.Color, s.Width * scale, true);
            }
            else if (s.Color == s.End) on.DrawPolyline(points, s.Color, s.Width * scale, true);
            else on.DrawPolylineColors(points, colors, s.Width * scale, true);
            if (s.Dots is "start" or "both") Dot(points[0]);
            if (s.Dots is "end" or "both") Dot(points[^1]);
            void Dot(Vector2 at) => on.DrawCircle(at, s.Dot / 2 * scale, s.Color, true, -1, true);
        }
    }

    // The colors belong to places on the whole line, so they stay where they are while more of it shows.
    private static (Vector2[] Points, Color[] Colors) Part(Stroke s, float share)
    {
        float length = s.Along[^1], end = length * share;
        List<Vector2> points = [];
        List<Color> colors = [];
        for (int i = 0; i < s.Points.Length; i++)
        {
            if (s.Along[i] <= end || share >= 1) { Add(s.Points[i], s.Along[i]); continue; }
            Add(s.Points[i - 1].Lerp(s.Points[i], (end - s.Along[i - 1]) / (s.Along[i] - s.Along[i - 1])), end);
            break;
        }
        return ([.. points], [.. colors]);
        void Add(Vector2 at, float along)
        {
            points.Add(at);
            colors.Add(s.Color.Lerp(s.End, length > 0 ? along / length : 0));
        }
    }
}
