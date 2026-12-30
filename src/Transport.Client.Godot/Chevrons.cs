using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Collects chevrons and plain lines on the screen and makes one mesh of them. They have the same size at every zoom.
public sealed class Chevrons
{
    // Pixels. The proportions come from a picture that the owner gave.
    private const float HalfWidth = 6.5f, Band = 5, Tip = 5.1f, OneWay = 7.2f, BothWays = 15;
    // Edges fade out over one pixel, because triangles are not smoothed. The dark outline lies below the color.
    private static readonly Vector2[][] Rings = [Grown(1), Grown(2), Grown(-0.4f), Grown(0.6f)];

    private readonly List<Vector2> points = [];
    private readonly List<Color> colors = [];
    private readonly List<int> below = [], above = [];

    // False if there is no room, so that the caller can draw something else.
    public bool Add(Vector2[] line, bool forward, bool backward, Rect2 view, Color ink, Color color)
    {
        double length = 0;
        for (int i = 1; i < line.Length; i++) length += line[i - 1].DistanceTo(line[i]);
        // Even gaps fill the whole line, so that the row goes on over the end of a track. Both ways need whole pairs.
        bool both = forward && backward;
        double count = both ? 2 * Math.Floor(length / (2 * BothWays)) : Math.Floor(length / OneWay);
        if (count < 1) return false;
        double gap = length / count, before = 0;
        view = view.Grow(2 * HalfWidth);
        for (int i = 1; i < line.Length; i++)
        {
            double part = line[i - 1].DistanceTo(line[i]);
            if (part > 0 && Visible(line[i - 1], line[i], view) is var (from, to))
            {
                var along = (line[i] - line[i - 1]) / (float)part;
                // Chevron k stands in the middle of its gap. Each belongs to one part of the line.
                double first = Math.Max(Math.Ceiling((before + from * part) / gap - 0.5), 0), end = Math.Min((before + to * part) / gap - 0.5, count - 0.5);
                for (double k = first; k < end; k++)
                    Put(line[i - 1] + along * (float)((k + 0.5) * gap - before), both ? k % 2 == 0 ? along : -along : forward ? along : -along, ink, color);
            }
            before += part;
        }
        return true;
    }

    // A line without chevrons. It has the same dark edge.
    public void Plain(Vector2[] line, float width, Rect2 view, Color ink, Color color)
    {
        view = view.Grow(width);
        Strip(below, width / 2 + 1.5f, ink);
        Strip(above, width / 2, color);

        void Strip(List<int> into, float half, Color tint)
        {
            int start = points.Count;
            for (int i = 0; i < line.Length; i++)
            {
                Vector2 before = i == 0 ? Vector2.Zero : (line[i] - line[i - 1]).Normalized(), after = i == line.Length - 1 ? Vector2.Zero : (line[i + 1] - line[i]).Normalized();
                var across = (before + after).Normalized().Orthogonal();
                foreach (var (off, share) in new[] { (-half - 0.5f, 0), (-half + 0.5f, 1), (half - 0.5f, 1), (half + 0.5f, 0) })
                {
                    points.Add(line[i] + across * off);
                    colors.Add(new(tint, share));
                }
            }
            for (int i = 1; i < line.Length; i++)
            {
                if (Visible(line[i - 1], line[i], view) == null) continue;
                int a = start + 4 * (i - 1);
                for (int k = 0; k < 3; k++)
                    foreach (int p in (ReadOnlySpan<int>)[k, k + 1, k + 5, k, k + 5, k + 4]) into.Add(a + p);
            }
        }
    }

    // Replaces what the mesh showed before. X and Y run from -1 to 1 over the view, with Y upward.
    public void Fill(ArrayMesh mesh, Vector2 view)
    {
        mesh.ClearSurfaces();
        if (below.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.Select(p => new Vector3(2 * p.X / view.X - 1, 1 - 2 * p.Y / view.Y, 0)).ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        // All outlines first, so that none covers the color of a joined track.
        arrays[(int)Mesh.ArrayType.Index] = below.Concat(above).ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    private void Put(Vector2 at, Vector2 along, Color ink, Color color)
    {
        int start = points.Count;
        var across = along.Orthogonal();
        for (int r = 0; r < Rings.Length; r++)
            foreach (var p in Rings[r])
            {
                points.Add(at + along * p.X + across * p.Y);
                var tint = r < 2 ? ink : color;
                colors.Add(r % 2 == 0 ? tint : new(tint, 0));
            }
        Fill(below, start);
        Fill(above, start + 12);
    }

    // The shape itself and the edge around it that fades out.
    private static void Fill(List<int> into, int start)
    {
        foreach (int i in (ReadOnlySpan<int>)[0, 1, 2, 0, 2, 5, 5, 2, 3, 5, 3, 4]) into.Add(start + i);
        for (int i = 0; i < 6; i++)
        {
            int next = (i + 1) % 6;
            foreach (int p in (ReadOnlySpan<int>)[i, next, next + 6, i, next + 6, i + 6]) into.Add(start + p);
        }
    }

    // The chevron with every edge moved outward. X points along the track.
    private static Vector2[] Grown(float by)
    {
        const float back = -(Band + Tip) / 2;
        Vector2[] shape = [new(back, -HalfWidth), new(back + Band, -HalfWidth), new(back + Band + Tip, 0), new(back + Band, HalfWidth), new(back, HalfWidth), new(back + Tip, 0)];
        var grown = new Vector2[shape.Length];
        for (int i = 0; i < shape.Length; i++)
        {
            Vector2 In = (shape[i] - shape[(i + 5) % 6]).Normalized(), Out = (shape[(i + 1) % 6] - shape[i]).Normalized();
            Vector2 a = new(In.Y, -In.X), b = new(Out.Y, -Out.X);
            grown[i] = shape[i] + (a + b) * (by / (1 + a.Dot(b)));
        }
        return grown;
    }

    // The shares of a straight between which it is in view, or null.
    private static (double From, double To)? Visible(Vector2 a, Vector2 b, Rect2 view)
    {
        double from = 0, to = 1;
        foreach (var (start, way, low, high) in new[] { (a.X, b.X - a.X, view.Position.X, view.End.X), (a.Y, b.Y - a.Y, view.Position.Y, view.End.Y) })
        {
            if (way == 0)
            {
                if (start < low || start > high) return null;
                continue;
            }
            double first = ((double)low - start) / way, last = ((double)high - start) / way;
            (from, to) = (Math.Max(from, Math.Min(first, last)), Math.Min(to, Math.Max(first, last)));
        }
        return from < to ? (from, to) : null;
    }
}
