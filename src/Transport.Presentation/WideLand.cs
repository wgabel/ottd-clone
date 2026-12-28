using Transport.World;

namespace Transport.Presentation;

// Triangles of one square window of raised land for views from very high above, with a corner only every Step metres. It asks
// for no other heights, so a wide view costs no more than a close one. Only around chasms and ravines it has every corner of the land, or their
// edges would be teeth. Track is not dug into it.
public sealed class WideLand
{
    public List<LandCorner> Corners { get; } = [];
    // Three numbers for each triangle, counterclockwise seen from above.
    public List<int> Triangles { get; } = [];
    public double Top { get; private set; }
    public double Low { get; private set; }

    // Edges of the window and the step are multiples of the distance between corners of the land.
    public WideLand(Relief land, Window w, int step)
    {
        if (land.IsFlat) return;
        int side = (w.Right - w.Left) / step + 1, wide = side + 2;
        var heights = new double[wide * ((w.Top - w.Bottom) / step + 3)];
        for (int k = 0; k < heights.Length; k++)
            heights[k] = land.Alone((w.Left + (k % wide - 1L) * step) / Relief.Cell, (w.Bottom + (k / wide - 1L) * step) / Relief.Cell);

        var known = new int[heights.Length];
        // For every square and those around the window, 0 where nobody asked yet.
        var torn = new sbyte[(wide + 2) * (heights.Length / wide + 2)];
        for (int j = 1; j + 2 < heights.Length / wide; j++)
        for (int i = 1; i < side; i++)
        {
            int a = j * wide + i, b = a + 1, c = a + wide, d = c + 1;
            if (Fine(i, j)) { Divide(i, j); continue; }
            if (heights[a] == 0 && heights[b] == 0 && heights[c] == 0 && heights[d] == 0) continue;
            int p = Put(a), q = Put(b), r = Put(c), s = Put(d);
            Triangles.AddRange(Relief.Rising(heights[a], heights[b], heights[c], heights[d]) ? [p, q, s, p, s, r] : [p, q, r, q, s, r]);
        }

        // Numbers of the corners made so far, counted from 1.
        int Put(int k)
        {
            if (known[k] > 0) return known[k] - 1;
            double here = heights[k], dx = (heights[k + 1] - heights[k - 1]) / (2 * step), dy = (heights[k + wide] - heights[k - wide]) / (2 * step), deep = 0;
            foreach (int near in (ReadOnlySpan<int>)[1, -1, wide, -wide, wide + 1, wide - 1, 1 - wide, -1 - wide]) deep += Math.Max(0, heights[k + near] - here);
            // As steep a hollow counts as deep as in LandMesh, which looks 14 m around.
            double foot = Math.Min(1, deep * 14 / (72 * 1.2 * step));
            double x = w.Left + (k % wide - 1) * step, y = w.Bottom + (k / wide - 1) * step;
            Corners.Add(new(x, y, here, -dx, -dy, land.Bareness(x, y, here, dx, dy), false, foot, default, default, land.Scorch(x, y), land.Cratered(x, y), land.Rocks(x, y), land.Dark(x, y)));
            return (known[k] = Corners.Count) - 1;
        }
        // Whether a square has every corner of the land. The answer is the same for a square of the next window.
        bool Fine(int i, int j)
        {
            ref sbyte fine = ref torn[(j + 1) * (wide + 2) + i + 1];
            if (fine == 0) fine = land.Torn(w.Left + (i - 0.5) * step, w.Bottom + (j - 0.5) * step, step * 0.7072) ? (sbyte)1 : (sbyte)-1;
            return fine > 0;
        }

        void Divide(int i, int j)
        {
            const int cell = Relief.Cell;
            int parts = step / cell, row = parts + 3, left = w.Left + (i - 1) * step, low = w.Bottom + (j - 1) * step;
            var own = new double[row * row];
            for (int k = 0; k < own.Length; k++) own[k] = land.Alone(left / cell + k % row - 1L, low / cell + k / row - 1L);
            double At(int u, int v) => own[(v + 1) * row + u + 1];
            int first = Corners.Count;
            for (int v = 0; v <= parts; v++)
            for (int u = 0; u <= parts; u++)
            {
                double here = At(u, v), drawn = here, x = left + u * cell, y = low + v * cell;
                double dx = (At(u + 1, v) - At(u - 1, v)) / (2 * cell), dy = (At(u, v + 1) - At(u, v - 1)) / (2 * cell);
                // Meets a square with one long edge without a gap.
                if (u == 0 && !Fine(i - 1, j) || u == parts && !Fine(i + 1, j)) drawn = At(u, 0) + (At(u, parts) - At(u, 0)) * v / parts;
                if (v == 0 && !Fine(i, j - 1) || v == parts && !Fine(i, j + 1)) drawn = At(0, v) + (At(parts, v) - At(0, v)) * u / parts;
                Corners.Add(new(x, y, drawn, -dx, -dy, land.Bareness(x, y, here, dx, dy), false, 0, default, default, land.Scorch(x, y), land.Cratered(x, y), land.Rocks(x, y), land.Dark(x, y)));
                (Top, Low) = (Math.Max(Top, drawn), Math.Min(Low, drawn));
            }
            for (int v = 0; v < parts; v++)
            for (int u = 0; u < parts; u++)
            {
                int p = first + v * (parts + 1) + u, q = p + 1, r = p + parts + 1, s = r + 1;
                double a = Corners[p].Height, b = Corners[q].Height, c = Corners[r].Height, d = Corners[s].Height;
                if (a == 0 && b == 0 && c == 0 && d == 0) continue;
                Triangles.AddRange(Relief.Rising(a, b, c, d) ? [p, q, s, p, s, r] : [p, q, r, q, s, r]);
            }
        }

        foreach (double h in heights) (Top, Low) = (Math.Max(Top, h), Math.Min(Low, h));
    }
}
